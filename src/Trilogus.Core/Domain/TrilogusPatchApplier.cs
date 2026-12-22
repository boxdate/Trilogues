using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Trilogus.Core.Bridge;

namespace Trilogus.Core.Domain;

public sealed class PatchApplyResult
{
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }
    public string? Role { get; init; }
    public string? Message { get; init; }
    public List<string> AddedNodeIds { get; init; } = [];
    public List<string> AddedEdgeIds { get; init; } = [];
    public int DroppedSystemRequirementCount { get; init; }
    public int SkippedUnknownKindCount { get; init; }
    public List<string> SkippedUnknownKinds { get; init; } = [];
    public int SkippedInvalidEdgeCount { get; init; }
    public Dictionary<string, string> RemappedTempIds { get; init; } = new(StringComparer.Ordinal);
}

public sealed record AcceptNodeResult(
    bool Accepted,
    string OldId,
    string? NewId,
    int PromotedEdgeCount);

public sealed record RejectNodeResult(
    bool Removed,
    int RemovedEdgeCount);

public static class TrilogusPatchApplier
{
    private static readonly Regex EdgeNumberRegex = new(@"^E-(\d+)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string StripCodeFences(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var trimmed = raw.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var lines = trimmed.Replace("\r\n", "\n").Split('\n');
            if (lines.Length >= 2 && lines[^1].Trim() == "```")
            {
                return string.Join('\n', lines[1..^1]).Trim();
            }
        }

