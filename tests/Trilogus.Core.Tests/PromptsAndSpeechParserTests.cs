using Trilogus.Core.Domain;
using Trilogus.Core.Presets;
using Trilogus.Core.Prompts;

namespace Trilogus.Core.Tests;

public sealed class PromptsAndSpeechParserTests
{
    [Fact]
    public void ForumPromptBuilder_BuildsAllFiveModes_TruncatesToRecentSixTurns_AndInjectsHints()
    {
        var preset = BuiltInPresets.CreateGarbagePreset();
        var ws = preset.Workspace;

        // Add proposed node (must NOT appear in ACCEPTED ONLY summary)
        ws.Nodes.Add(new TrilogusNode
        {
            Id = "T-AC-99",
            Kind = TrilogusNodeKind.AchievementCriterion,
            Title = "未承認ノード",
            Status = TrilogusNodeStatus.Proposed
        });

        // Add 10 turns (system messages excluded, only last 6 po/ai turns kept)
        ws.Messages.Clear();
        for (var i = 1; i <= 8; i++)
        {
            ws.Messages.Add(new TrilogusChatMessage { Sender = i % 2 == 1 ? "po" : "ai", Text = $"Turn-{i}" });
        }

        ws.Messages.Add(new TrilogusChatMessage { Sender = "system", Text = "SystemNoteIgnored" });

        var bothPrompt = ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Both, ws);
        Assert.StartsWith("[両方]", bothPrompt);
        Assert.Contains("City_ops.md", bothPrompt);
        Assert.Contains("RAT-001 [wish]", bothPrompt);
        Assert.DoesNotContain("T-AC-99", bothPrompt);
        Assert.DoesNotContain("Turn-1", bothPrompt);
        Assert.DoesNotContain("Turn-2", bothPrompt);
        Assert.Contains("Turn-3", bothPrompt);
        Assert.Contains("Turn-8", bothPrompt);
        Assert.DoesNotContain("SystemNoteIgnored", bothPrompt);

        Assert.StartsWith("[キケロ]", ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Cicero, ws));
        Assert.StartsWith("[カトー]", ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Cato, ws));

        var jsonPrompt = ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Json, ws);
        Assert.StartsWith("[JSON]", jsonPrompt);
        Assert.Contains("[INSTRUCTION]", jsonPrompt);
        Assert.Contains("system_requirement は出力禁止", jsonPrompt);

        var baseDoc = BuiltInPresets.CreateSampleBaseReqPipelineDocument();
        var glossaryPrompt = ForumPromptBuilder.BuildGlossaryPrompt(ws, baseDoc);
        Assert.StartsWith("[GLOSSARY]", glossaryPrompt);
        Assert.Contains("TERM-LC-001 [LifecycleState] CollectionDisplayState", glossaryPrompt);
        Assert.Contains("[TRIGGER_HINTS_FROM_TS_WHEN (EXTRACT AS conceptType: Event)]", glossaryPrompt);
        Assert.Contains("TS-001 When: 前日20時にアプリを開く", glossaryPrompt);
        Assert.Contains("現在 AC は 2 件あります", glossaryPrompt);
    }

    [Fact]
    public void ForumSpeechParser_SplitsStandardAndFallbackMarkers_AndDetectsSpeakers()
    {
        var standard = """
            【キケロ (Dev)】
            体験の流れを整えました。

            【カトー (QA)】
            境界値と例外を逃しません。

            【議長（PO）へ】
            この基準で合意できますか？
            """;

        var parsed = ForumSpeechParser.Parse(standard);
        Assert.True(parsed.IsStructured);
        Assert.Equal(ForumSpeakerSummary.Both, parsed.SpeakerSummary);
        Assert.Equal(3, parsed.Blocks.Count);
        Assert.Equal(ForumSpeakerKind.Cicero, parsed.Blocks[0].Speaker);
        Assert.Equal("体験の流れを整えました。", parsed.Blocks[0].Body);
        Assert.Equal(ForumSpeakerKind.Cato, parsed.Blocks[1].Speaker);
        Assert.Equal(ForumSpeakerKind.PoAsk, parsed.Blocks[2].Speaker);

        // Fallback markers: 【Dev】, 【QA】, 【Cicero】, 【Cato】, 【POへ】, 【議長へ】
        var fallbackCicero = ForumSpeechParser.Parse("【Cicero】整理案です。\n【POへ】どうでしょう？");
        Assert.True(fallbackCicero.IsStructured);
        Assert.Equal(ForumSpeakerSummary.CiceroOnly, fallbackCicero.SpeakerSummary);
        Assert.Equal(2, fallbackCicero.Blocks.Count);

        var fallbackCato = ForumSpeechParser.Parse("【QA】境界値チェックです。\n【議長へ】確認してください。");
        Assert.True(fallbackCato.IsStructured);
        Assert.Equal(ForumSpeakerSummary.CatoOnly, fallbackCato.SpeakerSummary);
        Assert.Equal(ForumSpeakerKind.Cato, fallbackCato.Blocks[0].Speaker);
        Assert.Equal(ForumSpeakerKind.PoAsk, fallbackCato.Blocks[1].Speaker);

        var devFallback = ForumSpeechParser.Parse("【Dev】Dev発言\n【Cato】Cato発言");
        Assert.Equal(ForumSpeakerSummary.Both, devFallback.SpeakerSummary);
        Assert.Equal(ForumSpeakerKind.Cicero, devFallback.Blocks[0].Speaker);
        Assert.Equal(ForumSpeakerKind.Cato, devFallback.Blocks[1].Speaker);

        // Unstructured plain text
        var plain = ForumSpeechParser.Parse("通常のテキスト応答です。");
        Assert.False(plain.IsStructured);
        Assert.Single(plain.Blocks);
        Assert.Equal(ForumSpeakerKind.Unknown, plain.Blocks[0].Speaker);
    }

    [Fact]
    public void ForumPromptBuilder_MaxRecentTurnsZero_OmitsAllDialogueHistory()
    {
        var ws = BuiltInPresets.CreateGarbagePreset().Workspace;
        Assert.NotEmpty(ws.Messages);

        var prompt = ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Both, ws, maxRecentTurns: 0);

        Assert.Contains("[RECENT_CHAT]\n(なし)", prompt);
        Assert.DoesNotContain("ゴミ捨ての度に調べる必要がない状態にしたいんだよね", prompt);
        Assert.DoesNotContain("前夜20時までに翌日のゴミ種類が分かる体験", prompt);
    }
}
