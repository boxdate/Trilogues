using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Trilogus.Core.Bridge;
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
    private readonly OllamaChatClient _ollamaClient;
    private readonly LlmConnectionSettings _llmSettings;
    private readonly WorkspaceStorageService _storage;
    private CancellationTokenSource? _activeCts;
    private CancellationTokenSource? _glossaryCts;
    private string? _preMergeDocumentVersion;
    private string? _preMergeGlossaryDraftJson;
    private HashSet<string> _relatedNodeIds = new(StringComparer.Ordinal);
    private IReadOnlyList<LintIssue> _canvasLintIssues = [];

    public WorkspaceStateService(
        ILlmClient llmClient,
        OllamaChatClient ollamaClient,
        LlmConnectionSettings llmSettings,
        WorkspaceStorageService storage)
    {
        _llmClient = llmClient;
        _ollamaClient = ollamaClient;
        _llmSettings = llmSettings;
        _storage = storage;

        var initial = BuiltInPresets.CreateGarbagePreset();
        ActivePresetKey = initial.Key;
        Workspace = initial.Workspace;
        GlossaryDraftJson = WorkspaceStorageService.SerializeGlossaryDraft(initial.GlossaryDraft);
        RefreshDerivedState();
    }

    public event Action? OnChange;

    public bool IsInitialized { get; private set; }
    public string ActivePresetKey { get; private set; }
    public TrilogusWorkspaceDocument Workspace { get; private set; }
    public DiscussionPhase CurrentPhase { get; private set; } = DiscussionPhase.Story;
    public LaneDisplayMode LaneMode { get; private set; } = LaneDisplayMode.All6;
    public string? SelectedNodeId { get; private set; }
    public IReadOnlySet<string> RelatedNodeIds => _relatedNodeIds;
    public IReadOnlyList<LintIssue> CanvasLintIssues => _canvasLintIssues;
    public bool IsBusy { get; private set; }
    public string? BusyStatusText { get; private set; }
    public string LlmModeName => _llmClient.ModeName;
    public LlmConnectionSettings LlmSettings => _llmSettings;
    public OllamaConnectionStatus ConnectionStatus { get; private set; } = OllamaConnectionStatus.Unknown;
    public string? ConnectionStatusMessage { get; private set; }
    public bool ShowCorsBanner { get; private set; }
    public bool IsCheckingConnection { get; private set; }

    public string GlossaryDraftJson { get; private set; }
    public KnowledgeGraphDocument? BaseReqPipelineDocument { get; private set; }
    public string? BaseDocumentLabel { get; private set; }
    public bool IsExtractingGlossary { get; private set; }
    public string? GlossaryBusyText { get; private set; }
    public string? GlossaryStatusMessage { get; private set; }
    public bool GlossaryStatusIsError { get; private set; }

    public int ProposedNodeCount => Workspace.Nodes.Count(n => n.Status == TrilogusNodeStatus.Proposed);
    public int? LastPromptTokens { get; private set; }
    public int? LastOutputTokens { get; private set; }
    public string? LastDoneReason { get; private set; }
    public int PromptTokenWarningThreshold => (int)(_llmSettings.NumCtx * 0.70);
    public bool IsPromptTokenHigh => LastPromptTokens.HasValue && LastPromptTokens.Value > PromptTokenWarningThreshold;
    public bool SuggestTopicBreakAfterAccept { get; private set; }

    public async Task InitializeAsync()
    {
        if (IsInitialized)
        {
            return;
        }

        var loaded = await _storage.LoadOrDefaultAsync();
        ActivePresetKey = loaded.PresetKey;
        Workspace = loaded.Workspace;
        CurrentPhase = loaded.CurrentPhase;
        if (loaded.LlmSettings is not null)
        {
            _llmSettings.CopyFrom(loaded.LlmSettings);
        }

        GlossaryDraftJson = loaded.GlossaryDraftJson
            ?? WorkspaceStorageService.SerializeGlossaryDraft(new GlossaryDraftPayload());
        SelectedNodeId = null;
        IsInitialized = true;
        RefreshDerivedState();
        NotifyStateChanged();
    }

    public async Task SwitchPresetAsync(string presetKey)
    {
        CancelOngoingRequest();
        CancelGlossaryExtraction();

        var preset = BuiltInPresets.GetByKey(presetKey);
        ActivePresetKey = preset.Key;
        Workspace = preset.Workspace;
        CurrentPhase = DiscussionPhase.Story;
        SelectedNodeId = null;

        // Reset base ReqPipeline JSON and synchronize Glossary draft with target preset.
        BaseReqPipelineDocument = null;
        BaseDocumentLabel = null;
        _preMergeDocumentVersion = null;
        _preMergeGlossaryDraftJson = null;
        GlossaryDraftJson = WorkspaceStorageService.SerializeGlossaryDraft(preset.GlossaryDraft);
        GlossaryStatusMessage = null;
        GlossaryStatusIsError = false;
        LastPromptTokens = null;
        LastOutputTokens = null;
        LastDoneReason = null;
        SuggestTopicBreakAfterAccept = false;

        RefreshDerivedState();
        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task UpdateLlmSettingsAsync(
        bool? useMock = null,
        string? endpointUrl = null,
        string? modelName = null,
        bool? noThink = null,
        int? numCtx = null)
    {
        var endpointOrModelChanged = false;

        if (useMock.HasValue && _llmSettings.UseMock != useMock.Value)
        {
            _llmSettings.UseMock = useMock.Value;
            if (_llmSettings.UseMock)
            {
                ShowCorsBanner = false;
            }
        }

        if (endpointUrl is not null && !string.Equals(_llmSettings.EndpointUrl, endpointUrl, StringComparison.Ordinal))
        {
            _llmSettings.EndpointUrl = endpointUrl;
            endpointOrModelChanged = true;
        }

        if (modelName is not null && !string.Equals(_llmSettings.ModelName, modelName, StringComparison.Ordinal))
        {
            _llmSettings.ModelName = modelName;
            endpointOrModelChanged = true;
        }

        if (noThink.HasValue)
        {
            _llmSettings.NoThink = noThink.Value;
        }

        if (numCtx.HasValue)
        {
            _llmSettings.NumCtx = numCtx.Value;
            _llmSettings.Normalize();
        }

        if (endpointOrModelChanged)
        {
            ConnectionStatus = OllamaConnectionStatus.Unknown;
            ConnectionStatusMessage = null;
        }

        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task CheckOllamaConnectionAsync()
    {
        if (IsCheckingConnection)
        {
            return;
        }

        IsCheckingConnection = true;
        NotifyStateChanged();

        try
        {
            var result = await _ollamaClient.CheckConnectionAsync(
                _llmSettings.EndpointUrl,
                _llmSettings.ModelName);

            ConnectionStatusMessage = result.Message;
            if (result.IsConnected)
            {
                ConnectionStatus = result.ModelFound
                    ? OllamaConnectionStatus.Connected
                    : OllamaConnectionStatus.ModelMissing;
                ShowCorsBanner = false;
            }
            else
            {
                ConnectionStatus = OllamaConnectionStatus.Error;
                ShowCorsBanner = result.IsCorsOrConnectionError;
            }
        }
        finally
        {
            IsCheckingConnection = false;
            NotifyStateChanged();
        }
    }

    public void DismissCorsBanner()
    {
        if (!ShowCorsBanner)
        {
            return;
        }

        ShowCorsBanner = false;
        NotifyStateChanged();
    }

    public async Task UpdateDocMetaAsync(
        string? documentId = null,
        string? documentVersion = null,
        string? schemaVersion = null,
        string? title = null)
    {
        if (documentId is not null)
        {
            Workspace.DocMeta.DocumentId = documentId;
        }

        if (documentVersion is not null)
        {
            Workspace.DocMeta.DocumentVersion = documentVersion;
        }

        if (schemaVersion is not null)
        {
            Workspace.DocMeta.SchemaVersion = schemaVersion;
        }

        if (title is not null)
        {
            Workspace.DocMeta.Title = title;
        }

        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task UpdateGlossaryDraftJsonAsync(string json)
    {
        GlossaryDraftJson = json ?? string.Empty;
        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task LoadBaseDocumentAsync(KnowledgeGraphDocument baseDocument, string? label = null)
    {
        ArgumentNullException.ThrowIfNull(baseDocument);

        // Save initial-mode version & glossary draft only on first transition into merge mode.
        if (BaseReqPipelineDocument is null)
        {
            _preMergeDocumentVersion = Workspace.DocMeta.DocumentVersion;
            _preMergeGlossaryDraftJson = GlossaryDraftJson;
        }

        BaseReqPipelineDocument = baseDocument;
        BaseDocumentLabel = string.IsNullOrWhiteSpace(label) ? baseDocument.DocumentId : label;

        if (!string.IsNullOrWhiteSpace(baseDocument.DocumentId))
        {
            Workspace.DocMeta.DocumentId = baseDocument.DocumentId;
        }

        if (!string.IsNullOrWhiteSpace(baseDocument.SchemaVersion))
        {
            Workspace.DocMeta.SchemaVersion = baseDocument.SchemaVersion;
        }

        if (!string.IsNullOrWhiteSpace(baseDocument.Title))
        {
            Workspace.DocMeta.Title = baseDocument.Title;
        }

        Workspace.DocMeta.DocumentVersion = OwnershipMerger.BumpMinorVersion(baseDocument.DocumentVersion);

        // Reset newGlossaryTerms to [] so existing base glossary terms are not duplicated.
        var resetDraft = new GlossaryDraftPayload
        {
            NewGlossaryTerms = [],
            JourneyInitialStates = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal)
        };
        GlossaryDraftJson = WorkspaceStorageService.SerializeGlossaryDraft(resetDraft);
        GlossaryStatusMessage = null;
        GlossaryStatusIsError = false;

        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task ClearBaseDocumentAsync()
    {
        if (BaseReqPipelineDocument is null)
        {
            return;
        }

        BaseReqPipelineDocument = null;
        BaseDocumentLabel = null;

        if (_preMergeDocumentVersion is not null)
        {
            Workspace.DocMeta.DocumentVersion = _preMergeDocumentVersion;
            _preMergeDocumentVersion = null;
        }

        if (_preMergeGlossaryDraftJson is not null)
        {
            GlossaryDraftJson = _preMergeGlossaryDraftJson;
            _preMergeGlossaryDraftJson = null;
        }

        GlossaryStatusMessage = null;
        GlossaryStatusIsError = false;

        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task ExtractGlossaryAsync()
    {
        if (IsExtractingGlossary || IsBusy)
        {
            return;
        }

        _glossaryCts?.Dispose();
        _glossaryCts = new CancellationTokenSource();
        var ct = _glossaryCts.Token;

        IsExtractingGlossary = true;
        GlossaryStatusMessage = null;
        GlossaryStatusIsError = false;
        GlossaryBusyText = "Glossary 抽出中... 0.0s";
        NotifyStateChanged();

        var sw = Stopwatch.StartNew();
        using var timerCts = new CancellationTokenSource();
        var timerTask = RunElapsedTimerAsync("Glossary 抽出中...", sw, text =>
        {
            GlossaryBusyText = text;
            NotifyStateChanged();
        }, timerCts.Token);

        try
        {
            var prompt = ForumPromptBuilder.BuildGlossaryPrompt(Workspace, BaseReqPipelineDocument);
            var systemPrompt = ForumPromptBuilder.BuildSystemPrompt(ForumPromptMode.Glossary);
            var response = await _llmClient.SendChatAsync(
                new LlmChatRequest(
                    ForumPromptMode.Glossary,
                    prompt,
                    ExpectJson: true,
                    WorkspaceContext: Workspace,
                    BaseDocumentContext: BaseReqPipelineDocument,
                    SystemPrompt: systemPrompt),
                ct);

            RecordTokenUsage(response);

            var cleaned = TrilogusPatchApplier.StripCodeFences(response.Content);
            var parsed = JsonSerializer.Deserialize<GlossaryDraftPayload>(cleaned, ReqPipelineJsonOptions.Default);
            if (parsed is null)
            {
                throw new JsonException("空の JSON が返されました。");
            }

            parsed.NewGlossaryTerms ??= [];
            parsed.JourneyInitialStates ??= new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

            // Only overwrite GlossaryDraftJson after full validation succeeds.
            GlossaryDraftJson = WorkspaceStorageService.SerializeGlossaryDraft(parsed);
            GlossaryStatusIsError = false;
            GlossaryStatusMessage = $"Glossary を抽出しました（新規語彙 {parsed.NewGlossaryTerms.Count} 件 / {sw.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)}s）";
            await PersistAsync();
        }
        catch (OperationCanceledException)
        {
            // Protect existing GlossaryDraftJson on cancel.
            GlossaryStatusIsError = false;
            GlossaryStatusMessage = "Glossary 抽出を中断しました。";
        }
        catch (JsonException ex)
        {
            // Protect existing GlossaryDraftJson on JSON parse failure.
            GlossaryStatusIsError = true;
            GlossaryStatusMessage = $"Glossary 抽出 JSON パース失敗（既存ドラフトを保護しました）: {ex.Message}";
        }
        catch (HttpRequestException ex)
        {
            // Protect existing GlossaryDraftJson on network/CORS or API error.
            GlossaryStatusIsError = true;
            GlossaryStatusMessage = ex.StatusCode is null
                ? $"Glossary 抽出通信エラー（既存ドラフトを保護しました）: {ex.Message}"
                : $"Glossary 抽出 API エラー（既存ドラフトを保護しました）: {ex.Message}";
            if (!_llmSettings.UseMock && ex.StatusCode is null)
            {
                ConnectionStatus = OllamaConnectionStatus.Error;
                ShowCorsBanner = true;
            }
        }
        catch (Exception ex)
        {
            // Protect existing GlossaryDraftJson on unexpected error.
            GlossaryStatusIsError = true;
            GlossaryStatusMessage = $"Glossary 抽出エラー（既存ドラフトを保護しました）: {ex.Message}";
        }
        finally
        {
            await timerCts.CancelAsync();
            try
            {
                await timerTask;
            }
            catch (OperationCanceledException)
            {
                // Expected when stopping timer.
            }

            sw.Stop();
            IsExtractingGlossary = false;
            GlossaryBusyText = null;
            _glossaryCts?.Dispose();
            _glossaryCts = null;
            NotifyStateChanged();
        }
    }

    public void CancelGlossaryExtraction()
    {
        if (_glossaryCts is null)
        {
            return;
        }

        try
        {
            _glossaryCts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed.
        }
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

    public async Task InsertTopicBreakAsync()
    {
        SuggestTopicBreakAfterAccept = false;

        if (Workspace.Messages.Count > 0
            && string.Equals(Workspace.Messages[^1].Sender, TrilogusChatSenders.TopicBreak, StringComparison.OrdinalIgnoreCase))
        {
            NotifyStateChanged();
            return;
        }

        Workspace.Messages.Add(new TrilogusChatMessage
        {
            Sender = TrilogusChatSenders.TopicBreak,
            Text = string.Empty
        });

        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task RemoveMessageAsync(TrilogusChatMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (!Workspace.Messages.Remove(message))
        {
            return;
        }

        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task ExecuteComposerInputAsync(ForumPromptMode mode, string? input)
    {
        if (IsBusy || IsExtractingGlossary)
        {
            return;
        }

        var parsed = SlashCommandParser.Parse(input);
        if (!parsed.IsSlashCommand)
        {
            await SendDiscussionAsync(mode, input);
            return;
        }

        if (!parsed.IsValid || !parsed.Kind.HasValue)
        {
            Workspace.Messages.Add(new TrilogusChatMessage
            {
                Sender = TrilogusChatSenders.System,
                Text = parsed.ErrorMessage ?? "コマンドを解釈できませんでした。"
            });
            await PersistAsync();
            NotifyStateChanged();
            return;
        }

        switch (parsed.Kind.Value)
        {
            case SlashCommandKind.Next:
                await AdvancePhaseAsync();
                break;
            case SlashCommandKind.Story:
                await SetPhaseAsync(DiscussionPhase.Story);
                break;
            case SlashCommandKind.Ac:
                await SetPhaseAsync(DiscussionPhase.Ac);
                break;
            case SlashCommandKind.Tv:
                await SetPhaseAsync(DiscussionPhase.Evidence);
                break;
            case SlashCommandKind.Extract:
                await ExtractMapPatchAsync(parsed.Argument);
                break;
            case SlashCommandKind.Focus:
                await ApplyFocusCommandAsync(parsed.Argument!);
                break;
            case SlashCommandKind.Break:
                await InsertTopicBreakAsync();
                break;
            case SlashCommandKind.Help:
                Workspace.Messages.Add(new TrilogusChatMessage
                {
                    Sender = TrilogusChatSenders.System,
                    Text = SlashCommandParser.FormatHelpText()
                });
                NotifyStateChanged();
                break;
        }
    }

    public async Task SetPhaseAsync(DiscussionPhase phase)
    {
        CurrentPhase = phase;
        SuggestTopicBreakAfterAccept = false;
        Workspace.Messages.Add(new TrilogusChatMessage
        {
            Sender = TrilogusChatSenders.System,
            Text = $"フェーズを [{DiscussionPhaseRules.GetStepNumber(phase)}/3 {DiscussionPhaseRules.GetShortLabel(phase)}] へ切り替えました。"
        });
        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task AdvancePhaseAsync()
    {
        var result = DiscussionPhaseRules.TryAdvancePhase(Workspace, CurrentPhase, SelectedNodeId);
        if (!result.Succeeded)
        {
            var lines = new List<string> { "未承認ノードに整合性エラーがあるため完了できません（修正または却下後に再度 /next を実行してください）:" };
            foreach (var issue in result.BlockingLintIssues)
            {
                lines.Add($"- {issue.Message}");
            }

            Workspace.Messages.Add(new TrilogusChatMessage
            {
                Sender = TrilogusChatSenders.System,
                Text = string.Join('\n', lines)
            });
            await PersistAsync();
            NotifyStateChanged();
            return;
        }

        CurrentPhase = result.NextPhase;
        SelectedNodeId = result.NextSelectedNodeId;
        SuggestTopicBreakAfterAccept = false;

        if (result.AcceptedCount > 0 || result.OtherCandidateIds.Count > 0)
        {
            var summary = result.AcceptedCount > 0
                ? $"提案ノード {result.AcceptedCount}件を承認し、[{DiscussionPhaseRules.GetStepNumber(CurrentPhase)}/3 {DiscussionPhaseRules.GetShortLabel(CurrentPhase)}] へ進みました。"
                : $"[{DiscussionPhaseRules.GetStepNumber(CurrentPhase)}/3 {DiscussionPhaseRules.GetShortLabel(CurrentPhase)}] へ進みました。";

            if (!string.IsNullOrWhiteSpace(SelectedNodeId))
            {
                summary += $" 対象: {SelectedNodeId}";
            }

            if (result.OtherCandidateIds.Count > 0)
            {
                summary += $"\n他の候補: {string.Join(", ", result.OtherCandidateIds)}（切替は /focus <ID>）";
            }

            Workspace.Messages.Add(new TrilogusChatMessage
            {
                Sender = TrilogusChatSenders.System,
                Text = summary
            });
        }

        RefreshDerivedState();
        await PersistAsync();
        NotifyStateChanged();
    }

    private async Task ApplyFocusCommandAsync(string targetArg)
    {
        var trimmed = targetArg.Trim();
        if (string.Equals(trimmed, "clear", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "none", StringComparison.OrdinalIgnoreCase))
        {
            SelectedNodeId = null;
            RefreshDerivedState();
            Workspace.Messages.Add(new TrilogusChatMessage
            {
                Sender = TrilogusChatSenders.System,
                Text = "対象ノードの選択を解除しました。"
            });
            await PersistAsync();
            NotifyStateChanged();
            return;
        }

        var match = Workspace.Nodes.FirstOrDefault(n =>
            string.Equals(n.Id, trimmed, StringComparison.OrdinalIgnoreCase));
        if (match is null)
        {
            Workspace.Messages.Add(new TrilogusChatMessage
            {
                Sender = TrilogusChatSenders.System,
                Text = $"ノード '{trimmed}' が見つかりません。"
            });
            NotifyStateChanged();
            return;
        }

        SelectedNodeId = match.Id;
        RefreshDerivedState();
        Workspace.Messages.Add(new TrilogusChatMessage
        {
            Sender = TrilogusChatSenders.System,
            Text = $"対象ノードを {match.Id}（{match.Title}）に設定しました。"
        });
        await PersistAsync();
        NotifyStateChanged();
    }

    public async Task SendDiscussionAsync(ForumPromptMode mode, string? poInput)
    {
        if (IsBusy || IsExtractingGlossary)
        {
            return;
        }

        var trimmed = poInput?.Trim();
        if (!string.IsNullOrEmpty(trimmed))
        {
            Workspace.Messages.Add(new TrilogusChatMessage
            {
                Sender = TrilogusChatSenders.Po,
                Text = trimmed
            });
        }
        else if (Workspace.Messages.Count == 0)
        {
            return;
        }

        SuggestTopicBreakAfterAccept = false;

        var prompt = ForumPromptBuilder.BuildChatPrompt(
            mode,
            Workspace,
            focusedNodeIds: RelatedNodeIds,
            currentPhase: CurrentPhase,
            selectedNodeId: SelectedNodeId);
        var systemPrompt = ForumPromptBuilder.BuildSystemPrompt(mode);
        var busyText = mode switch
        {
            ForumPromptMode.Cicero => "キケロが整理中...",
            ForumPromptMode.Cato => "カトーが検証中...",
            _ => "キケロとカトーが議論中..."
        };

        await RunLlmOperationAsync(
            busyText,
            ct => _llmClient.SendChatAsync(
                new LlmChatRequest(
                    mode,
                    prompt,
                    ExpectJson: false,
                    WorkspaceContext: Workspace,
                    SystemPrompt: systemPrompt),
                ct),
            response =>
            {
                Workspace.Messages.Add(new TrilogusChatMessage
                {
                    Sender = TrilogusChatSenders.Ai,
                    Text = response.Content
                });
            });
    }

    public async Task ExtractMapPatchAsync(string? extraInstruction = null)
    {
        if (IsBusy || IsExtractingGlossary)
        {
            return;
        }

        var trimmed = extraInstruction?.Trim();
        if (!string.IsNullOrEmpty(trimmed))
        {
            Workspace.Messages.Add(new TrilogusChatMessage
            {
                Sender = TrilogusChatSenders.Po,
                Text = trimmed
            });
            SuggestTopicBreakAfterAccept = false;
        }

        var prompt = ForumPromptBuilder.BuildChatPrompt(
            ForumPromptMode.Json,
            Workspace,
            trimmed,
            focusedNodeIds: RelatedNodeIds,
            currentPhase: CurrentPhase,
            selectedNodeId: SelectedNodeId);
        var systemPrompt = ForumPromptBuilder.BuildSystemPrompt(ForumPromptMode.Json);

        await RunLlmOperationAsync(
            "6レーン差分を抽出中...",
            ct => _llmClient.SendChatAsync(
                new LlmChatRequest(
                    ForumPromptMode.Json,
                    prompt,
                    ExpectJson: true,
                    WorkspaceContext: Workspace,
                    SystemPrompt: systemPrompt),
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

                if (result.SkippedUnknownKinds.Count > 0)
                {
                    msg += $"\n未知の kind（{result.SkippedUnknownKinds.Count}件: {string.Join(", ", result.SkippedUnknownKinds)}）をスキップしました。";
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
            Sender = TrilogusChatSenders.System,
            Text = $"提案ノード {acceptedCount}件を承認し、確定IDを採番しました。"
        });

        SuggestTopicBreakAfterAccept = true;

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
        BusyStatusText = $"{busyText} 0.0s";
        NotifyStateChanged();

        var sw = Stopwatch.StartNew();
        using var timerCts = new CancellationTokenSource();
        var timerTask = RunElapsedTimerAsync(busyText, sw, text =>
        {
            BusyStatusText = text;
            NotifyStateChanged();
        }, timerCts.Token);

        try
        {
            var response = await operation(_activeCts.Token);
            RecordTokenUsage(response);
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
        catch (HttpRequestException ex)
        {
            if (!_llmSettings.UseMock && ex.StatusCode is null)
            {
                ConnectionStatus = OllamaConnectionStatus.Error;
                ShowCorsBanner = true;
            }

            Workspace.Messages.Add(new TrilogusChatMessage
            {
                Sender = "system",
                Text = ex.StatusCode is null
                    ? $"通信エラー: {ex.Message}"
                    : $"API エラー: {ex.Message}"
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
            await timerCts.CancelAsync();
            try
            {
                await timerTask;
            }
            catch (OperationCanceledException)
            {
                // Expected when stopping timer.
            }

            sw.Stop();
            IsBusy = false;
            BusyStatusText = null;
            _activeCts?.Dispose();
            _activeCts = null;
            RefreshDerivedState();
            await PersistAsync();
            NotifyStateChanged();
        }
    }

    private static async Task RunElapsedTimerAsync(
        string baseText,
        Stopwatch stopwatch,
        Action<string> onTick,
        CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        while (await timer.WaitForNextTickAsync(ct))
        {
            var secs = stopwatch.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
            onTick($"{baseText} {secs}s");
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

    private void RecordTokenUsage(LlmChatResponse response)
    {
        if (response.PromptTokens.HasValue || response.OutputTokens.HasValue || !string.IsNullOrWhiteSpace(response.DoneReason))
        {
            LastPromptTokens = response.PromptTokens;
            LastOutputTokens = response.OutputTokens;
            LastDoneReason = response.DoneReason;
        }
    }

    private Task PersistAsync() => _storage.SaveAsync(ActivePresetKey, Workspace, _llmSettings, GlossaryDraftJson, CurrentPhase);

    private void NotifyStateChanged() => OnChange?.Invoke();

    public void Dispose()
    {
        CancelOngoingRequest();
        CancelGlossaryExtraction();
        _activeCts?.Dispose();
        _glossaryCts?.Dispose();
    }
}