        return trimmed;
    }

    public static PatchApplyResult ApplyPatch(TrilogusWorkspaceDocument workspace, string rawJson)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var cleaned = StripCodeFences(rawJson);
        TrilogusPatchPayload? patch;
        try
        {
            patch = JsonSerializer.Deserialize<TrilogusPatchPayload>(cleaned, ReqPipelineJsonOptions.Default);
        }
        catch (JsonException ex)
        {
            return new PatchApplyResult
            {
                Success = false,
                ErrorMessage = $"JSONパース失敗: {ex.Message}"
            };
        }

        if (patch is null)
        {
            return new PatchApplyResult
            {
                Success = false,
                ErrorMessage = "JSONパース失敗: ペイロードが空です。"
            };
        }

        return ApplyPatch(workspace, patch);
    }

    public static PatchApplyResult ApplyPatch(TrilogusWorkspaceDocument workspace, TrilogusPatchPayload patch)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(patch);

        var existingIds = new HashSet<string>(workspace.Nodes.Select(n => n.Id), StringComparer.Ordinal);
        var idRemap = new Dictionary<string, string>(StringComparer.Ordinal);
        var addedNodeIds = new List<string>();
        var addedEdgeIds = new List<string>();
        var droppedReqCount = 0;
        var skippedUnknownKinds = new List<string>();
        var skippedInvalidEdgeCount = 0;

        if (patch.AddNodes is not null)
        {
            foreach (var rawNode in patch.AddNodes)
            {
                if (rawNode is null)
                {
                    continue;
                }

                if (SixLaneRules.IsForbiddenSystemRequirementKind(rawNode.Kind))
                {
                    droppedReqCount++;
                    continue;
                }

                if (!SixLaneRules.TryParseKindWithAliases(rawNode.Kind, out var kind))
                {
                    skippedUnknownKinds.Add(string.IsNullOrWhiteSpace(rawNode.Kind) ? "(空)" : rawNode.Kind.Trim());
                    continue;
                }

                var requestedId = !string.IsNullOrWhiteSpace(rawNode.TempId)
                    ? rawNode.TempId.Trim()
                    : !string.IsNullOrWhiteSpace(rawNode.Id)
                        ? rawNode.Id.Trim()
                        : null;

                string resolvedId;
                if (requestedId is null)
                {
                    resolvedId = AllocateDeterministicTempId(existingIds, SixLaneRules.GetPrefix(kind));
                }
                else if (existingIds.Contains(requestedId))
                {
                    resolvedId = ResolveUniqueSuffixedId(existingIds, requestedId);
                    idRemap[requestedId] = resolvedId;
                }
                else
                {
                    resolvedId = requestedId;
                }

                existingIds.Add(resolvedId);

                var tags = rawNode.ViewpointTags?
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Select(t => t.Trim())
                    .ToList();

                workspace.Nodes.Add(new TrilogusNode
                {
                    Id = resolvedId,
                    Kind = kind,
                    Title = string.IsNullOrWhiteSpace(rawNode.Title) ? "(無題)" : rawNode.Title.Trim(),
                    Description = rawNode.Description?.Trim() ?? string.Empty,
                    Stakeholder = string.IsNullOrWhiteSpace(rawNode.Stakeholder) ? null : rawNode.Stakeholder.Trim(),
                    Status = TrilogusNodeStatus.Proposed,
                    ViewpointTags = tags is { Count: > 0 } ? tags : null,
                    Bdd = kind == TrilogusNodeKind.TestSpec && rawNode.Bdd is not null
                        ? new BddSpec
                        {
                            Given = rawNode.Bdd.Given ?? string.Empty,
                            When = rawNode.Bdd.When ?? string.Empty,
                            Then = rawNode.Bdd.Then ?? string.Empty
                        }
                        : null
                });

                addedNodeIds.Add(resolvedId);
            }
        }

        var nextEdgeNum = FindMaxEdgeNumber(workspace.Edges) + 1;
        var validNodeIds = new HashSet<string>(workspace.Nodes.Select(n => n.Id), StringComparer.Ordinal);

        if (patch.AddEdges is not null)
        {
            foreach (var rawEdge in patch.AddEdges)
            {
                if (rawEdge is null || string.IsNullOrWhiteSpace(rawEdge.Source) || string.IsNullOrWhiteSpace(rawEdge.Target))
                {
                    skippedInvalidEdgeCount++;
                    continue;
                }

                var rawSrc = rawEdge.Source.Trim();
                var rawTgt = rawEdge.Target.Trim();
                var src = idRemap.TryGetValue(rawSrc, out var mappedSrc) ? mappedSrc : rawSrc;
                var tgt = idRemap.TryGetValue(rawTgt, out var mappedTgt) ? mappedTgt : rawTgt;

                if (!validNodeIds.Contains(src) || !validNodeIds.Contains(tgt))
                {
                    skippedInvalidEdgeCount++;
                    continue;
                }

                var edgeId = $"E-{nextEdgeNum.ToString(CultureInfo.InvariantCulture)}";
                nextEdgeNum++;

                workspace.Edges.Add(new TrilogusEdge
                {
                    Id = edgeId,
                    Source = src,
                    Target = tgt,
                    Relation = string.IsNullOrWhiteSpace(rawEdge.Relation) ? "related" : rawEdge.Relation.Trim(),
                    Status = TrilogusNodeStatus.Proposed
                });

                addedEdgeIds.Add(edgeId);
            }
        }

        return new PatchApplyResult
        {
            Success = true,
            Role = patch.Role,
            Message = patch.Message,
            AddedNodeIds = addedNodeIds,
            AddedEdgeIds = addedEdgeIds,
            DroppedSystemRequirementCount = droppedReqCount,
            SkippedUnknownKindCount = skippedUnknownKinds.Count,
            SkippedUnknownKinds = skippedUnknownKinds,
            SkippedInvalidEdgeCount = skippedInvalidEdgeCount,
            RemappedTempIds = idRemap
        };
    }

    public static AcceptNodeResult AcceptNode(TrilogusWorkspaceDocument workspace, string tempId)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var node = workspace.Nodes.FirstOrDefault(n => string.Equals(n.Id, tempId, StringComparison.Ordinal));
        if (node is null || node.Status == TrilogusNodeStatus.Accepted)
        {
            return new AcceptNodeResult(false, tempId, null, 0);
        }

        var newId = StableIdAllocator.AllocateNextAcceptedId(workspace.Nodes, node.Kind);
        node.Id = newId;
        node.Status = TrilogusNodeStatus.Accepted;

        var acceptedSet = new HashSet<string>(
            workspace.Nodes.Where(n => n.Status == TrilogusNodeStatus.Accepted).Select(n => n.Id),
            StringComparer.Ordinal);

        var promotedEdges = 0;
        foreach (var edge in workspace.Edges)
        {
            if (string.Equals(edge.Source, tempId, StringComparison.Ordinal))
            {
                edge.Source = newId;
            }

            if (string.Equals(edge.Target, tempId, StringComparison.Ordinal))
            {
                edge.Target = newId;
            }

            if (edge.Status != TrilogusNodeStatus.Accepted
                && acceptedSet.Contains(edge.Source)
                && acceptedSet.Contains(edge.Target))
            {
                edge.Status = TrilogusNodeStatus.Accepted;
                promotedEdges++;
            }
        }

        return new AcceptNodeResult(true, tempId, newId, promotedEdges);
    }

    public static List<AcceptNodeResult> AcceptAllProposed(TrilogusWorkspaceDocument workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var proposedIds = workspace.Nodes
            .Where(n => n.Status == TrilogusNodeStatus.Proposed)
            .Select(n => n.Id)
            .ToList();

        var results = new List<AcceptNodeResult>(proposedIds.Count);
        foreach (var id in proposedIds)
        {
            results.Add(AcceptNode(workspace, id));
        }

        return results;
    }

    public static RejectNodeResult RejectNode(TrilogusWorkspaceDocument workspace, string nodeId)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var removedNodes = workspace.Nodes.RemoveAll(n => string.Equals(n.Id, nodeId, StringComparison.Ordinal));
        var removedEdges = workspace.Edges.RemoveAll(e =>
            string.Equals(e.Source, nodeId, StringComparison.Ordinal) ||
            string.Equals(e.Target, nodeId, StringComparison.Ordinal));

        return new RejectNodeResult(removedNodes > 0, removedEdges);
    }

    public static (int RemovedNodes, int RemovedEdges) RejectAllProposed(TrilogusWorkspaceDocument workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var proposedIds = new HashSet<string>(
            workspace.Nodes.Where(n => n.Status == TrilogusNodeStatus.Proposed).Select(n => n.Id),
            StringComparer.Ordinal);

        if (proposedIds.Count == 0)
        {
            return (0, 0);
        }

        var removedNodes = workspace.Nodes.RemoveAll(n => proposedIds.Contains(n.Id));
        var removedEdges = workspace.Edges.RemoveAll(e => proposedIds.Contains(e.Source) || proposedIds.Contains(e.Target));
        return (removedNodes, removedEdges);
    }

    private static string ResolveUniqueSuffixedId(HashSet<string> existingIds, string baseId)
    {
        var suffix = 2;
        while (true)
        {
            var candidate = $"{baseId}-{suffix.ToString(CultureInfo.InvariantCulture)}";
            if (!existingIds.Contains(candidate))
            {
                return candidate;
            }

            suffix++;
        }
    }

    private static string AllocateDeterministicTempId(HashSet<string> existingIds, string prefix)
    {
        var index = 1;
        while (true)
        {
            var candidate = $"T-{prefix}-{index.ToString(CultureInfo.InvariantCulture)}";
            if (!existingIds.Contains(candidate))
            {
                return candidate;
            }

            index++;
        }
    }

    private static int FindMaxEdgeNumber(IEnumerable<TrilogusEdge> edges)
    {
        var max = 0;
        foreach (var edge in edges)
        {
            var m = EdgeNumberRegex.Match(edge.Id);
            if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var num))
            {
                if (num > max)
                {
                    max = num;
                }
            }
        }

        return max;
    }
}
