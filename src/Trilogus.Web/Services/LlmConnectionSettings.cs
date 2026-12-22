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
    public const int DefaultNumCtx = 16384;
    public const int MinNumCtx = 2048;
    public const int MaxNumCtx = 131072;

    public bool UseMock { get; set; } = true;
    public string EndpointUrl { get; set; } = DefaultEndpointUrl;
    public string ModelName { get; set; } = DefaultModelName;
    public bool NoThink { get; set; } = true;
    public int NumCtx { get; set; } = DefaultNumCtx;

    public void Normalize()
    {
        EndpointUrl = string.IsNullOrWhiteSpace(EndpointUrl)
            ? DefaultEndpointUrl
            : EndpointUrl.Trim();
        ModelName = string.IsNullOrWhiteSpace(ModelName)
            ? DefaultModelName
            : ModelName.Trim();
        NumCtx = NumCtx <= 0
            ? DefaultNumCtx
            : Math.Clamp(NumCtx, MinNumCtx, MaxNumCtx);
    }

    public LlmConnectionSettings Clone() => new()
    {
        UseMock = UseMock,
        EndpointUrl = EndpointUrl,
        ModelName = ModelName,
        NoThink = NoThink,
        NumCtx = NumCtx
    };

    public void CopyFrom(LlmConnectionSettings source)
    {
        ArgumentNullException.ThrowIfNull(source);
        UseMock = source.UseMock;
        EndpointUrl = source.EndpointUrl;
        ModelName = source.ModelName;
        NoThink = source.NoThink;
        NumCtx = source.NumCtx;
        Normalize();
    }
}

public sealed record OllamaConnectionCheckResult(
    bool IsConnected,
    bool ModelFound,
    IReadOnlyList<string> AvailableModels,
    bool IsCorsOrConnectionError,
    string Message);
