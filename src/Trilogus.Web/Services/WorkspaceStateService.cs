using System.Globalization;
using System.Text.RegularExpressions;
using Trilogus.Core.Domain;
using Trilogus.Core.Linting;
using Trilogus.Core.Presets;
using Trilogus.Core.Prompts;

namespace Trilogus.Web.Services;

public enum LaneDisplayMode
{
    All6,
    Core4,
    Evidence2
}

public sealed class NodeEditRequest
{
    public string? ExistingNodeId { get; init; }
    public TrilogusNodeKind Kind { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string? Stakeholder { get; init; }
    public string? ParentNodeId { get; init; }
    public List<string> ViewpointTags { get; init; } = [];
    public BddSpec? Bdd { get; init; }
}

public sealed class WorkspaceStateService : IDisposable
{
    private static readonly Regex EdgeNumberRegex = new(@"^E-(\d+)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly ILlmClient _llmClient;
    private readonly WorkspaceStorageService _storage;
    private CancellationTokenSource? _activeCts;
    private HashSet<string> _relatedNodeIds = new(StringComparer.Ordinal);
    private IReadOnlyList<LintIssue> _canvasLintIssues = [];

    public WorkspaceStateService(ILlmClient llmClient, WorkspaceStorageService storage)
    {
        _llmClient = llmClient;
        _storage = storage;

        var initial = BuiltInPresets.CreateGarbagePreset();
        ActivePresetKey = initial.Key;
        Workspace = initial.Workspace;
        RefreshDerivedState();
    }

    public event Action? OnChange;

    public bool IsInitialized { get; private set; }
    public string ActivePresetKey { get; private set; }
    public TrilogusWorkspaceDocument Workspace { get; private set; }
    public LaneDisplayMode LaneMode { get; private set; } = LaneDisplayMode.All6;
    public string? SelectedNodeId { get; private set; }
    public IReadOnlySet<string> RelatedNodeIds => _relatedNodeIds;
    public IReadOnlyList<LintIssue> CanvasLintIssues => _canvasLintIssues;
    public bool IsBusy { get; private set; }
    public string? BusyStatusText { get; private set; }
    public string LlmModeName => _llmClient.ModeName;
    public int ProposedNodeCount => Workspace.Nodes.Count(n => n.Status == TrilogusNodeStatus.Proposed);

    public async Task InitializeAsync()
    {
        if (IsInitialized)
        {
            return;
        }

        var loaded = await _storage.LoadOrDefaultAsync();
        ActivePresetKey = loaded.PresetKey;
        Workspace = loaded.Workspace;
        SelectedNodeId = null;
        IsInitialized = true;
        RefreshDerivedState();
        NotifyStateChanged();
    }

    public async Task SwitchPresetAsync(string presetKey)
    {
        CancelOngoingRequest();
        var preset = BuiltInPresets.GetByKey(presetKey);
        ActivePresetKey = preset.Key;
        Workspace = preset.Workspace;
        SelectedNodeId = null;
        RefreshDerivedState();
        await PersistAsync();
        NotifyStateChanged();
    }

    public void SetLaneMode(LaneDisplayMode mode)
    {
        if (LaneMode == mode)
        {
            return;
        }

        LaneMode = mode;
        NotifyStateChanged();
    }

    public void ToggleSelectNode(string nodeId)
    {
        SelectedNodeId = string.Equals(SelectedNodeId, nodeId, StringComparison.Ordinal)
            ? null
            : nodeId;
        _relatedNodeIds = ComputeRelatedNodeIds(SelectedNodeId);
        NotifyStateChanged();
    }

    public async Task UpdateRagTextAsync(string ragText)
    {
        var lines = (ragText ?? string.Empty)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .ToList();

        Workspace.RagSnippets = lines;
        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task SendDiscussionAsync(ForumPromptMode mode, string? poInput)
    {
        if (IsBusy)
        {
            return;
        }

        var trimmed = poInput?.Trim();
        if (!string.IsNullOrEmpty(trimmed))
        {
            Workspace.Messages.Add(new TrilogusChatMessage
            {
                Sender = "po",
                Text = trimmed
            });
        }
        else if (Workspace.Messages.Count == 0)
        {
            return;
        }

        var prompt = ForumPromptBuilder.BuildChatPrompt(mode, Workspace);
        var busyText = mode switch
        {
            ForumPromptMode.Cicero => "キケロが整理中...",
            ForumPromptMode.Cato => "カトーが検証中...",
            _ => "キケロとカトーが議論中..."
        };

        await RunLlmOperationAsync(
            busyText,
            ct => _llmClient.SendChatAsync(
                new LlmChatRequest(mode, prompt, ExpectJson: false, WorkspaceContext: Workspace),
                ct),
            response =>
            {
                Workspace.Messages.Add(new TrilogusChatMessage
                {
                    Sender = "ai",
                    Text = response.Content
                });
            });
    }

    public async Task ExtractMapPatchAsync(string? extraInstruction = null)
    {
        if (IsBusy)
        {
            return;
        }

        var trimmed = extraInstruction?.Trim();
        if (!string.IsNullOrEmpty(trimmed))
        {
            Workspace.Messages.Add(new TrilogusChatMessage
            {
                Sender = "po",
                Text = trimmed
            });
        }

        var prompt = ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Json, Workspace, trimmed);

        await RunLlmOperationAsync(
            "6レーン差分を抽出中...",
            ct => _llmClient.SendChatAsync(
                new LlmChatRequest(ForumPromptMode.Json, prompt, ExpectJson: true, WorkspaceContext: Workspace),
                ct),
            response =>
            {
                var result = TrilogusPatchApplier.ApplyPatch(Workspace, response.Content);
                if (!result.Success)
                {
                    Workspace.Messages.Add(new TrilogusChatMessage
                    {
                        Sender = "system",
                        Text = result.ErrorMessage ?? "JSONパッチの適用に失敗しました。"
                    });
                    return;
                }

                var msg = $"点線提案を追加しました（ノード +{result.AddedNodeIds.Count}件 / エッジ +{result.AddedEdgeIds.Count}件）";
                if (result.DroppedSystemRequirementCount > 0)
                {
                    msg += $"\nAC止め境界のため system_requirement（{result.DroppedSystemRequirementCount}件）を破棄しました。";
                }

                Workspace.Messages.Add(new TrilogusChatMessage
                {
                    Sender = "system",
                    Text = msg
                });
            });
    }

    public void CancelOngoingRequest()
    {
        if (_activeCts is null)
        {
            return;
        }

        try
        {
            _activeCts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed.
        }
    }

    public async Task AcceptNodeAsync(string tempId)
    {
        var result = TrilogusPatchApplier.AcceptNode(Workspace, tempId);
        if (!result.Accepted)
        {
            return;
        }

        if (string.Equals(SelectedNodeId, tempId, StringComparison.Ordinal))
        {
            SelectedNodeId = result.NewId;
        }

        RefreshDerivedState();
        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task AcceptAllProposedAsync()
    {
        var results = TrilogusPatchApplier.AcceptAllProposed(Workspace);
        var acceptedCount = results.Count(r => r.Accepted);
        if (acceptedCount == 0)
        {
            return;
        }

        var renamed = results.FirstOrDefault(r => string.Equals(r.OldId, SelectedNodeId, StringComparison.Ordinal));
        if (renamed?.NewId is not null)
        {
            SelectedNodeId = renamed.NewId;
        }

        Workspace.Messages.Add(new TrilogusChatMessage
        {
            Sender = "system",
            Text = $"提案ノード {acceptedCount}件を承認し、確定IDを採番しました。"
        });

        RefreshDerivedState();
        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task RejectNodeAsync(string nodeId)
    {
        var result = TrilogusPatchApplier.RejectNode(Workspace, nodeId);
        if (!result.Removed)
        {
            return;
        }

        if (string.Equals(SelectedNodeId, nodeId, StringComparison.Ordinal))
        {
            SelectedNodeId = null;
        }

        RefreshDerivedState();
        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task RejectAllProposedAsync()
    {
        var (removedNodes, _) = TrilogusPatchApplier.RejectAllProposed(Workspace);
        if (removedNodes == 0)
        {
            return;
        }

        if (SelectedNodeId is not null && Workspace.Nodes.All(n => !string.Equals(n.Id, SelectedNodeId, StringComparison.Ordinal)))
        {
            SelectedNodeId = null;
        }

        RefreshDerivedState();
        await PersistAsync();
        NotifyStateChanged();
    }

    public Task DeleteNodeAsync(string nodeId) => RejectNodeAsync(nodeId);

    public async Task SaveNodeAsync(NodeEditRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var title = request.Title.Trim();
        if (string.IsNullOrEmpty(title))
        {
            return;
        }

        var description = request.Description.Trim();
        var stakeholder = request.Kind == TrilogusNodeKind.Wish && !string.IsNullOrWhiteSpace(request.Stakeholder)
            ? request.Stakeholder.Trim()
            : null;
        var tags = request.ViewpointTags
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var bdd = request.Kind == TrilogusNodeKind.TestSpec
            ? new BddSpec
            {
                Given = request.Bdd?.Given?.Trim() ?? string.Empty,
                When = request.Bdd?.When?.Trim() ?? string.Empty,
                Then = request.Bdd?.Then?.Trim() ?? string.Empty
            }
            : null;

        string targetId;
        if (!string.IsNullOrWhiteSpace(request.ExistingNodeId))
        {
            var existing = Workspace.Nodes.FirstOrDefault(n =>
                string.Equals(n.Id, request.ExistingNodeId, StringComparison.Ordinal));
            if (existing is null)
            {
                return;
            }

            targetId = existing.Id;
            existing.Title = title;
            existing.Description = description;
            existing.Stakeholder = stakeholder;
            existing.ViewpointTags = tags.Count > 0 ? tags : null;
            existing.Bdd = bdd;

            Workspace.Edges.RemoveAll(e => string.Equals(e.Target, targetId, StringComparison.Ordinal));
        }
        else
        {
            targetId = StableIdAllocator.AllocateNextAcceptedId(Workspace.Nodes, request.Kind);
            Workspace.Nodes.Add(new TrilogusNode
            {
                Id = targetId,
                Kind = request.Kind,
                Title = title,
                Description = description,
                Stakeholder = stakeholder,
                Status = TrilogusNodeStatus.Accepted,
                ViewpointTags = tags.Count > 0 ? tags : null,
                Bdd = bdd
            });
        }

        if (!string.IsNullOrWhiteSpace(request.ParentNodeId))
        {
            var parentNode = Workspace.Nodes.FirstOrDefault(n =>
                string.Equals(n.Id, request.ParentNodeId, StringComparison.Ordinal));
            var targetNode = Workspace.Nodes.FirstOrDefault(n =>
                string.Equals(n.Id, targetId, StringComparison.Ordinal));

            if (parentNode is not null && targetNode is not null)
            {
                var relation = SixLaneRules.TryGetAllowedRelation(parentNode.Kind, targetNode.Kind, out var expected)
                    ? expected
                    : "related";
                var edgeStatus = parentNode.Status == TrilogusNodeStatus.Accepted
                    && targetNode.Status == TrilogusNodeStatus.Accepted
                    ? TrilogusNodeStatus.Accepted
                    : TrilogusNodeStatus.Proposed;

                Workspace.Edges.Add(new TrilogusEdge
                {
                    Id = AllocateNextEdgeId(),
                    Source = parentNode.Id,
                    Target = targetNode.Id,
                    Relation = relation,
                    Status = edgeStatus
                });
            }
        }

        RefreshDerivedState();
        await PersistAsync();
        NotifyStateChanged();
    }

    private async Task RunLlmOperationAsync(
        string busyText,
        Func<CancellationToken, Task<LlmChatResponse>> operation,
        Action<LlmChatResponse> onSuccess)
    {
        _activeCts?.Dispose();
        _activeCts = new CancellationTokenSource();
        IsBusy = true;
        BusyStatusText = busyText;
        NotifyStateChanged();

        try
        {
            var response = await operation(_activeCts.Token);
            onSuccess(response);
        }
        catch (OperationCanceledException)
        {
            Workspace.Messages.Add(new TrilogusChatMessage
            {
                Sender = "system",
                Text = "生成を中断しました。"
            });
        }
        catch (Exception ex)
        {
            Workspace.Messages.Add(new TrilogusChatMessage
            {
                Sender = "system",
                Text = $"エラー: {ex.Message}"
            });
        }
        finally
        {
            IsBusy = false;
            BusyStatusText = null;
            _activeCts?.Dispose();
            _activeCts = null;
            RefreshDerivedState();
            await PersistAsync();
            NotifyStateChanged();
        }
    }

    private void RefreshDerivedState()
    {
        _canvasLintIssues = CanvasLinter.Validate(Workspace);
        _relatedNodeIds = ComputeRelatedNodeIds(SelectedNodeId);
    }

    private HashSet<string> ComputeRelatedNodeIds(string? rootId)
    {
        var related = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(rootId))
        {
            return related;
        }

        var upstream = new HashSet<string>(StringComparer.Ordinal) { rootId };
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var edge in Workspace.Edges)
            {
                if (upstream.Contains(edge.Target) && upstream.Add(edge.Source))
                {
                    changed = true;
                }
            }
        }

        var downstream = new HashSet<string>(StringComparer.Ordinal) { rootId };
        changed = true;
        while (changed)
        {
            changed = false;
            foreach (var edge in Workspace.Edges)
            {
                if (downstream.Contains(edge.Source) && downstream.Add(edge.Target))
                {
                    changed = true;
                }
            }
        }

        related.UnionWith(upstream);
        related.UnionWith(downstream);
        return related;
    }

    private string AllocateNextEdgeId()
    {
        var max = 0;
        foreach (var edge in Workspace.Edges)
        {
            var match = EdgeNumberRegex.Match(edge.Id);
            if (match.Success
                && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var num)
                && num > max)
            {
                max = num;
            }
        }

        return $"E-{(max + 1).ToString(CultureInfo.InvariantCulture)}";
    }

    private Task PersistAsync() => _storage.SaveAsync(ActivePresetKey, Workspace);

    private void NotifyStateChanged() => OnChange?.Invoke();

    public void Dispose()
    {
        CancelOngoingRequest();
        _activeCts?.Dispose();
    }
}
