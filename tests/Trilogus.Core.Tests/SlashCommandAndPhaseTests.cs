using Trilogus.Core.Domain;
using Trilogus.Core.Linting;
using Trilogus.Core.Presets;
using Trilogus.Core.Prompts;

namespace Trilogus.Core.Tests;

public sealed class SlashCommandAndPhaseTests
{
    [Theory]
    [InlineData("/next", SlashCommandKind.Next, null)]
    [InlineData("/done", SlashCommandKind.Next, null)]
    [InlineData("/story", SlashCommandKind.Story, null)]
    [InlineData("/ac", SlashCommandKind.Ac, null)]
    [InlineData("/tv", SlashCommandKind.Tv, null)]
    [InlineData("/extract", SlashCommandKind.Extract, null)]
    [InlineData("/map", SlashCommandKind.Extract, null)]
    [InlineData("/extract 通知機能のACを抽出", SlashCommandKind.Extract, "通知機能のACを抽出")]
    [InlineData("/focus US-001", SlashCommandKind.Focus, "US-001")]
    [InlineData("/focus clear", SlashCommandKind.Focus, "clear")]
    [InlineData("/break", SlashCommandKind.Break, null)]
    [InlineData("/help", SlashCommandKind.Help, null)]
    public void SlashCommandParser_ParsesAllValidCommandsAndAliases(
        string input,
        SlashCommandKind expectedKind,
        string? expectedArg)
    {
        var result = SlashCommandParser.Parse(input);

        Assert.True(result.IsSlashCommand);
        Assert.True(result.IsValid);
        Assert.Equal(expectedKind, result.Kind);
        Assert.Equal(expectedArg, result.Argument);
        Assert.Null(result.ErrorMessage);
    }

    [Fact]
    public void SlashCommandParser_HandlesPlainTextInvalidArgsUnknownCommandsAndSuggestions()
    {
        var plain = SlashCommandParser.Parse("普通の相談メッセージ");
        Assert.False(plain.IsSlashCommand);
        Assert.False(plain.IsValid);

        var missingArg = SlashCommandParser.Parse("/focus");
        Assert.True(missingArg.IsSlashCommand);
        Assert.False(missingArg.IsValid);
        Assert.Contains("/focus", missingArg.ErrorMessage);

        var unknown = SlashCommandParser.Parse("/foobar");
        Assert.True(unknown.IsSlashCommand);
        Assert.False(unknown.IsValid);
        Assert.Contains("/foobar", unknown.ErrorMessage);

        Assert.Equal(8, SlashCommandParser.GetSuggestions("/").Count);
        Assert.Contains(SlashCommandParser.GetSuggestions("/ex"), d => d.Kind == SlashCommandKind.Extract);
        Assert.Contains(SlashCommandParser.GetSuggestions("/do"), d => d.Kind == SlashCommandKind.Next);
        Assert.Empty(SlashCommandParser.GetSuggestions("/focus US-001"));
        Assert.Empty(SlashCommandParser.GetSuggestions("plain text"));
    }

