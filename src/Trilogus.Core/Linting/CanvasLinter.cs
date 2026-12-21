using Trilogus.Core.Domain;

namespace Trilogus.Core.Linting;

public static class CanvasLinter
{
    public const string CodeBddMissing = "CANVAS-BDD";
    public const string CodeOrphanEdge = "CANVAS-ORPHAN";
    public const string CodeForbiddenTransition = "CANVAS-TRANSITION";
    public const string CodeRelationMismatch = "CANVAS-RELATION";

    public static IReadOnlyList<LintIssue> Validate(TrilogusWorkspaceDocument workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        return Validate(workspace.Nodes, workspace.Edges);
    }

    public static IReadOnlyList<LintIssue> Validate(
        IEnumerable<TrilogusNode> nodes,
        IEnumerable<TrilogusEdge> edges)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(edges);

        var issues = new List<LintIssue>();
        var nodeList = nodes.ToList();
        var nodeMap = nodeList
            .Where(n => !string.IsNullOrWhiteSpace(n.Id))
            .GroupBy(n => n.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        foreach (var node in nodeList)
        {
            if (node.Kind == TrilogusNodeKind.TestSpec)
            {
                if (node.Bdd is null
                    || string.IsNullOrWhiteSpace(node.Bdd.Given)
                    || string.IsNullOrWhiteSpace(node.Bdd.When)
                    || string.IsNullOrWhiteSpace(node.Bdd.Then))
                {
                    issues.Add(new LintIssue(
                        LintSeverity.Error,
                        CodeBddMissing,
                        $"[{node.Id}] test_spec に Given / When / Then が不足しています。",
                        node.Id));
                }
            }
        }

        foreach (var edge in edges)
        {
            TrilogusNode? src = null;
            TrilogusNode? tgt = null;
            var hasSrc = !string.IsNullOrWhiteSpace(edge.Source) && nodeMap.TryGetValue(edge.Source, out src);
            var hasTgt = !string.IsNullOrWhiteSpace(edge.Target) && nodeMap.TryGetValue(edge.Target, out tgt);
            if (!hasSrc || !hasTgt || src is null || tgt is null)
            {
                issues.Add(new LintIssue(
                    LintSeverity.Error,
                    CodeOrphanEdge,
                    $"エッジ ({edge.Source} -> {edge.Target}) の参照先が存在しません。",
                    edge.Id));
                continue;
            }

            if (!SixLaneRules.TryGetAllowedRelation(src.Kind, tgt.Kind, out var expectedRelation))
            {
                issues.Add(new LintIssue(
                    LintSeverity.Error,
                    CodeForbiddenTransition,
                    $"禁止された6レーン遷移: {src.Id}({SixLaneRules.GetKindName(src.Kind)}) -> {tgt.Id}({SixLaneRules.GetKindName(tgt.Kind)})",
                    edge.Id));
            }
            else if (!string.Equals(edge.Relation, expectedRelation, StringComparison.Ordinal))
            {
                issues.Add(new LintIssue(
                    LintSeverity.Error,
                    CodeRelationMismatch,
                    $"リレーション不一致: {src.Id} -> {tgt.Id} は '{expectedRelation}' であるべきです（現在: '{edge.Relation}'）",
                    edge.Id));
            }
        }

        return issues;
    }
}
