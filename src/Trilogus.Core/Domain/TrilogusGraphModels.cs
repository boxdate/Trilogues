using System.Text.Json.Serialization;

namespace Trilogus.Core.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<TrilogusNodeKind>))]
public enum TrilogusNodeKind
{
    [JsonStringEnumMemberName("wish")]
    Wish,

    [JsonStringEnumMemberName("journey_step")]
    JourneyStep,

    [JsonStringEnumMemberName("user_story")]
    UserStory,

    [JsonStringEnumMemberName("achievement_criterion")]
    AchievementCriterion,

    [JsonStringEnumMemberName("test_viewpoint")]
    TestViewpoint,

    [JsonStringEnumMemberName("test_spec")]
    TestSpec
}

[JsonConverter(typeof(JsonStringEnumConverter<TrilogusNodeStatus>))]
public enum TrilogusNodeStatus
{
    [JsonStringEnumMemberName("proposed")]
    Proposed,

    [JsonStringEnumMemberName("accepted")]
    Accepted
}

[JsonConverter(typeof(JsonStringEnumConverter<TrilogusLaneGroup>))]
public enum TrilogusLaneGroup
{
    [JsonStringEnumMemberName("core")]
    Core,

    [JsonStringEnumMemberName("evidence")]
    Evidence
}

[JsonConverter(typeof(JsonStringEnumConverter<TrilogusRelation>))]
public enum TrilogusRelation
{
    [JsonStringEnumMemberName("motivates")]
    Motivates,

    [JsonStringEnumMemberName("next_step")]
    NextStep,

    [JsonStringEnumMemberName("focuses_on")]
    FocusesOn,

    [JsonStringEnumMemberName("derives_ac")]
    DerivesAc,

    [JsonStringEnumMemberName("verifies")]
    Verifies,

    [JsonStringEnumMemberName("refines_test")]
    RefinesTest
}

public static class TrilogusRelations
{
    public const string Motivates = "motivates";
    public const string NextStep = "next_step";
    public const string FocusesOn = "focuses_on";
    public const string DerivesAc = "derives_ac";
    public const string Verifies = "verifies";
    public const string RefinesTest = "refines_test";
}

public sealed class BddSpec
{
    public string Given { get; set; } = string.Empty;
    public string When { get; set; } = string.Empty;
    public string Then { get; set; } = string.Empty;
}

public sealed class TrilogusNode
{
    public string Id { get; set; } = string.Empty;
    public TrilogusNodeKind Kind { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? Stakeholder { get; set; }
    public TrilogusNodeStatus Status { get; set; } = TrilogusNodeStatus.Proposed;
    public List<string>? ViewpointTags { get; set; }
    public BddSpec? Bdd { get; set; }
}

public sealed class TrilogusEdge
{
    public string Id { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public string Relation { get; set; } = string.Empty;
    public TrilogusNodeStatus Status { get; set; } = TrilogusNodeStatus.Proposed;
}

public sealed class TrilogusDocumentMeta
{
    public string DocumentId { get; set; } = "DOC-TRILOGUS-001";
    public string DocumentVersion { get; set; } = "0.1.0";
    public string SchemaVersion { get; set; } = "2.2";
    public string Title { get; set; } = "Trilogus Project";
}

public static class TrilogusChatSenders
{
    public const string Po = "po";
    public const string Ai = "ai";
    public const string System = "system";
    public const string TopicBreak = "topic_break";
}

public sealed class TrilogusChatMessage
{
    public string Sender { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
}

public sealed class TrilogusWorkspaceDocument
{
    public TrilogusDocumentMeta DocMeta { get; set; } = new();
    public List<string> RagSnippets { get; set; } = [];
    public List<TrilogusChatMessage> Messages { get; set; } = [];
    public List<TrilogusNode> Nodes { get; set; } = [];
    public List<TrilogusEdge> Edges { get; set; } = [];
}

public sealed class TrilogusPatchPayload
{
    public string? Role { get; set; }
    public string? Message { get; set; }
    public List<TrilogusPatchNode>? AddNodes { get; set; }
    public List<TrilogusPatchEdge>? AddEdges { get; set; }
}

public sealed class TrilogusPatchNode
{
    public string? TempId { get; set; }
    public string? Id { get; set; }
    public string? Kind { get; set; }
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? Stakeholder { get; set; }
    public List<string>? ViewpointTags { get; set; }
    public BddSpec? Bdd { get; set; }
}

public sealed class TrilogusPatchEdge
{
    public string? Source { get; set; }
    public string? Target { get; set; }
    public string? Relation { get; set; }
}
