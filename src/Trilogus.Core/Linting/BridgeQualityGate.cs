using System.Text.RegularExpressions;
using Trilogus.Core.Bridge;

namespace Trilogus.Core.Linting;

public static class BridgeQualityGate
{
    public const string CodeEventMissing = "BRIDGE-WARN-EVT";
    public const string CodeFsmMissing = "BRIDGE-WARN-FSM";
    public const string CodeNonInitialFirst = "BRIDGE-WARN-INIT";
    public const string CodePrefixMismatch = "BRIDGE-WARN-PREFIX";
    public const string CodeFsmPreview = "BRIDGE-INFO-FSM";
    public const string CodeLateralImpact = "BRIDGE-INFO-LATERAL";

    private static readonly Regex NonInitialStateRegex = new(
        @"^(resolved|confirmed|completed|done|finished|closed|approved|success|succeeded|active|accepted|verified|published|paid|shipped|ready|valid|enabled|running|matched|selected|delivered)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static BridgeQualityGateResult Evaluate(KnowledgeGraphDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var issues = new List<LintIssue>();
        var fsmSummaries = new List<FsmInitialStateSummary>();

        var glossaryList = document.Glossary ?? [];
        var acCount = (document.AchievementCriteria ?? []).Count;

        var eventTerms = glossaryList
            .Where(g => string.Equals(g.ConceptType, ReqPipelineConceptTypes.Event, StringComparison.Ordinal))
            .ToList();
        var lifecycleTerms = glossaryList
            .Where(g => string.Equals(g.ConceptType, ReqPipelineConceptTypes.LifecycleState, StringComparison.Ordinal))
            .ToList();
        var stateVarTerms = glossaryList
            .Where(g => string.Equals(g.ConceptType, ReqPipelineConceptTypes.StateVariable, StringComparison.Ordinal))
            .ToList();

        // 1) Event extraction check
        if (acCount > 0 && eventTerms.Count == 0)
        {
            issues.Add(new LintIssue(
                LintSeverity.Warning,
                CodeEventMissing,
                "Event 語彙が 0 件です。User Story / AC / TS(When句) から各 AC につき最低 1 件以上の Event（TERM-EVT-###）を抽出してください。"));
        }
        else if (acCount > 0 && eventTerms.Count < acCount)
        {
            issues.Add(new LintIssue(
                LintSeverity.Warning,
                CodeEventMissing,
                $"Event 語彙数 ({eventTerms.Count}件) が確定 AC 件数 ({acCount}件) 未満です。取りこぼしたユーザー操作・外部トリガーがないか確認してください。"));
        }

        // 2) LifecycleState presence check
        if (acCount > 0 && lifecycleTerms.Count == 0)
        {
            issues.Add(new LintIssue(
                LintSeverity.Warning,
                CodeFsmMissing,
                "LifecycleState 語彙が 0 件のため、ReqPipeline の FSM タブが空になります。イベントを受けて遷移する主役の状態を StateVariable ではなく LifecycleState（TERM-LC-###）に分類してください。"));
        }

        // 3) LifecycleState Index 0 initial state check + FSM summary + prefix check
        foreach (var lc in lifecycleTerms)
        {
            var vals = lc.LogicalType?.AllowedValues ?? [];
            if (vals.Count > 0)
            {
                var initialState = vals[0];
                var others = vals.Skip(1).ToList();
                fsmSummaries.Add(new FsmInitialStateSummary(lc.Id, lc.CanonicalName, initialState, others));

                var othersText = others.Count > 0 ? $" → {string.Join(", ", others)}" : string.Empty;
                issues.Add(new LintIssue(
                    LintSeverity.Info,
                    CodeFsmPreview,
                    $"FSM対象 (LifecycleState): {lc.Id} {lc.CanonicalName} [Initial(Index 0): {initialState}]{othersText}",
                    lc.Id));

                if (NonInitialStateRegex.IsMatch(initialState))
                {
                    issues.Add(new LintIssue(
                        LintSeverity.Warning,
                        CodeNonInitialFirst,
                        $"LifecycleState '{lc.Id}' ({lc.CanonicalName}) の先頭要素 '{initialState}' が確定/完了系に見えます。ReqPipeline の FSM は Index 0 を Initial 状態（LINT-012 起点）として扱うため、初期状態（Unknown / Unconfirmed / Idle 等）を先頭に置いてください。",
                        lc.Id));
                }
            }

            if (!string.IsNullOrEmpty(lc.Id) && lc.Id.StartsWith("TERM-SV-", StringComparison.Ordinal))
            {
                issues.Add(new LintIssue(
                    LintSeverity.Warning,
                    CodePrefixMismatch,
                    $"LifecycleState '{lc.Id}' ({lc.CanonicalName}) の ID プレフィックスが TERM-SV- になっています（推奨: TERM-LC-###）。",
                    lc.Id));
            }
        }

        foreach (var sv in stateVarTerms)
        {
            if (!string.IsNullOrEmpty(sv.Id) && sv.Id.StartsWith("TERM-LC-", StringComparison.Ordinal))
            {
                issues.Add(new LintIssue(
                    LintSeverity.Warning,
                    CodePrefixMismatch,
                    $"StateVariable '{sv.Id}' ({sv.CanonicalName}) の ID プレフィックスが TERM-LC- になっています（推奨: TERM-SV-###）。",
                    sv.Id));
            }
        }

        // 4) Lateral Impact Preview
        var lateralImpacts = LateralImpactPreviewer.Detect(document);
        foreach (var link in lateralImpacts)
        {
            var label = !string.IsNullOrWhiteSpace(link.CanonicalName)
                ? $"{link.TermId} ({link.CanonicalName})"
                : link.TermId;
            issues.Add(new LintIssue(
                LintSeverity.Info,
                CodeLateralImpact,
                $"横展開影響（Lateral Impact）検出: {string.Join(" ↔ ", link.AchievementCriterionIds)} が共有状態 {label} で接続されています。",
                link.TermId));
        }

        var stats = new GlossaryStats(
            Total: glossaryList.Count,
            Events: eventTerms.Count,
            LifecycleStates: lifecycleTerms.Count,
            StateVariables: stateVarTerms.Count);

        return new BridgeQualityGateResult(issues, fsmSummaries, stats, lateralImpacts);
    }
}
