using Trilogus.Core.Bridge;
using Trilogus.Core.Domain;

namespace Trilogus.Core.Prompts;

public enum ForumPromptMode
{
    Both,
    Cicero,
    Cato,
    Json,
    Glossary
}

public static class ForumPromptBuilder
{
    public const int DefaultMaxRecentTurns = 6;

    public const string DefaultJsonExtractionInstruction =
        "直近の会話と合意内容から、新規に追加する差分（2〜5ノード＋エッジ）だけを6レーン（wish/journey_step/user_story/achievement_criterion/test_viewpoint/test_spec）の純粋なJSONで出力してください。" +
        "system_requirement は出力禁止です。既存の確定ノードID（RAT-001, JRN-001, AC-001 等）を source に指定し、新規ノードには必ず tempId を振ってください。";

    public static string GetModeTag(ForumPromptMode mode) => mode switch
    {
        ForumPromptMode.Both => "[両方]",
        ForumPromptMode.Cicero => "[キケロ]",
        ForumPromptMode.Cato => "[カトー]",
        ForumPromptMode.Json => "[JSON]",
        ForumPromptMode.Glossary => "[GLOSSARY]",
        _ => "[両方]"
    };

    public static string BuildChatPrompt(
        ForumPromptMode mode,
        TrilogusWorkspaceDocument workspace,
        string? extraInstruction = null,
        int maxRecentTurns = DefaultMaxRecentTurns)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        if (mode == ForumPromptMode.Glossary)
        {
            return BuildGlossaryPrompt(workspace, baseDocument: null);
        }

