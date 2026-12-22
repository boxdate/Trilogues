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

    [Fact]
    public void ForumPromptBuilder_BuildSystemPrompt_SeparatesModesWithoutSchemaLeakage()
    {
        var bothSystem = ForumPromptBuilder.BuildSystemPrompt(ForumPromptMode.Both);
        var ciceroSystem = ForumPromptBuilder.BuildSystemPrompt(ForumPromptMode.Cicero);
        var catoSystem = ForumPromptBuilder.BuildSystemPrompt(ForumPromptMode.Cato);

        // Discussion modes share a minimal dialogue system prompt for KV-cache reuse.
        Assert.Equal(bothSystem, ciceroSystem);
        Assert.Equal(bothSystem, catoSystem);
        Assert.Contains("【キケロ (Dev)】", bothSystem);
        Assert.Contains("【カトー (QA)】", bothSystem);
        Assert.Contains("【POへ】", bothSystem);
        Assert.DoesNotContain("newGlossaryTerms", bothSystem);
        Assert.DoesNotContain("journeyInitialStates", bothSystem);
        Assert.DoesNotContain("addNodes", bothSystem);
        Assert.DoesNotContain("addEdges", bothSystem);
        Assert.DoesNotContain("tempId", bothSystem);
        Assert.DoesNotContain("LifecycleState", bothSystem);

        var jsonSystem = ForumPromptBuilder.BuildSystemPrompt(ForumPromptMode.Json);
        Assert.Contains("addNodes", jsonSystem);
        Assert.Contains("tempId", jsonSystem);
        Assert.Contains("system_requirement", jsonSystem);
        Assert.Contains("test_spec", jsonSystem);
        Assert.Contains("bdd", jsonSystem);
        Assert.DoesNotContain("newGlossaryTerms", jsonSystem);

        var glossarySystem = ForumPromptBuilder.BuildSystemPrompt(ForumPromptMode.Glossary);
        Assert.Contains("newGlossaryTerms", glossarySystem);
        Assert.Contains("journeyInitialStates", glossarySystem);
        Assert.Contains("Event", glossarySystem);
        Assert.Contains("LifecycleState", glossarySystem);
        Assert.Contains("StateVariable", glossarySystem);
        Assert.Contains("allowedValues[0]", glossarySystem);
        Assert.Contains("LINT-009", glossarySystem);
        Assert.Contains("LINT-010", glossarySystem);
    }

    [Fact]
    public void ForumPromptBuilder_TopicBreak_ExcludesMessagesBeforeLatestMarker()
    {
        var ws = BuiltInPresets.CreateGarbagePreset().Workspace;
        ws.Messages.Clear();
        ws.Messages.Add(new TrilogusChatMessage { Sender = TrilogusChatSenders.Po, Text = "OldTopic-1" });
        ws.Messages.Add(new TrilogusChatMessage { Sender = TrilogusChatSenders.Ai, Text = "OldTopic-2" });
        ws.Messages.Add(new TrilogusChatMessage { Sender = TrilogusChatSenders.TopicBreak, Text = string.Empty });
        ws.Messages.Add(new TrilogusChatMessage { Sender = TrilogusChatSenders.Po, Text = "MiddleTopic-1" });
        ws.Messages.Add(new TrilogusChatMessage { Sender = TrilogusChatSenders.TopicBreak, Text = string.Empty });
        ws.Messages.Add(new TrilogusChatMessage { Sender = TrilogusChatSenders.Po, Text = "CurrentTopic-PO" });
        ws.Messages.Add(new TrilogusChatMessage { Sender = TrilogusChatSenders.System, Text = "SystemIgnored" });
        ws.Messages.Add(new TrilogusChatMessage { Sender = TrilogusChatSenders.Ai, Text = "CurrentTopic-AI" });

        var prompt = ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Both, ws);

        Assert.DoesNotContain("OldTopic-1", prompt);
        Assert.DoesNotContain("OldTopic-2", prompt);
        Assert.DoesNotContain("MiddleTopic-1", prompt);
        Assert.DoesNotContain("SystemIgnored", prompt);
        Assert.Contains("CurrentTopic-PO", prompt);
        Assert.Contains("CurrentTopic-AI", prompt);
    }

    [Fact]
    public void ForumPromptBuilder_RecentCharBudget_DropsOlderTurnsAndAlwaysKeepsLatestTurn()
    {
        var ws = BuiltInPresets.CreateGarbagePreset().Workspace;
        ws.Messages.Clear();
        ws.Messages.Add(new TrilogusChatMessage { Sender = TrilogusChatSenders.Po, Text = new string('A', 60) });
        ws.Messages.Add(new TrilogusChatMessage { Sender = TrilogusChatSenders.Ai, Text = new string('B', 60) });
        ws.Messages.Add(new TrilogusChatMessage { Sender = TrilogusChatSenders.Po, Text = "LATEST_SHORT" });

        var partialPrompt = ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Both, ws, maxRecentChars: 110);
        Assert.DoesNotContain(new string('A', 60), partialPrompt);
        Assert.Contains(new string('B', 60), partialPrompt);
        Assert.Contains("LATEST_SHORT", partialPrompt);

        // Even when the newest turn alone exceeds maxRecentChars, it must be preserved.
        ws.Messages.Clear();
        ws.Messages.Add(new TrilogusChatMessage { Sender = TrilogusChatSenders.Po, Text = "OLDER_TURN" });
        ws.Messages.Add(new TrilogusChatMessage { Sender = TrilogusChatSenders.Ai, Text = "LATEST_VERY_LONG_" + new string('Z', 120) });

        var tinyBudgetPrompt = ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Both, ws, maxRecentChars: 30);
        Assert.DoesNotContain("OLDER_TURN", tinyBudgetPrompt);
        Assert.Contains("LATEST_VERY_LONG_" + new string('Z', 120), tinyBudgetPrompt);
    }

    [Fact]
    public void ForumPromptBuilder_AdaptiveCompression_AppliesToChatAndJson_ButBypassedForGlossary()
    {
        var ws = new TrilogusWorkspaceDocument();
        for (var i = 1; i <= 16; i++)
        {
            var kind = i <= 4 ? TrilogusNodeKind.JourneyStep
                : i <= 8 ? TrilogusNodeKind.AchievementCriterion
                : TrilogusNodeKind.TestSpec;
            var id = kind switch
            {
                TrilogusNodeKind.JourneyStep => $"JRN-{i:D3}",
                TrilogusNodeKind.AchievementCriterion => $"AC-{i:D3}",
                _ => $"TS-{i:D3}"
            };

            ws.Nodes.Add(new TrilogusNode
            {
                Id = id,
                Kind = kind,
                Title = $"タイトル-{i}",
                Description = $"詳細説明-{i}",
                Status = TrilogusNodeStatus.Accepted,
                Bdd = kind == TrilogusNodeKind.TestSpec
                    ? new BddSpec
                    {
                        Given = $"前提-{i}",
                        When = $"操作-{i}",
                        Then = $"結果-{i}"
                    }
                    : null
            });
        }

        var focused = new HashSet<string>(StringComparer.Ordinal) { "JRN-001", "AC-005" };

        var chatPrompt = ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Both, ws, focusedNodeIds: focused);
        Assert.Contains("- JRN-001 [journey_step]: タイトル-1 (詳細説明-1)", chatPrompt);
        Assert.Contains("- AC-005 [achievement_criterion]: タイトル-5 (詳細説明-5)", chatPrompt);
        Assert.Contains("- JRN-002 [journey_step]: タイトル-2", chatPrompt);
        Assert.DoesNotContain("詳細説明-2", chatPrompt);
        Assert.Contains("- TS-016 [test_spec]: タイトル-16", chatPrompt);
        Assert.DoesNotContain("詳細説明-16", chatPrompt);

        var jsonPrompt = ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Json, ws, focusedNodeIds: focused);
        Assert.Contains("- AC-005 [achievement_criterion]: タイトル-5 (詳細説明-5)", jsonPrompt);
        Assert.DoesNotContain("詳細説明-16", jsonPrompt);

        // Glossary extraction must bypass adaptive compression and include every node's description & BDD.
        var glossaryPrompt = ForumPromptBuilder.BuildGlossaryPrompt(ws);
        Assert.Contains("詳細説明-1", glossaryPrompt);
        Assert.Contains("詳細説明-2", glossaryPrompt);
        Assert.Contains("詳細説明-16", glossaryPrompt);
        Assert.Contains("BDD(Given:前提-16, When:操作-16, Then:結果-16)", glossaryPrompt);
        Assert.Contains("TS-016 When: 操作-16", glossaryPrompt);
    }

    [Fact]
    public void ForumPromptBuilder_SystemPrompts_ContainNoGarbageDomainVocabulary_AndEnforceBddConstraint()
    {
        var forbiddenDomainWords = new[]
        {
            "祝日振替",
            "ゴミ",
            "GarbageGuideApp",
            "CollectionDisplayState",
            "MunicipalitySelectionState",
            "ScheduleRuleState"
        };

        foreach (var mode in Enum.GetValues<ForumPromptMode>())
        {
            var systemPrompt = ForumPromptBuilder.BuildSystemPrompt(mode);
            foreach (var word in forbiddenDomainWords)
            {
                Assert.DoesNotContain(word, systemPrompt);
            }
        }

        var jsonSystem = ForumPromptBuilder.BuildSystemPrompt(ForumPromptMode.Json);
        Assert.Contains("test_spec のみ必須", jsonSystem);
        Assert.Contains("test_spec 以外の kind では bdd を出力しない", jsonSystem);

        var dialogueSystem = ForumPromptBuilder.BuildSystemPrompt(ForumPromptMode.Both);
        Assert.Contains("進行ルール", dialogueSystem);
    }

    [Fact]
    public void ForumPromptBuilder_JsonExtraction_GuidesUpstreamFirstOrderByCanvasFrontier()
    {
        // 1. Empty canvas -> require wish -> journey_step -> user_story -> achievement_criterion (no TV/TS yet)
        var emptyWs = new TrilogusWorkspaceDocument();
        var emptyPrompt = ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Json, emptyWs);
        Assert.Contains("確定キャンバスが空のため", emptyPrompt);
        Assert.Contains("wish → journey_step → user_story → achievement_criterion", emptyPrompt);
        Assert.Contains("test_viewpoint / test_spec は出力しないでください", emptyPrompt);

        // 2. Accepted US without AC -> explicitly require derives_ac achievement_criterion for that US
        var usOnlyWs = new TrilogusWorkspaceDocument
        {
            Nodes =
            [
                new TrilogusNode { Id = "RAT-001", Kind = TrilogusNodeKind.Wish, Title = "要望", Status = TrilogusNodeStatus.Accepted },
                new TrilogusNode { Id = "JRN-001", Kind = TrilogusNodeKind.JourneyStep, Title = "体験", Status = TrilogusNodeStatus.Accepted },
                new TrilogusNode { Id = "US-001", Kind = TrilogusNodeKind.UserStory, Title = "ストーリー", Status = TrilogusNodeStatus.Accepted }
            ],
            Edges =
            [
                new TrilogusEdge { Id = "E-1", Source = "RAT-001", Target = "JRN-001", Relation = TrilogusRelations.Motivates, Status = TrilogusNodeStatus.Accepted },
                new TrilogusEdge { Id = "E-2", Source = "JRN-001", Target = "US-001", Relation = TrilogusRelations.FocusesOn, Status = TrilogusNodeStatus.Accepted }
            ]
        };
        var usPrompt = ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Json, usOnlyWs);
        Assert.Contains("US-001", usPrompt);
        Assert.Contains("achievement_criterion（AC）がまだありません", usPrompt);
        Assert.Contains("derives_ac", usPrompt);

        // 3. Complete upstream (Garbage preset) -> new topic goes up to AC, existing AC goes to TV/TS
        var completeWs = BuiltInPresets.CreateGarbagePreset().Workspace;
        var completePrompt = ForumPromptBuilder.BuildChatPrompt(ForumPromptMode.Json, completeWs);
        Assert.Contains("必ず achievement_criterion まで出力", completePrompt);
        Assert.Contains("既存 AC への検証観点・例外補強の場合のみ test_viewpoint → test_spec", completePrompt);
    }
}
