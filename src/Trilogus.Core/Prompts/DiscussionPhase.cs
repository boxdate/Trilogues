using System.Text.Json.Serialization;
using Trilogus.Core.Domain;
using Trilogus.Core.Linting;

namespace Trilogus.Core.Prompts;

[JsonConverter(typeof(JsonStringEnumConverter<DiscussionPhase>))]
public enum DiscussionPhase
{
    [JsonStringEnumMemberName("story")]
    Story,

    [JsonStringEnumMemberName("ac")]
    Ac,

    [JsonStringEnumMemberName("evidence")]
    Evidence
}

public sealed record AdvancePhaseResult(
    bool Succeeded,
    DiscussionPhase PreviousPhase,
    DiscussionPhase NextPhase,
    int AcceptedCount,
    string? NextSelectedNodeId,
    IReadOnlyList<string> OtherCandidateIds,
    string TopicBreakLabel,
    IReadOnlyList<LintIssue> BlockingLintIssues);

public static class DiscussionPhaseRules
{
    public static int GetStepNumber(DiscussionPhase phase) => phase switch
    {
        DiscussionPhase.Story => 1,
        DiscussionPhase.Ac => 2,
        DiscussionPhase.Evidence => 3,
        _ => 1
    };

    public static string GetShortLabel(DiscussionPhase phase) => phase switch
    {
        DiscussionPhase.Story => "体験・US",
        DiscussionPhase.Ac => "AC合意",
        DiscussionPhase.Evidence => "TV/TS検証",
        _ => "体験・US"
    };

    public static DiscussionPhase GetNextPhase(DiscussionPhase phase) => phase switch
    {
        DiscussionPhase.Story => DiscussionPhase.Ac,
        DiscussionPhase.Ac => DiscussionPhase.Evidence,
        DiscussionPhase.Evidence => DiscussionPhase.Story,
        _ => DiscussionPhase.Story
    };

    public static string GetTransitionLabel(DiscussionPhase from, DiscussionPhase to) =>
        from == DiscussionPhase.Evidence && to == DiscussionPhase.Story
            ? $"{GetShortLabel(from)} 完了 → 新トピック（{GetShortLabel(to)}）へ"
            : $"{GetShortLabel(from)} 完了 → {GetShortLabel(to)} へ";

    public static AdvancePhaseResult TryAdvancePhase(
        TrilogusWorkspaceDocument workspace,
        DiscussionPhase currentPhase,
        string? currentSelectedNodeId)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var nextPhase = GetNextPhase(currentPhase);
        var transitionLabel = GetTransitionLabel(currentPhase, nextPhase);

        var proposedNodeIds = new HashSet<string>(
            workspace.Nodes.Where(n => n.Status == TrilogusNodeStatus.Proposed).Select(n => n.Id),
            StringComparer.Ordinal);
        var proposedEdgeIds = new HashSet<string>(
            workspace.Edges
                .Where(e => e.Status == TrilogusNodeStatus.Proposed
                    || proposedNodeIds.Contains(e.Source)
                    || proposedNodeIds.Contains(e.Target))
                .Select(e => e.Id),
            StringComparer.Ordinal);

        if (proposedNodeIds.Count > 0 || proposedEdgeIds.Count > 0)
        {
            var blockingIssues = CanvasLinter.Validate(workspace)
                .Where(i => i.Severity == LintSeverity.Error
                    && !string.IsNullOrWhiteSpace(i.TargetId)
                    && (proposedNodeIds.Contains(i.TargetId) || proposedEdgeIds.Contains(i.TargetId)))
                .ToList();

            if (blockingIssues.Count > 0)
            {
                return new AdvancePhaseResult(
                    Succeeded: false,
                    PreviousPhase: currentPhase,
                    NextPhase: currentPhase,
                    AcceptedCount: 0,
                    NextSelectedNodeId: currentSelectedNodeId,
                    OtherCandidateIds: [],
                    TopicBreakLabel: string.Empty,
                    BlockingLintIssues: blockingIssues);
            }
        }

        var acceptedResults = TrilogusPatchApplier.AcceptAllProposed(workspace);
        var acceptedIds = acceptedResults
            .Where(r => r.Accepted && !string.IsNullOrWhiteSpace(r.NewId))
            .Select(r => r.NewId!)
            .ToList();

        var nodeById = workspace.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);

        string? nextSelected = null;
        var otherCandidates = new List<string>();

        if (nextPhase == DiscussionPhase.Ac)
        {
            var newlyAcceptedUs = acceptedIds
                .Where(id => nodeById.TryGetValue(id, out var n) && n.Kind == TrilogusNodeKind.UserStory)
                .ToList();
            if (newlyAcceptedUs.Count > 0)
            {
                nextSelected = newlyAcceptedUs[0];
                otherCandidates.AddRange(newlyAcceptedUs.Skip(1));
            }
            else if (!string.IsNullOrWhiteSpace(currentSelectedNodeId)
                && nodeById.TryGetValue(currentSelectedNodeId, out var currentNode)
                && currentNode.Kind == TrilogusNodeKind.UserStory)
            {
                nextSelected = currentNode.Id;
            }
        }
        else if (nextPhase == DiscussionPhase.Evidence)
        {
            var newlyAcceptedAc = acceptedIds
                .Where(id => nodeById.TryGetValue(id, out var n) && n.Kind == TrilogusNodeKind.AchievementCriterion)
                .ToList();
            if (newlyAcceptedAc.Count > 0)
            {
                nextSelected = newlyAcceptedAc[0];
                otherCandidates.AddRange(newlyAcceptedAc.Skip(1));
            }
            else if (!string.IsNullOrWhiteSpace(currentSelectedNodeId)
                && nodeById.TryGetValue(currentSelectedNodeId, out var currentNode)
                && currentNode.Kind == TrilogusNodeKind.AchievementCriterion)
            {
                nextSelected = currentNode.Id;
            }
        }
        else
        {
            // Moving to a new Story topic clears focus.
            nextSelected = null;
        }

        if (workspace.Messages.Count > 0
            && string.Equals(workspace.Messages[^1].Sender, TrilogusChatSenders.TopicBreak, StringComparison.OrdinalIgnoreCase))
        {
            workspace.Messages[^1].Text = transitionLabel;
        }
        else
        {
            workspace.Messages.Add(new TrilogusChatMessage
            {
                Sender = TrilogusChatSenders.TopicBreak,
                Text = transitionLabel
            });
        }

        return new AdvancePhaseResult(
            Succeeded: true,
            PreviousPhase: currentPhase,
            NextPhase: nextPhase,
            AcceptedCount: acceptedIds.Count,
            NextSelectedNodeId: nextSelected,
            OtherCandidateIds: otherCandidates,
            TopicBreakLabel: transitionLabel,
            BlockingLintIssues: []);
    }
}
