namespace Trilogus.Web.Services;

public enum OllamaConnectionStatus
{
    Unknown,
    Connected,
    ModelMissing,
    Error
}

public sealed class LlmConnectionSettings
{
    public const string DefaultEndpointUrl = "http://localhost:11434";
    public const string DefaultModelName = "trilogus";

    public bool UseMock { get; set; } = true;
    public string EndpointUrl { get; set; } = DefaultEndpointUrl;
    public string ModelName { get; set; } = DefaultModelName;
    public bool NoThink { get; set; } = true;

    public void Normalize()
    {
        EndpointUrl = string.IsNullOrWhiteSpace(EndpointUrl)
            ? DefaultEndpointUrl
            : EndpointUrl.Trim();
        ModelName = string.IsNullOrWhiteSpace(ModelName)
            ? DefaultModelName
            : ModelName.Trim();
    }

    public LlmConnectionSettings Clone() => new()
    {
        UseMock = UseMock,
        EndpointUrl = EndpointUrl,
        ModelName = ModelName,
        NoThink = NoThink
    };

    public void CopyFrom(LlmConnectionSettings source)
    {
        ArgumentNullException.ThrowIfNull(source);
        UseMock = source.UseMock;
        EndpointUrl = source.EndpointUrl;
        ModelName = source.ModelName;
        NoThink = source.NoThink;
        Normalize();
    }
}

public sealed record OllamaConnectionCheckResult(
    bool IsConnected,
    bool ModelFound,
    IReadOnlyList<string> AvailableModels,
    bool IsCorsOrConnectionError,
    string Message);
