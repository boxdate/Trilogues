namespace Trilogus.Web.Services;

public sealed class SwitchableLlmClient : ILlmClient
{
    private readonly LlmConnectionSettings _settings;
    private readonly MockLlmClient _mockClient;
    private readonly OllamaChatClient _ollamaClient;

    public SwitchableLlmClient(
        LlmConnectionSettings settings,
        MockLlmClient mockClient,
        OllamaChatClient ollamaClient)
    {
        _settings = settings;
        _mockClient = mockClient;
        _ollamaClient = ollamaClient;
    }

    public string ModeName => _settings.UseMock ? _mockClient.ModeName : _ollamaClient.ModeName;

    public Task<LlmChatResponse> SendChatAsync(
        LlmChatRequest request,
        CancellationToken cancellationToken = default)
    {
        return _settings.UseMock
            ? _mockClient.SendChatAsync(request, cancellationToken)
            : _ollamaClient.SendChatAsync(request, cancellationToken);
    }
}
