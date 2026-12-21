using System.Text.Json.Serialization;
using Trilogus.Core.Bridge;

namespace Trilogus.Core.Linting;

[JsonConverter(typeof(JsonStringEnumConverter<LintSeverity>))]
public enum LintSeverity
{
    Error,
    Warning,
    Info
}

public sealed record LintIssue(
    LintSeverity Severity,
    string Code,
    string Message,
    string? TargetId = null);

public sealed class PreflightValidationResult
{
    public IReadOnlyList<LintIssue> Issues { get; }

    public IReadOnlyList<LintIssue> Errors { get; }
    public IReadOnlyList<LintIssue> Warnings { get; }
    public IReadOnlyList<LintIssue> Infos { get; }
    public bool IsValid => Errors.Count == 0;

    public PreflightValidationResult(IReadOnlyList<LintIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        Issues = issues;
        Errors = issues.Where(i => i.Severity == LintSeverity.Error).ToList();
        Warnings = issues.Where(i => i.Severity == LintSeverity.Warning).ToList();
        Infos = issues.Where(i => i.Severity == LintSeverity.Info).ToList();
    }
}

public sealed record FsmInitialStateSummary(
    string TermId,
    string CanonicalName,
    string InitialState,
    IReadOnlyList<string> OtherStates);

public sealed record GlossaryStats(
    int Total,
    int Events,
    int LifecycleStates,
    int StateVariables);

public sealed class BridgeQualityGateResult
{
    public IReadOnlyList<LintIssue> Issues { get; }
    public IReadOnlyList<LintIssue> Warnings { get; }
    public IReadOnlyList<LintIssue> Infos { get; }
    public IReadOnlyList<FsmInitialStateSummary> FsmInitialStates { get; }
    public GlossaryStats GlossaryStats { get; }
    public IReadOnlyList<LateralImpactLink> LateralImpacts { get; }

    public BridgeQualityGateResult(
        IReadOnlyList<LintIssue> issues,
        IReadOnlyList<FsmInitialStateSummary> fsmInitialStates,
        GlossaryStats glossaryStats,
        IReadOnlyList<LateralImpactLink> lateralImpacts)
    {
        Issues = issues;
        Warnings = issues.Where(i => i.Severity == LintSeverity.Warning).ToList();
        Infos = issues.Where(i => i.Severity == LintSeverity.Info).ToList();
        FsmInitialStates = fsmInitialStates;
        GlossaryStats = glossaryStats;
        LateralImpacts = lateralImpacts;
    }
}