        var ragLines = workspace.RagSnippets
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => $"- {s.Trim()}")
            .ToList();
        var ragBlock = ragLines.Count > 0 ? string.Join('\n', ragLines) : "(なし)";

        var acceptedNodes = workspace.Nodes
            .Where(n => n.Status == TrilogusNodeStatus.Accepted)
            .ToList();
        var canvasBlock = acceptedNodes.Count > 0
            ? string.Join('\n', acceptedNodes.Select(n =>
                $"- {n.Id} [{SixLaneRules.GetKindName(n.Kind)}]: {n.Title}" +
                (string.IsNullOrWhiteSpace(n.Description) ? string.Empty : $" ({n.Description})")))
            : "(まだ確定ノードはありません)";

        var turnLimit = Math.Max(0, maxRecentTurns);
        var dialogueMessages = workspace.Messages
            .Where(m => string.Equals(m.Sender, "po", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(m.Sender, "ai", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var recentMessages = turnLimit == 0
            ? []
            : dialogueMessages.Count > turnLimit
                ? dialogueMessages.Skip(dialogueMessages.Count - turnLimit).ToList()
                : dialogueMessages;

        var recentBlock = recentMessages.Count > 0
            ? string.Join("\n\n", recentMessages.Select(m =>
                $"{(string.Equals(m.Sender, "po", StringComparison.OrdinalIgnoreCase) ? "PO" : "Logus(キケロ&カトー)")}: {m.Text}"))
            : "(なし)";

        var effectiveInstruction = !string.IsNullOrWhiteSpace(extraInstruction)
            ? extraInstruction.Trim()
            : mode == ForumPromptMode.Json
                ? DefaultJsonExtractionInstruction
                : null;

        var lines = new List<string>
        {
            GetModeTag(mode),
            "[RAG_SNIPPETS]",
            ragBlock,
            string.Empty,
            "[CANVAS_SUMMARY (ACCEPTED ONLY)]",
            canvasBlock,
            string.Empty,
            "[RECENT_CHAT]",
            recentBlock
        };

        if (!string.IsNullOrWhiteSpace(effectiveInstruction))
        {
            lines.Add(string.Empty);
            lines.Add("[INSTRUCTION]");
            lines.Add(effectiveInstruction);
        }

        return string.Join('\n', lines);
    }

    public static string BuildGlossaryPrompt(
        TrilogusWorkspaceDocument workspace,
        KnowledgeGraphDocument? baseDocument = null)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        var accepted = workspace.Nodes
            .Where(n => n.Status == TrilogusNodeStatus.Accepted)
            .ToList();

        var existingGlossarySummary = baseDocument?.Glossary is { Count: > 0 }
            ? string.Join('\n', baseDocument.Glossary.Select(g =>
            {
                var ltDesc = g.LogicalType is not null
                    && string.Equals(g.LogicalType.Kind, ReqPipelineLogicalTypeKinds.Enum, StringComparison.Ordinal)
                    ? $"Enum:[{string.Join(',', g.LogicalType.AllowedValues ?? [])}]"
                    : g.LogicalType?.Kind ?? ReqPipelineLogicalTypeKinds.None;
                return $"- {g.Id} [{g.ConceptType}] {g.CanonicalName} ({g.DisplayName}) {ltDesc}";
            }))
            : "(初回エクスポートのため既存 Glossary なし)";

        var targetKinds = new HashSet<TrilogusNodeKind>
        {
            TrilogusNodeKind.JourneyStep,
            TrilogusNodeKind.UserStory,
            TrilogusNodeKind.AchievementCriterion,
            TrilogusNodeKind.TestViewpoint,
            TrilogusNodeKind.TestSpec
        };

        var acAndEvidenceLines = accepted
            .Where(n => targetKinds.Contains(n.Kind))
            .Select(n =>
            {
                var line = $"- {n.Id} [{SixLaneRules.GetKindName(n.Kind)}]: {n.Title}";
                if (!string.IsNullOrWhiteSpace(n.Description))
                {
                    line += $" / {n.Description}";
                }

                if (n.Bdd is not null)
                {
                    line += $" / BDD(Given:{n.Bdd.Given}, When:{n.Bdd.When}, Then:{n.Bdd.Then})";
                }

                return line;
            })
            .ToList();

        var acAndEvidenceBlock = acAndEvidenceLines.Count > 0
            ? string.Join('\n', acAndEvidenceLines)
            : "(確定ノードなし)";

        var whenHintLines = accepted
            .Where(n => n.Kind == TrilogusNodeKind.TestSpec
                && n.Bdd is not null
                && !string.IsNullOrWhiteSpace(n.Bdd.When))
            .Select(n => $"- {n.Id} When: {n.Bdd!.When} (Given: {n.Bdd.Given})")
            .ToList();

        var whenHintsBlock = whenHintLines.Count > 0
            ? string.Join('\n', whenHintLines)
            : "(TSのWhen句なし。User Story / AC からユーザー操作・外部トリガーを抽出してください)";

        var acCount = accepted.Count(n => n.Kind == TrilogusNodeKind.AchievementCriterion);

        return string.Join('\n',
        [
            GetModeTag(ForumPromptMode.Glossary),
            "[EXISTING_REQPIPELINE_GLOSSARY (DO NOT DUPLICATE; REUSE IDs IN journeyInitialStates)]",
            existingGlossarySummary,
            string.Empty,
            "[TRILOGUS_ACCEPTED_NODES]",
            acAndEvidenceBlock,
            string.Empty,
            "[TRIGGER_HINTS_FROM_TS_WHEN (EXTRACT AS conceptType: Event)]",
            whenHintsBlock,
            string.Empty,
            "[INSTRUCTION]",
            "確定済み Journey (JRN-###) / User Story / AC / TV / TS をもとに、ReqPipeline v2.3.1 互換の newGlossaryTerms と journeyInitialStates を純粋な JSON のみで出力してください（behaviorCatalog は出力禁止）。",
            $"1. 【Event必須】現在 AC は {acCount} 件あります。User Story / AC / TS の When 句からユーザー操作・外部トリガーを各 AC につき最低 1 件以上、必ず conceptType: \"Event\" (TERM-EVT-###, logicalType.kind: \"None\") として抽出してください。",
            "2. 【LifecycleState vs StateVariable の仕分け】イベントを受けて遷移する主役の状態は conceptType: \"LifecycleState\" (TERM-LC-###、FSM描画対象) に、事前条件（ガード）として参照する外部条件・カレンダー区分等は conceptType: \"StateVariable\" (TERM-SV-###) に明確に分類してください。",
            "3. 【LifecycleState 先頭＝初期状態】ReqPipeline の FSM は LifecycleState の allowedValues[0] を Initial 状態（LINT-012 起点）として扱います。必ず初期状態（Unknown / Unconfirmed / Idle 等）を先頭要素に置き、Resolved / Confirmed 等の確定状態を先頭にしないでください。",
            "4. 【既存Glossary再利用】既存 Glossary に合致する概念は新規作成せず既存 TERM-xxx ID を再利用し、不足分だけ新しい連番 ID で newGlossaryTerms に含めてください。",
            "5. 複数の Journey (AC) にまたがる共有状態（LifecycleState / StateVariable）は必ず各 JRN-### の journeyInitialStates に入れてください。"
        ]);
    }
}
