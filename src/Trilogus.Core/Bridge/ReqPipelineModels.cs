using System.Text.Json;
using System.Text.Json.Serialization;

namespace Trilogus.Core.Bridge;

public static class ReqPipelineConceptTypes
{
    public const string System = "System";
    public const string Actor = "Actor";
    public const string DomainObject = "DomainObject";
    public const string Attribute = "Attribute";
    public const string Event = "Event";
    public const string StateVariable = "StateVariable";
    public const string LifecycleState = "LifecycleState";

    public static IReadOnlySet<string> ValidSet { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        System,
        Actor,
        DomainObject,
        Attribute,
        Event,
        StateVariable,
        LifecycleState
    };

    public static bool IsValid(string? value) =>
        !string.IsNullOrEmpty(value) && ValidSet.Contains(value);
}

public static class ReqPipelineLogicalTypeKinds
{
    public const string None = "None";
    public const string Enum = "Enum";
    public const string Boolean = "Boolean";
    public const string Integer = "Integer";
    public const string Decimal = "Decimal";
    public const string String = "String";
}

public static class ReqPipelineNodeKinds
{
    public const string Composite = "Composite";
    public const string Atomic = "Atomic";
}

public sealed class KnowledgeGraphDocument
{
    public string SchemaVersion { get; set; } = "2.2";
    public string DocumentId { get; set; } = string.Empty;
    public string? DocumentVersion { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Language { get; set; } = "ja";

    public List<RationaleNode> Rationales { get; set; } = [];
    public List<ApprovedGlossaryTerm> Glossary { get; set; } = [];
    public List<BehaviorDefinition> BehaviorCatalog { get; set; } = [];
    public List<CanonicalRequirementNode> Requirements { get; set; } = [];
    public List<FreeTextEscapeRecord> EscapeRecords { get; set; } = [];
    public List<UserJourney> Journeys { get; set; } = [];
    public List<AchievementCriterion> AchievementCriteria { get; set; } = [];

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class RationaleNode
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? Stakeholder { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class ApprovedGlossaryTerm
{
    public string Id { get; set; } = string.Empty;
    public string CanonicalName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string ConceptType { get; set; } = string.Empty;
    public string? Description { get; set; }
    public List<string> Aliases { get; set; } = [];
    public List<string>? DeprecatedLabels { get; set; }
    public GlossaryLogicalType LogicalType { get; set; } = new();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class GlossaryLogicalType
{
    public string Kind { get; set; } = ReqPipelineLogicalTypeKinds.None;
    public List<string> AllowedValues { get; set; } = [];
    public Dictionary<string, string>? ValueLabels { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class BehaviorDefinition
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class CanonicalRequirementNode
{
    public string Id { get; set; } = string.Empty;
    public string NodeKind { get; set; } = string.Empty;
    public string? ParentId { get; set; }
    public string? EarsPattern { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public List<string>? ChildIds { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class FreeTextEscapeRecord
{
    public string Id { get; set; } = string.Empty;
    public string? Text { get; set; }
    public string? Reason { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class UserJourney
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public Dictionary<string, string> InitialStates { get; set; } = new(StringComparer.Ordinal);
    public List<JourneyStep> Steps { get; set; } = [];

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class JourneyStep
{
    public int StepNumber { get; set; }
    public string? EventId { get; set; }
    public string? RequirementId { get; set; }
    public string? Note { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class AchievementCriterion
{
    public string Id { get; set; } = string.Empty;
    public string RationaleId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<string> LinkedCompositeIds { get; set; } = [];
    public List<string> LinkedJourneyIds { get; set; } = [];
    public List<string> ViewpointTags { get; set; } = [];
    public string? ManualVerificationNote { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class GlossaryDraftPayload
{
    public List<ApprovedGlossaryTerm> NewGlossaryTerms { get; set; } = [];
    public Dictionary<string, Dictionary<string, string>> JourneyInitialStates { get; set; } = new(StringComparer.Ordinal);

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}
