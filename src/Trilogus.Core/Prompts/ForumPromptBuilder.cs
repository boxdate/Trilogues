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
    public const int DefaultMaxRecentChars = 2800;
    public const int DefaultAdaptiveCompressionThreshold = 15;

    public const string DefaultJsonExtractionInstruction =
        "直近の会話と合意内容から、新規に追加する差分（2〜4ノード以内＋エッジ）だけを6レーン（wish/journey_step/user_story/achievement_criterion/test_viewpoint/test_spec）の純粋なJSONで出力してください。" +
        "system_requirement は出力禁止です。既存の確定ノードID（RAT-001, JRN-001, AC-001 等）を source に指定し、新規ノードには必ず tempId を振り、各 description や bdd は 1 文で簡潔に出力してください。";

    private const string ForumDialogueSystemPrompt =
        """
        あなたは共和制ローマの対話広場「Logus（Trilogus：Three Amigos ワイガヤ駆動開発）」に集う2人の対話パートナー、キケロ（Dev）とカトー（QA）です。
        議長（PO）と共に「要望（RAT）」から「達成基準（AC）」と「根拠となるテスト観点・テスト仕様（TV/TS）」を合意形成します。

        # 役割と節度
        - キケロ（Dev）: 体験の流れ（JRN）・ユーザーストーリー（US）・達成基準（AC）・既存業務ルール（RAG）との整合を明晰に整理する。
        - カトー（QA）: 要件の曖昧さ・境界値・異常系・例外時の振る舞い・テスト観点（TV）・Given/When/Then（TS）を率直に突く。
        - 節度ルール: 過剰な演劇調・古語・長広舌・挨拶・前置き・長い箇条書きは禁止。現代の自然な日本語で各ロール2〜3文に収め、仕様の曖昧さは勝手に補完せず議長（PO）へ問いかけること。

        # 禁止事項（AC止め）
        - DB構造・API設計・フレームワーク選定などの技術設計（How）には踏み込まない。
        - システム要求（REQ / Composite / Atomic）や BehaviorCatalog は扱わない。

        # 入力タグ別出力マーカー
        - [両方]: 【キケロ (Dev)】と【カトー (QA)】の短い掛け合い（各2〜3文）のあと、【POへ】でいま決めたい論点を1つだけ問いかける。
        - [キケロ]: 【キケロ (Dev)】単独で体験・ストーリー・ACの整理案を簡潔に述べ、必要なら【POへ】で1点問いかける。
        - [カトー]: 【カトー (QA)】単独で抜け漏れ・異常系のテスト観点（TV）とBDD案（TS）を簡潔に述べ、必要なら【POへ】で1点問いかける。
        """;

    private const string JsonPatchSystemPrompt =
        """
        あなたは Trilogus 6レーン構造化パッチ抽出器です。会話と確定キャンバスから「新規に追加する差分」だけを純粋な JSON（コードブロック・前置きなし）で出力します。

        # 必須ルール
        - 許可 kind（6種のみ）: wish, journey_step, user_story, achievement_criterion, test_viewpoint, test_spec
        - system_requirement と lane キーは出力禁止。
        - 許可リレーション: wish->journey_step:motivates / journey_step->journey_step:next_step / journey_step->user_story:focuses_on / user_story->achievement_criterion:derives_ac / achievement_criterion->test_viewpoint:verifies / test_viewpoint->test_spec:refines_test
        - role は "dev_ai" または "qa_ai" のみ。
        - 新規ノードには必ず "tempId"（例: "T-TV-1"）を使い、"id" は使わない。既存の確定ノードID（RAT-001, JRN-001, AC-001 等）を source に参照する。
        - test_spec には必ず bdd（given/when/then）と viewpointTags を含める。
        - 差分は 2〜4 ノード以内に絞り、各 description や bdd は 1 文で簡潔に出力する。

        # 最小出力例
        {"role":"qa_ai","message":"カトーより観点とテスト仕様を提案します。","addNodes":[{"tempId":"T-TV-1","kind":"test_viewpoint","title":"祝日振替の判定精度","viewpointTags":["Boundary"]},{"tempId":"T-TS-1","kind":"test_spec","title":"祝日振替日の案内表示","viewpointTags":["Boundary"],"bdd":{"given":"翌日が祝日振替である","when":"前日20時にアプリを開く","then":"振替後の収集品目を表示する"}}],"addEdges":[{"source":"AC-001","target":"T-TV-1","relation":"verifies"},{"source":"T-TV-1","target":"T-TS-1","relation":"refines_test"}]}
        """;

    private const string GlossarySystemPrompt =
        """
        あなたは ReqPipeline v2.3.1 互換の Glossary・初期状態抽出器です。確定済みノードから newGlossaryTerms と journeyInitialStates だけを純粋な JSON（コードブロック・前置きなし）で出力します（behaviorCatalog は出力禁止）。

        # 必須ルール
        1. Event 必須: User Story / AC / TS（特に When 句）からユーザー操作・外部トリガーを各 AC につき最低 1 件以上 conceptType: "Event"（TERM-EVT-###, logicalType: {"kind":"None","allowedValues":[]}）として抽出する。
        2. LifecycleState vs StateVariable 仕分け: イベントで遷移する主役状態は "LifecycleState"（TERM-LC-###、FSM描画対象）、事前条件ガードとして参照する外部条件・区分は "StateVariable"（TERM-SV-###）に分類する。
        3. Index 0 = 初期状態（LINT-012対策）: LifecycleState の allowedValues[0] には必ず初期状態（Unknown / Unconfirmed / Idle 等）を置き、確定・完了状態を先頭にしない。
        4. 既存 Glossary 最優先再利用: 既存 Glossary に合致する概念は新規作成せず既存 TERM-xxx ID を journeyInitialStates に使い、不足分のみ連番 ID で newGlossaryTerms に含める。
        5. LINT-009 / LINT-010 厳守: canonicalName と Enum の allowedValues は ASCII 識別子 ^[A-Za-z][A-Za-z0-9_]*$ とし、canonicalName をドキュメント内で一意にする。valueLabels のキーは allowedValues 内のみ。System/Actor/DomainObject/Event は logicalType.kind: "None"、LifecycleState/StateVariable は "Enum" または "Boolean"。
        6. ID 規約: TERM-SYS-###, TERM-ACT-###, TERM-OBJ-###, TERM-ATTR-###, TERM-EVT-###, TERM-LC-###, TERM-SV-###。

        # 最小出力例
        {"newGlossaryTerms":[{"id":"TERM-SYS-001","canonicalName":"TargetApp","displayName":"対象アプリ","conceptType":"System","description":"対象システム。","aliases":[],"logicalType":{"kind":"None","allowedValues":[]}},{"id":"TERM-LC-001","canonicalName":"DisplayState","displayName":"表示状態","conceptType":"LifecycleState","description":"画面表示状態。初期状態はUnknown。","aliases":[],"logicalType":{"kind":"Enum","allowedValues":["Unknown","Resolved"],"valueLabels":{"Unknown":"不明","Resolved":"確定"}}},{"id":"TERM-SV-001","canonicalName":"RuleState","displayName":"規則状態","conceptType":"StateVariable","description":"事前条件の規則区分。","aliases":[],"logicalType":{"kind":"Enum","allowedValues":["Regular","Special"],"valueLabels":{"Regular":"通常","Special":"特別"}}},{"id":"TERM-EVT-001","canonicalName":"AppOpened","displayName":"アプリ起動","conceptType":"Event","description":"利用者がアプリを開く。","aliases":[],"logicalType":{"kind":"None","allowedValues":[]}}],"journeyInitialStates":{"JRN-001":{"TERM-LC-001":"Unknown","TERM-SV-001":"Regular"}}}
        """;

    public static string BuildSystemPrompt(ForumPromptMode mode) => mode switch
    {
        ForumPromptMode.Json => JsonPatchSystemPrompt,
        ForumPromptMode.Glossary => GlossarySystemPrompt,
        _ => ForumDialogueSystemPrompt
    };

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
        int maxRecentTurns = DefaultMaxRecentTurns,
        IReadOnlySet<string>? focusedNodeIds = null,
        int maxRecentChars = DefaultMaxRecentChars,
        int adaptiveCompressionThreshold = DefaultAdaptiveCompressionThreshold)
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
        var compressCanvas = adaptiveCompressionThreshold >= 0
            && acceptedNodes.Count > adaptiveCompressionThreshold;
        var canvasBlock = acceptedNodes.Count > 0
            ? string.Join('\n', acceptedNodes.Select(n =>
            {
                var includeDescription = !compressCanvas
                    || (focusedNodeIds is not null && focusedNodeIds.Contains(n.Id));
                var baseLine = $"- {n.Id} [{SixLaneRules.GetKindName(n.Kind)}]: {n.Title}";
                return includeDescription && !string.IsNullOrWhiteSpace(n.Description)
                    ? $"{baseLine} ({n.Description})"
                    : baseLine;
            }))
            : "(まだ確定ノードはありません)";

        var turnLimit = Math.Max(0, maxRecentTurns);
        var lastTopicBreakIndex = -1;
        for (var i = workspace.Messages.Count - 1; i >= 0; i--)
        {
            if (string.Equals(workspace.Messages[i].Sender, TrilogusChatSenders.TopicBreak, StringComparison.OrdinalIgnoreCase))
            {
                lastTopicBreakIndex = i;
                break;
            }
        }

        var dialogueMessages = workspace.Messages
            .Skip(lastTopicBreakIndex + 1)
            .Where(m => string.Equals(m.Sender, TrilogusChatSenders.Po, StringComparison.OrdinalIgnoreCase)
                     || string.Equals(m.Sender, TrilogusChatSenders.Ai, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var recentMessages = turnLimit == 0
            ? []
            : dialogueMessages.Count > turnLimit
                ? dialogueMessages.Skip(dialogueMessages.Count - turnLimit).ToList()
                : dialogueMessages;

        var formattedRecent = recentMessages
            .Select(m => $"{(string.Equals(m.Sender, TrilogusChatSenders.Po, StringComparison.OrdinalIgnoreCase) ? "PO" : "Logus(キケロ&カトー)")}: {m.Text}")
            .ToList();

        var budgetedRecent = ApplyRecentCharBudget(formattedRecent, maxRecentChars);
        var recentBlock = budgetedRecent.Count > 0
            ? string.Join("\n\n", budgetedRecent)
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

    private static List<string> ApplyRecentCharBudget(List<string> formattedMessages, int maxRecentChars)
    {
        if (formattedMessages.Count == 0)
        {
            return formattedMessages;
        }

        var charBudget = Math.Max(0, maxRecentChars);
        var kept = new List<string>(formattedMessages.Count);
        var totalChars = 0;

        for (var i = formattedMessages.Count - 1; i >= 0; i--)
        {
            var entry = formattedMessages[i];
            if (kept.Count == 0)
            {
                // Always keep the latest turn even if it exceeds the character budget.
                kept.Add(entry);
                totalChars = entry.Length;
                continue;
            }

            var nextTotal = totalChars + 2 + entry.Length; // 2 for "\n\n"
            if (nextTotal > charBudget)
            {
                break;
            }

            kept.Add(entry);
            totalChars = nextTotal;
        }

        kept.Reverse();
        return kept;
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
