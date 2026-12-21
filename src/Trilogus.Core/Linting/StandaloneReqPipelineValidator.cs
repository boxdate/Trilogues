using System.Text.RegularExpressions;
using Trilogus.Core.Bridge;

namespace Trilogus.Core.Linting;

public sealed class StandaloneReqPipelineValidator : IReqPipelinePreflightValidator
{
    private static readonly HashSet<string> SupportedSchemaVersions = new(StringComparer.Ordinal)
    {
        "2.0", "2.1", "2.2", "2.3"
    };

    private static readonly Regex SymbolRegex = new(
        @"^[A-Za-z][A-Za-z0-9_]*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public PreflightValidationResult Validate(KnowledgeGraphDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var issues = new List<LintIssue>();

        // 1) Root schema checks
        if (string.IsNullOrWhiteSpace(document.SchemaVersion) || !SupportedSchemaVersions.Contains(document.SchemaVersion))
        {
            issues.Add(new LintIssue(
                LintSeverity.Error,
                "SCHEMA",
                $"schemaVersion '{document.SchemaVersion}' は受理範囲外です（2.0〜2.3）。"));
        }

        if (document.Language is not ("ja" or "en"))
        {
            issues.Add(new LintIssue(
                LintSeverity.Error,
                "SCHEMA",
                $"language は \"ja\" または \"en\" を明示してください（現在: '{document.Language}'）。"));
        }

        if (!string.IsNullOrEmpty(document.DocumentVersion)
            && document.DocumentVersion.StartsWith("v", StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(new LintIssue(
                LintSeverity.Warning,
                "META",
                $"documentVersion '{document.DocumentVersion}' に先頭 'v' が付いています（UI Diff で二重 v になります）。"));
        }

        // 2) Glossary checks (SCHEMA, LINT-009, LINT-010, LINT-011)
        var termById = new Dictionary<string, ApprovedGlossaryTerm>(StringComparer.Ordinal);
        var seenCanonical = new HashSet<string>(StringComparer.Ordinal);
        var deprecatedList = new List<(string TermId, string Label)>();

        foreach (var term in document.Glossary ?? [])
        {
            if (string.IsNullOrWhiteSpace(term.Id))
            {
                issues.Add(new LintIssue(LintSeverity.Error, "LINT-009", "Glossary 項目に id がありません。"));
            }
            else if (!termById.TryAdd(term.Id, term))
            {
                issues.Add(new LintIssue(
                    LintSeverity.Error,
                    "LINT-009",
                    $"Glossary id '{term.Id}' が重複しています。",
                    term.Id));
            }

            if (string.IsNullOrWhiteSpace(term.CanonicalName) || !SymbolRegex.IsMatch(term.CanonicalName))
            {
                issues.Add(new LintIssue(
                    LintSeverity.Error,
                    "LINT-009",
                    $"'{term.Id}' の canonicalName '{term.CanonicalName}' が ASCII 規約 (^[A-Za-z][A-Za-z0-9_]*$) 違反です。",
                    term.Id));
            }
            else if (!seenCanonical.Add(term.CanonicalName))
            {
                issues.Add(new LintIssue(
                    LintSeverity.Error,
                    "LINT-009",
                    $"canonicalName '{term.CanonicalName}' がドキュメント内で重複しています。",
                    term.Id));
            }

            if (!ReqPipelineConceptTypes.IsValid(term.ConceptType))
            {
                issues.Add(new LintIssue(
                    LintSeverity.Error,
                    "SCHEMA",
                    $"'{term.Id}' の conceptType '{term.ConceptType}' が不正です。",
                    term.Id));
            }

            var lt = term.LogicalType ?? new GlossaryLogicalType();
            if (string.Equals(lt.Kind, ReqPipelineLogicalTypeKinds.Enum, StringComparison.Ordinal))
            {
                var vals = lt.AllowedValues ?? [];
                if (vals.Count == 0)
                {
                    issues.Add(new LintIssue(
                        LintSeverity.Error,
                        "LINT-009",
                        $"Enum 語彙 '{term.Id}' の allowedValues が空です。",
                        term.Id));
                }

                var seenVals = new HashSet<string>(StringComparer.Ordinal);
                foreach (var v in vals)
                {
                    if (string.IsNullOrEmpty(v) || !SymbolRegex.IsMatch(v))
                    {
                        issues.Add(new LintIssue(
                            LintSeverity.Error,
                            "LINT-009",
                            $"'{term.Id}' の allowedValue '{v}' が ASCII 規約違反です。",
                            term.Id));
                    }

                    if (!seenVals.Add(v ?? string.Empty))
                    {
                        issues.Add(new LintIssue(
                            LintSeverity.Error,
                            "LINT-009",
                            $"'{term.Id}' の allowedValue '{v}' が重複しています。",
                            term.Id));
                    }
                }

                if (lt.ValueLabels is not null)
                {
                    foreach (var key in lt.ValueLabels.Keys)
                    {
                        if (!seenVals.Contains(key))
                        {
                            issues.Add(new LintIssue(
                                LintSeverity.Error,
                                "LINT-010",
                                $"'{term.Id}' の valueLabels キー '{key}' が allowedValues に存在しません。",
                                term.Id));
                        }
                    }
                }
            }
            else if (string.Equals(lt.Kind, ReqPipelineLogicalTypeKinds.Boolean, StringComparison.Ordinal)
                && lt.ValueLabels is not null)
            {
                foreach (var key in lt.ValueLabels.Keys)
                {
                    if (key is not ("true" or "false"))
                    {
                        issues.Add(new LintIssue(
                            LintSeverity.Error,
                            "LINT-010",
                            $"Boolean 語彙 '{term.Id}' の valueLabels キー '{key}' は \"true\"/\"false\" のみ許可されます。",
                            term.Id));
                    }
                }
            }

            if (term.DeprecatedLabels is not null)
            {
                foreach (var dep in term.DeprecatedLabels)
                {
                    if (!string.IsNullOrEmpty(dep))
                    {
                        deprecatedList.Add((term.Id, dep));
                    }
                }
            }
        }

        // 3) LINT-011 deprecatedLabels check
        if (deprecatedList.Count > 0)
        {
            var corpusParts = new List<string>();
            foreach (var r in document.Rationales ?? [])
            {
                corpusParts.Add($"{r.Title} {r.Description}");
            }

            foreach (var ac in document.AchievementCriteria ?? [])
            {
                corpusParts.Add($"{ac.Title} {ac.Description}");
            }

            foreach (var j in document.Journeys ?? [])
            {
                corpusParts.Add($"{j.Title} {j.Description}");
            }

            foreach (var g in document.Glossary ?? [])
            {
                corpusParts.Add($"{g.DisplayName} {string.Join(' ', g.Aliases ?? [])}");
            }

            var textCorpus = string.Join('\n', corpusParts);
            foreach (var (termId, label) in deprecatedList)
            {
                if (textCorpus.Contains(label, StringComparison.Ordinal))
                {
                    issues.Add(new LintIssue(
                        LintSeverity.Error,
                        "LINT-011",
                        $"非推奨表記 '{label}' ({termId}) がドキュメント本文または語彙に含まれています。",
                        termId));
                }
            }
        }

        // 4) Requirements LINT-004 check
        var requirements = document.Requirements ?? [];
        var reqMap = new Dictionary<string, CanonicalRequirementNode>(StringComparer.Ordinal);
        foreach (var r in requirements)
        {
            if (!string.IsNullOrWhiteSpace(r.Id))
            {
                reqMap.TryAdd(r.Id, r);
            }
        }

        foreach (var r in requirements)
        {
            if (string.Equals(r.NodeKind, ReqPipelineNodeKinds.Composite, StringComparison.Ordinal))
            {
                var hasChild = (r.ChildIds is { Count: > 0 })
                    || requirements.Any(c => string.Equals(c.ParentId, r.Id, StringComparison.Ordinal));
                if (!hasChild)
                {
                    issues.Add(new LintIssue(
                        LintSeverity.Error,
                        "LINT-004",
                        $"Composite requirement '{r.Id}' に子要求が1件もありません（AC止めでは requirements: [] にしてください）。",
                        r.Id));
                }
            }
        }

        // 5) Journeys & initialStates integrity (JRN-STATE)
        var journeyIds = new HashSet<string>(StringComparer.Ordinal);
        var usedTermsInJourneys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var journey in document.Journeys ?? [])
        {
            if (!string.IsNullOrWhiteSpace(journey.Id))
            {
                journeyIds.Add(journey.Id);
            }

            if (journey.InitialStates is null)
            {
                continue;
            }

            foreach (var (termId, val) in journey.InitialStates)
            {
                if (!termById.TryGetValue(termId, out var term))
                {
                    issues.Add(new LintIssue(
                        LintSeverity.Error,
                        "JRN-STATE",
                        $"Journey '{journey.Id}' の initialStates が未定義の語彙 '{termId}' を参照しています。",
                        journey.Id));
                    continue;
                }

                usedTermsInJourneys.Add(termId);

                var lt = term.LogicalType;
                if (lt is not null && string.Equals(lt.Kind, ReqPipelineLogicalTypeKinds.Enum, StringComparison.Ordinal))
                {
                    var allowed = lt.AllowedValues ?? [];
                    if (!allowed.Contains(val, StringComparer.Ordinal))
                    {
                        issues.Add(new LintIssue(
                            LintSeverity.Error,
                            "JRN-STATE",
                            $"Journey '{journey.Id}' の '{termId}' 初期値 '{val}' が allowedValues [{string.Join(", ", allowed)}] に存在しません。",
                            journey.Id));
                    }
                }
                else if (lt is not null && string.Equals(lt.Kind, ReqPipelineLogicalTypeKinds.Boolean, StringComparison.Ordinal))
                {
                    if (val is not ("true" or "false"))
                    {
                        issues.Add(new LintIssue(
                            LintSeverity.Error,
                            "JRN-STATE",
                            $"Journey '{journey.Id}' の Boolean 語彙 '{termId}' 初期値 '{val}' は \"true\" または \"false\" である必要があります。",
                            journey.Id));
                    }
                }
            }
        }

        // 6) AchievementCriteria checks (AC-ERR-001..004, AC-WARN-001..002)
        var ratIds = new HashSet<string>(
            (document.Rationales ?? []).Where(r => !string.IsNullOrWhiteSpace(r.Id)).Select(r => r.Id),
            StringComparer.Ordinal);
        var seenAcIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var ac in document.AchievementCriteria ?? [])
        {
            if (string.IsNullOrWhiteSpace(ac.Id) || !seenAcIds.Add(ac.Id))
            {
                issues.Add(new LintIssue(
                    LintSeverity.Error,
                    "AC-ERR-004",
                    $"AC id '{ac.Id}' が空または重複しています。",
                    ac.Id));
            }

            if (string.IsNullOrWhiteSpace(ac.Title))
            {
                issues.Add(new LintIssue(
                    LintSeverity.Error,
                    "AC-ERR-004",
                    $"AC '{ac.Id}' の title が空です。",
                    ac.Id));
            }

            if (string.IsNullOrWhiteSpace(ac.RationaleId) || !ratIds.Contains(ac.RationaleId))
            {
                issues.Add(new LintIssue(
                    LintSeverity.Error,
                    "AC-ERR-001",
                    $"AC '{ac.Id}' の rationaleId '{ac.RationaleId}' が rationales に存在しません。",
                    ac.Id));
            }

            var compIds = ac.LinkedCompositeIds ?? [];
            if (compIds.Count == 0)
            {
                issues.Add(new LintIssue(
                    LintSeverity.Warning,
                    "AC-WARN-001",
                    $"Unrealized AC: '{ac.Id}' has no linked Composite Requirement（ReqPipeline側で仕様化待ちToDo）。",
                    ac.Id));
            }
            else
            {
                foreach (var cid in compIds)
                {
                    if (!reqMap.TryGetValue(cid, out var req)
                        || !string.Equals(req.NodeKind, ReqPipelineNodeKinds.Composite, StringComparison.Ordinal))
                    {
                        issues.Add(new LintIssue(
                            LintSeverity.Error,
                            "AC-ERR-002",
                            $"AC '{ac.Id}' の linkedCompositeIds '{cid}' が有効な CompositeReq を指していません。",
                            ac.Id));
                    }
                }
            }

            var jIds = ac.LinkedJourneyIds ?? [];
            foreach (var jid in jIds)
            {
                if (!journeyIds.Contains(jid))
                {
                    issues.Add(new LintIssue(
                        LintSeverity.Error,
                        "AC-ERR-003",
                        $"AC '{ac.Id}' の linkedJourneyIds '{jid}' が journeys に存在しません。",
                        ac.Id));
                }
            }

            if (jIds.Count == 0 && string.IsNullOrWhiteSpace(ac.ManualVerificationNote))
            {
                issues.Add(new LintIssue(
                    LintSeverity.Warning,
                    "AC-WARN-002",
                    $"AC '{ac.Id}' に linkedJourneyIds も manualVerificationNote もありません。",
                    ac.Id));
            }
        }

        // 7) LINT-013 unused glossary warning (when requirements is empty)
        if (requirements.Count == 0)
        {
            foreach (var term in document.Glossary ?? [])
            {
                if (!string.IsNullOrWhiteSpace(term.Id) && !usedTermsInJourneys.Contains(term.Id))
                {
                    issues.Add(new LintIssue(
                        LintSeverity.Warning,
                        "LINT-013",
                        $"仕様化待ち語彙: '{term.Id}' ({term.CanonicalName})",
                        term.Id));
                }
            }
        }

        return new PreflightValidationResult(issues);
    }
}
