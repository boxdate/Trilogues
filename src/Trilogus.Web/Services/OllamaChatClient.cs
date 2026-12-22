using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Trilogus.Web.Services;

public sealed class OllamaChatClient : ILlmClient, IDisposable
{
    private static readonly JsonSerializerOptions ApiJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly TimeSpan ConnectionCheckTimeout = TimeSpan.FromSeconds(10);

    private readonly LlmConnectionSettings _settings;
    private readonly HttpClient _httpClient;

    public OllamaChatClient(LlmConnectionSettings settings)
    {
        _settings = settings;
        // Dedicated HttpClient with infinite timeout so cold-starting local Ollama models
        // never hit the default 100s HttpClient timeout; cancellation is managed via CancellationToken.
        _httpClient = new HttpClient
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
    }

    public string ModeName => "Ollama";

    public async Task<OllamaConnectionCheckResult> CheckConnectionAsync(
        string endpointUrl,
        string modelName,
        CancellationToken ct = default)
    {
        var normalizedUrl = NormalizeBaseUrl(endpointUrl);
        var trimmedModel = string.IsNullOrWhiteSpace(modelName)
            ? LlmConnectionSettings.DefaultModelName
            : modelName.Trim();

        if (!Uri.TryCreate(normalizedUrl, UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            return new OllamaConnectionCheckResult(
                IsConnected: false,
                ModelFound: false,
                AvailableModels: [],
                IsCorsOrConnectionError: true,
                Message: $"Endpoint URL が不正です: {endpointUrl}");
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(ConnectionCheckTimeout);

        try
        {
            using var response = await _httpClient.GetAsync($"{normalizedUrl}/api/tags", timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return new OllamaConnectionCheckResult(
                    IsConnected: false,
                    ModelFound: false,
                    AvailableModels: [],
                    IsCorsOrConnectionError: false,
                    Message: $"Ollama API エラー: HTTP {(int)response.StatusCode}");
            }

            var body = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            var parsed = JsonSerializer.Deserialize<OllamaTagsResponse>(body, ApiJsonOptions);
            var models = (parsed?.Models ?? [])
                .Select(m => m.Name?.Trim())
                .Where(n => !string.IsNullOrEmpty(n))
                .Cast<string>()
                .ToList();

            var found = models.Any(m =>
                string.Equals(m, trimmedModel, StringComparison.Ordinal)
                || m.StartsWith(trimmedModel + ":", StringComparison.Ordinal));

            var message = found
                ? $"接続成功: モデル {trimmedModel} を検出しました。"
                : $"接続成功（モデル '{trimmedModel}' 未検出 / 利用可能: {(models.Count > 0 ? string.Join(", ", models) : "なし")}）";

            return new OllamaConnectionCheckResult(
                IsConnected: true,
                ModelFound: found,
                AvailableModels: models,
                IsCorsOrConnectionError: false,
                Message: message);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new OllamaConnectionCheckResult(
                IsConnected: false,
                ModelFound: false,
                AvailableModels: [],
                IsCorsOrConnectionError: true,
                Message: "Ollama への接続がタイムアウトしました。");
        }
        catch (HttpRequestException ex)
        {
            return new OllamaConnectionCheckResult(
                IsConnected: false,
                ModelFound: false,
                AvailableModels: [],
                IsCorsOrConnectionError: true,
                Message: $"Ollama 接続エラー: {ex.Message}");
        }
        catch (JsonException ex)
        {
            return new OllamaConnectionCheckResult(
                IsConnected: false,
                ModelFound: false,
                AvailableModels: [],
                IsCorsOrConnectionError: false,
                Message: $"Ollama 応答の解析に失敗しました: {ex.Message}");
        }
    }

    public async Task<LlmChatResponse> SendChatAsync(
        LlmChatRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var normalizedUrl = NormalizeBaseUrl(_settings.EndpointUrl);
        var model = string.IsNullOrWhiteSpace(_settings.ModelName)
            ? LlmConnectionSettings.DefaultModelName
            : _settings.ModelName.Trim();

        var messages = new List<OllamaChatApiMessage>(2);
        if (!string.IsNullOrWhiteSpace(request.SystemPrompt))
        {
            messages.Add(new OllamaChatApiMessage
            {
                Role = "system",
                Content = request.SystemPrompt
            });
        }

        messages.Add(new OllamaChatApiMessage
        {
            Role = "user",
            Content = request.Prompt
        });

        var apiRequest = new OllamaChatApiRequest
        {
            Model = model,
            Stream = false,
            Think = !_settings.NoThink,
            Format = request.ExpectJson ? "json" : null,
            Options = new OllamaChatOptions
            {
                NumCtx = _settings.NumCtx,
                NumPredict = request.ExpectJson ? 4096 : null
            },
            Messages = messages
        };

        var jsonPayload = JsonSerializer.Serialize(apiRequest, ApiJsonOptions);
        using var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

        var sw = Stopwatch.StartNew();
        using var response = await _httpClient.PostAsync($"{normalizedUrl}/api/chat", content, cancellationToken);
        var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
        sw.Stop();

        if (!response.IsSuccessStatusCode)
        {
            var detail = TryExtractErrorDetail(responseText);
            var message = string.IsNullOrWhiteSpace(detail)
                ? $"Ollama HTTP {(int)response.StatusCode}"
                : $"Ollama HTTP {(int)response.StatusCode}: {detail}";
            throw new HttpRequestException(message, inner: null, statusCode: response.StatusCode);
        }

        var parsed = JsonSerializer.Deserialize<OllamaChatApiResponse>(responseText, ApiJsonOptions);
        if (request.ExpectJson && string.Equals(parsed?.DoneReason, "length", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("出力がトークン上限（num_predict）に達して JSON が途中で切れました。対象を絞って再度マップ抽出を実行してください。");
        }

        var replyContent = parsed?.Message?.Content;
        if (string.IsNullOrWhiteSpace(replyContent))
        {
            throw new InvalidOperationException("Ollama から空の応答が返されました。");
        }

        return new LlmChatResponse(
            Content: replyContent,
            Model: parsed?.Model ?? model,
            Elapsed: sw.Elapsed,
            PromptTokens: parsed?.PromptEvalCount,
            OutputTokens: parsed?.EvalCount,
            DoneReason: parsed?.DoneReason);
    }

    public void Dispose()
    {
        _httpClient.Dispose();
    }

    private static string NormalizeBaseUrl(string? url)
    {
        var trimmed = string.IsNullOrWhiteSpace(url)
            ? LlmConnectionSettings.DefaultEndpointUrl
            : url.Trim();
        return trimmed.TrimEnd('/');
    }

    private static string? TryExtractErrorDetail(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var errProp) && errProp.ValueKind == JsonValueKind.String)
            {
                return errProp.GetString();
            }
        }
        catch (JsonException)
        {
            // Ignore non-JSON error body.
        }

        return body.Length > 160 ? body[..160] : body;
    }

    private sealed class OllamaTagsResponse
    {
        public List<OllamaTagModel>? Models { get; set; }
    }

    private sealed class OllamaTagModel
    {
        public string? Name { get; set; }
    }

    private sealed class OllamaChatApiRequest
    {
        public string Model { get; set; } = string.Empty;
        public bool Stream { get; set; }
        public bool Think { get; set; }
        public string? Format { get; set; }
        public OllamaChatOptions? Options { get; set; }
        public List<OllamaChatApiMessage> Messages { get; set; } = [];
    }

    private sealed class OllamaChatOptions
    {
        [JsonPropertyName("num_ctx")]
        public int NumCtx { get; set; }

        [JsonPropertyName("num_predict")]
        public int? NumPredict { get; set; }
    }

    private sealed class OllamaChatApiMessage
    {
        public string Role { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
    }

    private sealed class OllamaChatApiResponse
    {
        public string? Model { get; set; }
        public OllamaChatApiMessage? Message { get; set; }

        [JsonPropertyName("done_reason")]
        public string? DoneReason { get; set; }

        [JsonPropertyName("prompt_eval_count")]
        public int? PromptEvalCount { get; set; }

        [JsonPropertyName("eval_count")]
        public int? EvalCount { get; set; }
    }
}
