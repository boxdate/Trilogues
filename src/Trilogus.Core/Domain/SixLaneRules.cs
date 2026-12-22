namespace Trilogus.Core.Domain;

public sealed record TrilogusLaneMeta(
    TrilogusNodeKind Kind,
    string KindName,
    string Label,
    string SubLabel,
    string Prefix,
    string ColorHex,
    TrilogusLaneGroup Group);

public static class SixLaneRules
{
    public const string ForbiddenSystemRequirementKind = "system_requirement";

    private static readonly HashSet<string> ForbiddenSystemRequirementAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ForbiddenSystemRequirementKind,
        "req",
        "requirement"
    };

    private static readonly Dictionary<string, TrilogusNodeKind> KindAliasMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["rationale"] = TrilogusNodeKind.Wish,
        ["rat"] = TrilogusNodeKind.Wish,
        ["journey"] = TrilogusNodeKind.JourneyStep,
        ["jrn"] = TrilogusNodeKind.JourneyStep,
        ["story"] = TrilogusNodeKind.UserStory,
        ["us"] = TrilogusNodeKind.UserStory,
        ["acceptance_criterion"] = TrilogusNodeKind.AchievementCriterion,
        ["acceptance_criteria"] = TrilogusNodeKind.AchievementCriterion,
        ["achievement_criteria"] = TrilogusNodeKind.AchievementCriterion,
        ["ac"] = TrilogusNodeKind.AchievementCriterion,
        ["viewpoint"] = TrilogusNodeKind.TestViewpoint,
        ["tv"] = TrilogusNodeKind.TestViewpoint,
        ["ts"] = TrilogusNodeKind.TestSpec,
        ["test_specification"] = TrilogusNodeKind.TestSpec
    };

    public static IReadOnlyList<TrilogusLaneMeta> Lanes { get; } =
    [
        new(TrilogusNodeKind.Wish, "wish", "1. Wish", "要望 (RAT)", "RAT", "#38bdf8", TrilogusLaneGroup.Core),
        new(TrilogusNodeKind.JourneyStep, "journey_step", "2. Journey", "体験枠 (JRN)", "JRN", "#818cf8", TrilogusLaneGroup.Core),
        new(TrilogusNodeKind.UserStory, "user_story", "3. User Story", "ストーリー (US)", "US", "#34d399", TrilogusLaneGroup.Core),
        new(TrilogusNodeKind.AchievementCriterion, "achievement_criterion", "4. AC", "達成基準 (AC)", "AC", "#fbbf24", TrilogusLaneGroup.Core),
        new(TrilogusNodeKind.TestViewpoint, "test_viewpoint", "5. Viewpoint", "根拠観点 (TV)", "TV", "#c084fc", TrilogusLaneGroup.Evidence),
        new(TrilogusNodeKind.TestSpec, "test_spec", "6. Test Spec", "根拠BDD (TS)", "TS", "#f472b6", TrilogusLaneGroup.Evidence)
    ];

    private static readonly Dictionary<TrilogusNodeKind, TrilogusLaneMeta> KindToMeta =
        Lanes.ToDictionary(l => l.Kind);

    private static readonly Dictionary<string, TrilogusNodeKind> NameToKind =
        Lanes.ToDictionary(l => l.KindName, l => l.Kind, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<(TrilogusNodeKind Source, TrilogusNodeKind Target), string> AllowedTransitionMap = new()
    {
        [(TrilogusNodeKind.Wish, TrilogusNodeKind.JourneyStep)] = TrilogusRelations.Motivates,
        [(TrilogusNodeKind.JourneyStep, TrilogusNodeKind.JourneyStep)] = TrilogusRelations.NextStep,
        [(TrilogusNodeKind.JourneyStep, TrilogusNodeKind.UserStory)] = TrilogusRelations.FocusesOn,
        [(TrilogusNodeKind.UserStory, TrilogusNodeKind.AchievementCriterion)] = TrilogusRelations.DerivesAc,
        [(TrilogusNodeKind.AchievementCriterion, TrilogusNodeKind.TestViewpoint)] = TrilogusRelations.Verifies,
        [(TrilogusNodeKind.TestViewpoint, TrilogusNodeKind.TestSpec)] = TrilogusRelations.RefinesTest
    };

    public static IReadOnlyDictionary<(TrilogusNodeKind Source, TrilogusNodeKind Target), string> AllowedTransitions =>
        AllowedTransitionMap;

    public static TrilogusLaneMeta GetMeta(TrilogusNodeKind kind) => KindToMeta[kind];

    public static string GetPrefix(TrilogusNodeKind kind) => KindToMeta[kind].Prefix;

    public static string GetKindName(TrilogusNodeKind kind) => KindToMeta[kind].KindName;

    public static bool IsForbiddenSystemRequirementKind(string? kindName)
    {
        return !string.IsNullOrWhiteSpace(kindName)
            && ForbiddenSystemRequirementAliases.Contains(kindName.Trim());
    }

    public static bool TryParseKind(string? kindName, out TrilogusNodeKind kind)
    {
        if (string.IsNullOrWhiteSpace(kindName))
        {
            kind = default;
            return false;
        }

        return NameToKind.TryGetValue(kindName.Trim(), out kind);
    }

    public static bool TryParseKindWithAliases(string? kindName, out TrilogusNodeKind kind)
    {
        if (string.IsNullOrWhiteSpace(kindName))
        {
            kind = default;
            return false;
        }

        var trimmed = kindName.Trim();
        if (IsForbiddenSystemRequirementKind(trimmed))
        {
            kind = default;
            return false;
        }

        return NameToKind.TryGetValue(trimmed, out kind)
            || KindAliasMap.TryGetValue(trimmed, out kind);
    }

    public static bool TryGetAllowedRelation(
        TrilogusNodeKind source,
        TrilogusNodeKind target,
        out string relation)
    {
        return AllowedTransitionMap.TryGetValue((source, target), out relation!);
    }

    public static bool IsAllowedTransition(
        TrilogusNodeKind source,
        TrilogusNodeKind target,
        string? relation)
    {
        return TryGetAllowedRelation(source, target, out var expected)
            && string.Equals(expected, relation, StringComparison.Ordinal);
    }
}