    [Fact]
    public void DiscussionPhaseRules_TryAdvancePhase_AcceptsNodes_AutoFocusesFirstAndReportsOtherCandidates()
    {
        var ws = new TrilogusWorkspaceDocument
        {
            Nodes =
            [
                new TrilogusNode { Id = "T-RAT-1", Kind = TrilogusNodeKind.Wish, Title = "要望", Status = TrilogusNodeStatus.Proposed },
                new TrilogusNode { Id = "T-JRN-1", Kind = TrilogusNodeKind.JourneyStep, Title = "体験", Status = TrilogusNodeStatus.Proposed },
                new TrilogusNode { Id = "T-US-1", Kind = TrilogusNodeKind.UserStory, Title = "ストーリー1", Status = TrilogusNodeStatus.Proposed },
                new TrilogusNode { Id = "T-US-2", Kind = TrilogusNodeKind.UserStory, Title = "ストーリー2", Status = TrilogusNodeStatus.Proposed }
            ],
            Edges =
            [
                new TrilogusEdge { Id = "E-1", Source = "T-RAT-1", Target = "T-JRN-1", Relation = TrilogusRelations.Motivates, Status = TrilogusNodeStatus.Proposed },
                new TrilogusEdge { Id = "E-2", Source = "T-JRN-1", Target = "T-US-1", Relation = TrilogusRelations.FocusesOn, Status = TrilogusNodeStatus.Proposed },
                new TrilogusEdge { Id = "E-3", Source = "T-JRN-1", Target = "T-US-2", Relation = TrilogusRelations.FocusesOn, Status = TrilogusNodeStatus.Proposed }
            ]
        };

        // Story -> Ac: accepts all 4 nodes, focuses US-001, reports US-002 as other candidate, inserts labeled topic_break.
        var step1 = DiscussionPhaseRules.TryAdvancePhase(ws, DiscussionPhase.Story, currentSelectedNodeId: null);
        Assert.True(step1.Succeeded);
        Assert.Equal(DiscussionPhase.Ac, step1.NextPhase);
        Assert.Equal(4, step1.AcceptedCount);
        Assert.Equal("US-001", step1.NextSelectedNodeId);
        Assert.Equal(["US-002"], step1.OtherCandidateIds);
        Assert.Equal(TrilogusChatSenders.TopicBreak, ws.Messages[^1].Sender);
        Assert.Contains("体験・US 完了 → AC合意 へ", ws.Messages[^1].Text);

        // Add proposed AC and advance Ac -> Evidence
        ws.Nodes.Add(new TrilogusNode { Id = "T-AC-1", Kind = TrilogusNodeKind.AchievementCriterion, Title = "AC1", Status = TrilogusNodeStatus.Proposed });
        ws.Edges.Add(new TrilogusEdge { Id = "E-4", Source = "US-001", Target = "T-AC-1", Relation = TrilogusRelations.DerivesAc, Status = TrilogusNodeStatus.Proposed });

        var step2 = DiscussionPhaseRules.TryAdvancePhase(ws, DiscussionPhase.Ac, step1.NextSelectedNodeId);
        Assert.True(step2.Succeeded);
        Assert.Equal(DiscussionPhase.Evidence, step2.NextPhase);
        Assert.Equal(1, step2.AcceptedCount);
        Assert.Equal("AC-001", step2.NextSelectedNodeId);
        Assert.Empty(step2.OtherCandidateIds);

        // Advance Evidence -> Story: clears focus for next topic
        var step3 = DiscussionPhaseRules.TryAdvancePhase(ws, DiscussionPhase.Evidence, step2.NextSelectedNodeId);
        Assert.True(step3.Succeeded);
        Assert.Equal(DiscussionPhase.Story, step3.NextPhase);
        Assert.Null(step3.NextSelectedNodeId);
    }

    [Fact]
    public void DiscussionPhaseRules_TryAdvancePhase_BlocksWhenProposedNodesHaveCanvasLintErrors()
    {
        var ws = BuiltInPresets.CreateGarbagePreset().Workspace;
        // Proposed test_spec missing BDD -> must block /next
        ws.Nodes.Add(new TrilogusNode
        {
            Id = "T-TS-99",
            Kind = TrilogusNodeKind.TestSpec,
            Title = "BDD欠落テスト",
            Status = TrilogusNodeStatus.Proposed,
            Bdd = null
        });

        var result = DiscussionPhaseRules.TryAdvancePhase(ws, DiscussionPhase.Evidence, "AC-001");

        Assert.False(result.Succeeded);
        Assert.Equal(DiscussionPhase.Evidence, result.NextPhase);
        Assert.Equal(0, result.AcceptedCount);
        Assert.Contains(result.BlockingLintIssues, i => i.Code == CanvasLinter.CodeBddMissing);
        // Proposed node remains untouched.
        Assert.Contains(ws.Nodes, n => n.Id == "T-TS-99" && n.Status == TrilogusNodeStatus.Proposed);
    }

    [Fact]
    public void ForumPromptBuilder_WithPhaseAndUnselectedParent_InjectsCurrentFocusAndParentCandidates()
    {
        var ws = BuiltInPresets.CreateGarbagePreset().Workspace;

        var acPrompt = ForumPromptBuilder.BuildChatPrompt(
            ForumPromptMode.Json,
            ws,
            currentPhase: DiscussionPhase.Ac,
            selectedNodeId: null);

        Assert.Contains("[CURRENT_FOCUS]", acPrompt);
        Assert.Contains("現在フェーズ: 2/3 AC合意", acPrompt);
        Assert.Contains("親 US 未選択", acPrompt);
        Assert.Contains("US-001", acPrompt);
        Assert.Contains("achievement_criterion（AC）を必ず出力", acPrompt);

        var evidencePrompt = ForumPromptBuilder.BuildChatPrompt(
            ForumPromptMode.Both,
            ws,
            currentPhase: DiscussionPhase.Evidence,
            selectedNodeId: null);

        Assert.Contains("[CURRENT_FOCUS]", evidencePrompt);
        Assert.Contains("現在フェーズ: 3/3 TV/TS検証", evidencePrompt);
        Assert.Contains("親 AC 未選択", evidencePrompt);
        Assert.Contains("AC-001", evidencePrompt);
    }
}
