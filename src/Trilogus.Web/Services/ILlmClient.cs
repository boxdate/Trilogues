using Trilogus.Core.Bridge;
using Trilogus.Core.Domain;
using Trilogus.Core.Prompts;

namespace Trilogus.Web.Services;

public sealed record LlmChatRequest(
    ForumPromptMode Mode,
    string Prompt,
    bool ExpectJson = false,
    TrilogusWorkspaceDocument? WorkspaceContext = null,
    KnowledgeGraphDocument? BaseDocumentContext = null);

public sealed record LlmChatResponse(
    string Content,
    string? Model = null,
    TimeSpan Elapsed = default);

public interface ILlmClient
{
    string ModeName { get; }

    Task<LlmChatResponse> SendChatAsync(
        LlmChatRequest request,
        CancellationToken cancellationToken = default);
}
