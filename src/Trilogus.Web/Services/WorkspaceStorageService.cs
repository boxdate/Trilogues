using System.Text.Json;
using Microsoft.JSInterop;
using Trilogus.Core.Bridge;
using Trilogus.Core.Domain;
using Trilogus.Core.Presets;
using Trilogus.Core.Prompts;

namespace Trilogus.Web.Services;

public sealed class PersistedWorkspaceEnvelope
{
    public string PresetKey { get; set; } = BuiltInPresets.KeyGarbage;
    public TrilogusWorkspaceDocument Workspace { get; set; } = new();
    public LlmConnectionSettings? LlmSettings { get; set; }
    public string? GlossaryDraftJson { get; set; }
    public DiscussionPhase CurrentPhase { get; set; } = DiscussionPhase.Story;
}

public sealed class WorkspaceStorageService
{
    public const string StorageKey = "trilogus.web.workspace.v1";

    private readonly IJSRuntime _jsRuntime;

    public WorkspaceStorageService(IJSRuntime jsRuntime)
    {
        _jsRuntime = jsRuntime;
    }

    public async Task<PersistedWorkspaceEnvelope> LoadOrDefaultAsync()
    {
        try
        {
            var raw = await _jsRuntime.InvokeAsync<string?>("trilogusInterop.loadStorage", StorageKey);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                var envelope = JsonSerializer.Deserialize<PersistedWorkspaceEnvelope>(raw, ReqPipelineJsonOptions.Default);
                if (envelope?.Workspace is not null && envelope.Workspace.DocMeta is not null)
                {
                    envelope.Workspace.RagSnippets ??= [];
                    envelope.Workspace.Messages ??= [];
                    envelope.Workspace.Nodes ??= [];
                    envelope.Workspace.Edges ??= [];
                    if (string.IsNullOrWhiteSpace(envelope.PresetKey))
                    {
                        envelope.PresetKey = BuiltInPresets.KeyGarbage;
                    }

                    envelope.LlmSettings ??= new LlmConnectionSettings();
                    envelope.LlmSettings.Normalize();

                    if (envelope.GlossaryDraftJson is null)
                    {
                        var fallbackPreset = TryGetPreset(envelope.PresetKey);
                        envelope.GlossaryDraftJson = SerializeGlossaryDraft(fallbackPreset.GlossaryDraft);
                    }

                    return envelope;
                }
            }
        }
        catch (JSException)
        {
            // Fallback to default preset when storage is unavailable.
        }
        catch (JsonException)
        {
            // Fallback to default preset when stored JSON is corrupted.
        }

        var preset = BuiltInPresets.CreateGarbagePreset();
        return new PersistedWorkspaceEnvelope
        {
            PresetKey = preset.Key,
            Workspace = preset.Workspace,
            LlmSettings = new LlmConnectionSettings(),
            GlossaryDraftJson = SerializeGlossaryDraft(preset.GlossaryDraft)
        };
    }

    public async Task SaveAsync(
        string presetKey,
        TrilogusWorkspaceDocument workspace,
        LlmConnectionSettings llmSettings,
        string glossaryDraftJson,
        DiscussionPhase currentPhase = DiscussionPhase.Story)
    {
        try
        {
            var envelope = new PersistedWorkspaceEnvelope
            {
                PresetKey = presetKey,
                Workspace = workspace,
                LlmSettings = llmSettings.Clone(),
                GlossaryDraftJson = glossaryDraftJson,
                CurrentPhase = currentPhase
            };
            var json = JsonSerializer.Serialize(envelope, ReqPipelineJsonOptions.Default);
            await _jsRuntime.InvokeVoidAsync("trilogusInterop.saveStorage", StorageKey, json);
        }
        catch (JSException)
        {
            // Ignore storage quota or private-mode errors gracefully.
        }
    }

    public static string SerializeGlossaryDraft(GlossaryDraftPayload draft)
    {
        return JsonSerializer.Serialize(draft, ReqPipelineJsonOptions.Indented);
    }

    private static TrilogusPreset TryGetPreset(string presetKey)
    {
        try
        {
            return BuiltInPresets.GetByKey(presetKey);
        }
        catch (ArgumentException)
        {
            return BuiltInPresets.CreateGarbagePreset();
        }
    }
}
