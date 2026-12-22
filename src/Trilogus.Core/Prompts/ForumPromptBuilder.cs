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
        - 進行ルール: PO が新しい構想・前提・方式を提示したときは、その前提を受け入れて「体験（JRN）→ ストーリー（US）→ 達成基準（AC）」へ議論を前進させること。確定キャンバスで既に合意済みの論点や例外を何度も蒸し返さず、PO の最新発言のトピックに集中すること。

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
        - 新規ノードには必ず "tempId"（例: "T-JRN-1", "T-US-1", "T-AC-1", "T-TV-1", "T-TS-1"）を使い、"id" は使わない。既存の確定ノードID（RAT-001, JRN-001, US-001, AC-001 等）を source に参照する。
        - 【上流優先の抽出順序（厳守）】常に上流 → 下流（wish → journey_step → user_story → achievement_criterion → test_viewpoint → test_spec）の順で埋めること。
          1. 対象トピックの achievement_criterion（AC）がまだ存在しない段階では、test_viewpoint / test_spec を先に出力しないこと。
          2. 空キャンバスや新規トピックでは、1 回のパッチで上流から achievement_criterion まで（最大 4 ノード: wish→journey_step→user_story→achievement_criterion、または既存親から journey_step→user_story→achievement_criterion）を完結させ、test_viewpoint / test_spec は AC 確定後の次パッチに回すこと。
          3. 既に確定済みのノードと重複する内容は再生成しない。
        - bdd（given / when / then）は test_spec のみ必須。test_spec 以外の kind では bdd を出力しない（省略する）。
        - viewpointTags は test_viewpoint / test_spec に付与する。
        - 差分は 2〜4 ノード以内に絞り、各 description や bdd は 1 文で簡潔に出力する。

        # 出力スキーマ（抽象テンプレート）
        {
          "role": "dev_ai | qa_ai",
          "message": "<提案の1文要約>",
          "addNodes": [
            {
              "tempId": "T-<PREFIX>-1",
              "kind": "wish | journey_step | user_story | achievement_criterion | test_viewpoint | test_spec",
              "title": "<簡潔なタイトル>",
              "description": "<1文の説明>",
              "stakeholder": "<wishのみ・任意>",
              "viewpointTags": ["<test_viewpoint/test_specのみ: Boundary | Exception | Flow 等>"],
              "bdd": {"given": "<前提>", "when": "<操作>", "then": "<期待結果>"}
            }
          ],
          "addEdges": [
            {"source": "<既存確定ID または tempId>", "target": "<tempId>", "relation": "<許可リレーション>"}
          ]
        }
        ※ addNodes の各要素では、該当 kind に不要な任意キー（例: test_spec 以外の bdd、wish 以外の stakeholder）を省略すること。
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

        # 出力スキーマ（抽象テンプレート）
        {
          "newGlossaryTerms": [
            {
              "id": "TERM-<TYPE>-001",
              "canonicalName": "<AsciiIdentifier>",
              "displayName": "<日本語表示名>",
              "conceptType": "System | Actor | DomainObject | Attribute | Event | LifecycleState | StateVariable",
              "description": "<1文の定義>",
              "aliases": [],
              "logicalType": {
                "kind": "None | Enum | Boolean",
                "allowedValues": ["<InitialStateValue>", "<NextStateValue>"],
                "valueLabels": {"<InitialStateValue>": "<初期状態ラベル>", "<NextStateValue>": "<次状態ラベル>"}
              }
            }
          ],
          "journeyInitialStates": {
            "<JRN-###>": {"<TERM-LC-### or TERM-SV-###>": "<allowedValues内の初期値>"}
          }
        }
        ※ logicalType.kind が "None" の語彙（System / Actor / DomainObject / Event）では allowedValues を [] とし、valueLabels は省略すること。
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
        int adaptiveCompressionThreshold = DefaultAdaptiveCompressionThreshold,
        DiscussionPhase? currentPhase = null,
        string? selectedNodeId = null)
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

        var currentFocusBlock = BuildCurrentFocusBlock(currentPhase, selectedNodeId, acceptedNodes, workspace.Edges);

        var effectiveInstruction = !string.IsNullOrWhiteSpace(extraInstruction)
            ? extraInstruction.Trim()
            : mode == ForumPromptMode.Json
                ? BuildDefaultJsonExtractionInstruction(acceptedNodes, workspace.Edges, currentPhase, selectedNodeId)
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

        if (!string.IsNullOrWhiteSpace(currentFocusBlock))
        {
            lines.Add(string.Empty);
            lines.Add("[CURRENT_FOCUS]");
            lines.Add(currentFocusBlock);
        }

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

    private static string? BuildCurrentFocusBlock(
        DiscussionPhase? currentPhase,
        string? selectedNodeId,
        List<TrilogusNode> acceptedNodes,
        List<TrilogusEdge> allEdges)
    {
        if (!currentPhase.HasValue && string.IsNullOrWhiteSpace(selectedNodeId))
        {
            return null;
        }

        var lines = new List<string>();
        var selectedNode = !string.IsNullOrWhiteSpace(selectedNodeId)
            ? acceptedNodes.FirstOrDefault(n => string.Equals(n.Id, selectedNodeId, StringComparison.Ordinal))
            : null;

        if (currentPhase.HasValue)
        {
            var phase = currentPhase.Value;
            var step = DiscussionPhaseRules.GetStepNumber(phase);
            var label = DiscussionPhaseRules.GetShortLabel(phase);
            var phaseGuide = phase switch
            {
                DiscussionPhase.Story => "対象レーン: wish / journey_step / user_story。キケロ主導で体験とストーリーを固め、カトーは細かい例外テストには踏み込まずスコープと前提の抜け確認に留めること。",
                DiscussionPhase.Ac => "対象レーン: achievement_criterion（AC）。対象 US に対して「何ができたら合格か」を 1〜2 文の達成基準へ収束させること。",
                DiscussionPhase.Evidence => "対象レーン: test_viewpoint / test_spec（TV/TS）。対象 AC に対する境界値・異常系・Given/When/Then を詰めること。",
                _ => string.Empty
            };
            lines.Add($"現在フェーズ: {step}/3 {label}（{phaseGuide}）");
        }

        if (selectedNode is not null)
        {
            lines.Add($"対象ノード: {selectedNode.Id} [{SixLaneRules.GetKindName(selectedNode.Kind)}]: {selectedNode.Title}");
        }
        else if (currentPhase == DiscussionPhase.Ac)
        {
            var usCandidates = GetCandidateParentIds(acceptedNodes, allEdges, TrilogusNodeKind.UserStory, TrilogusNodeKind.AchievementCriterion);
            lines.Add(usCandidates.Count > 0
                ? $"対象ノード: 親 US 未選択（候補: {string.Join(", ", usCandidates)} — 孤立ノードを防ぐため、必ずいずれかの既存 US を source として紐づけてください）"
                : "対象ノード: 親 US 未選択（確定済み US がまだないため、必要なら user_story と achievement_criterion をセットで整理してください）");
        }
        else if (currentPhase == DiscussionPhase.Evidence)
        {
            var acCandidates = GetCandidateParentIds(acceptedNodes, allEdges, TrilogusNodeKind.AchievementCriterion, TrilogusNodeKind.TestViewpoint);
            lines.Add(acCandidates.Count > 0
                ? $"対象ノード: 親 AC 未選択（候補: {string.Join(", ", acCandidates)} — 孤立ノードを防ぐため、必ずいずれかの既存 AC を source として紐づけてください）"
                : "対象ノード: 親 AC 未選択（確定済み AC がまだないため、まず AC を合意してください）");
        }
        else
        {
            lines.Add("対象ノード: 新規トピック");
        }

        return string.Join('\n', lines);
    }

    private static List<string> GetCandidateParentIds(
        List<TrilogusNode> acceptedNodes,
        List<TrilogusEdge> allEdges,
        TrilogusNodeKind parentKind,
        TrilogusNodeKind childKind)
    {
        var acceptedById = acceptedNodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var hasChild = new HashSet<string>(StringComparer.Ordinal);
        foreach (var edge in allEdges)
        {
            if (edge.Status == TrilogusNodeStatus.Accepted
                && acceptedById.ContainsKey(edge.Source)
                && acceptedById.TryGetValue(edge.Target, out var tgt)
                && tgt.Kind == childKind)
            {
                hasChild.Add(edge.Source);
            }
        }

        var parents = acceptedNodes.Where(n => n.Kind == parentKind).ToList();
        var withoutChild = parents.Where(n => !hasChild.Contains(n.Id)).Select(n => n.Id).ToList();
        return (withoutChild.Count > 0 ? withoutChild : parents.Select(n => n.Id).ToList())
            .Take(5)
            .ToList();
    }

    private static string BuildDefaultJsonExtractionInstruction(
        List<TrilogusNode> acceptedNodes,
        List<TrilogusEdge> allEdges,
        DiscussionPhase? currentPhase,
        string? selectedNodeId)
    {
        if (currentPhase.HasValue)
        {
            var selectedNode = !string.IsNullOrWhiteSpace(selectedNodeId)
                ? acceptedNodes.FirstOrDefault(n => string.Equals(n.Id, selectedNodeId, StringComparison.Ordinal))
                : null;

            return currentPhase.Value switch
            {
                DiscussionPhase.Story => DefaultJsonExtractionInstruction + "\n" +
                    "【現在フェーズ: 1/3 体験・US】上流レーン（wish / journey_step / user_story）のみ 2〜3 ノードで抽出してください。この段階では achievement_criterion / test_viewpoint / test_spec は出力しないでください。",
                DiscussionPhase.Ac => BuildAcPhaseExtractionInstruction(acceptedNodes, allEdges, selectedNode),
                DiscussionPhase.Evidence => BuildEvidencePhaseExtractionInstruction(acceptedNodes, allEdges, selectedNode),
                _ => DefaultJsonExtractionInstruction
            };
        }

        if (acceptedNodes.Count == 0)
        {
            return DefaultJsonExtractionInstruction + "\n" +
                   "【現在の抽出段階】確定キャンバスが空のため、上流から順に wish → journey_step → user_story → achievement_criterion の 4 ノード（AC まで一気通貫）を出力してください。この段階では test_viewpoint / test_spec は出力しないでください。";
        }

        var acceptedById = acceptedNodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var outgoingBySource = new Dictionary<string, List<TrilogusNodeKind>>(StringComparer.Ordinal);
        foreach (var edge in allEdges)
        {
            if (edge.Status != TrilogusNodeStatus.Accepted)
            {
                continue;
            }

            if (!acceptedById.ContainsKey(edge.Source) || !acceptedById.TryGetValue(edge.Target, out var targetNode))
            {
                continue;
            }

            if (!outgoingBySource.TryGetValue(edge.Source, out var targets))
            {
                targets = [];
                outgoingBySource[edge.Source] = targets;
            }

            targets.Add(targetNode.Kind);
        }

        bool HasChildKind(string sourceId, TrilogusNodeKind childKind) =>
            outgoingBySource.TryGetValue(sourceId, out var kinds) && kinds.Contains(childKind);

        var usWithoutAc = acceptedNodes
            .Where(n => n.Kind == TrilogusNodeKind.UserStory && !HasChildKind(n.Id, TrilogusNodeKind.AchievementCriterion))
            .Select(n => n.Id)
            .ToList();
        if (usWithoutAc.Count > 0)
        {
            var targets = string.Join(", ", usWithoutAc.Take(3));
            return DefaultJsonExtractionInstruction + "\n" +
                   $"【現在の抽出段階】確定済み User Story（{targets}）に紐づく achievement_criterion（AC）がまだありません。test_viewpoint / test_spec より先に、これらを source にした achievement_criterion（relation: derives_ac）を必ず出力してください。";
        }

        var jrnWithoutUs = acceptedNodes
            .Where(n => n.Kind == TrilogusNodeKind.JourneyStep && !HasChildKind(n.Id, TrilogusNodeKind.UserStory))
            .Select(n => n.Id)
            .ToList();
        if (jrnWithoutUs.Count > 0)
        {
            var targets = string.Join(", ", jrnWithoutUs.Take(3));
            return DefaultJsonExtractionInstruction + "\n" +
                   $"【現在の抽出段階】確定済み Journey（{targets}）の配下が未完了です。上流順に user_story（focuses_on）→ achievement_criterion（derives_ac）まで出力してください（test_viewpoint / test_spec は AC 確定後に回してください）。";
        }

        var ratWithoutJrn = acceptedNodes
            .Where(n => n.Kind == TrilogusNodeKind.Wish && !HasChildKind(n.Id, TrilogusNodeKind.JourneyStep))
            .Select(n => n.Id)
            .ToList();
        if (ratWithoutJrn.Count > 0)
        {
            var targets = string.Join(", ", ratWithoutJrn.Take(3));
            return DefaultJsonExtractionInstruction + "\n" +
                   $"【現在の抽出段階】確定済み Wish（{targets}）の配下が未完了です。上流順に journey_step（motivates）→ user_story（focuses_on）→ achievement_criterion（derives_ac）まで出力してください（test_viewpoint / test_spec は AC 確定後に回してください）。";
        }

        return DefaultJsonExtractionInstruction + "\n" +
               "【現在の抽出段階】直近の会話が新しい体験・機能・方針の合意であれば、既存 RAT（または新規 wish）から上流順（journey_step → user_story → achievement_criterion）で必ず achievement_criterion まで出力し、test_viewpoint / test_spec は次パッチに回してください。既存 AC への検証観点・例外補強の場合のみ test_viewpoint → test_spec を出力してください。";
    }

    private static string BuildAcPhaseExtractionInstruction(
        List<TrilogusNode> acceptedNodes,
        List<TrilogusEdge> allEdges,
        TrilogusNode? selectedNode)
    {
        if (selectedNode is not null && selectedNode.Kind == TrilogusNodeKind.UserStory)
        {
            return DefaultJsonExtractionInstruction + "\n" +
                   $"【現在フェーズ: 2/3 AC合意】選択中の {selectedNode.Id} を source にし、relation: derives_ac で繋ぐ achievement_criterion（AC）を 1〜2 件出力してください。この段階では test_viewpoint / test_spec は出力しないでください。";
        }

        var usCandidates = GetCandidateParentIds(acceptedNodes, allEdges, TrilogusNodeKind.UserStory, TrilogusNodeKind.AchievementCriterion);
        if (usCandidates.Count > 0)
        {
            return DefaultJsonExtractionInstruction + "\n" +
                   $"【現在フェーズ: 2/3 AC合意】親 US が未選択です。既存 US 候補（{string.Join(", ", usCandidates)}）のいずれかを source にし、relation: derives_ac で繋ぐ achievement_criterion（AC）を必ず出力してください。この段階では test_viewpoint / test_spec は出力しないでください。";
        }

        return DefaultJsonExtractionInstruction + "\n" +
               "【現在フェーズ: 2/3 AC合意】確定済み US がまだないため、user_story とそれに derives_ac で繋がる achievement_criterion（AC）をセットで出力してください。この段階では test_viewpoint / test_spec は出力しないでください。";
    }

    private static string BuildEvidencePhaseExtractionInstruction(
        List<TrilogusNode> acceptedNodes,
        List<TrilogusEdge> allEdges,
        TrilogusNode? selectedNode)
    {
        if (selectedNode is not null && selectedNode.Kind == TrilogusNodeKind.AchievementCriterion)
        {
            return DefaultJsonExtractionInstruction + "\n" +
                   $"【現在フェーズ: 3/3 TV/TS検証】選択中の {selectedNode.Id} を source にし、test_viewpoint（relation: verifies）と test_spec（relation: refines_test、bdd 必須）を 2〜4 ノード以内で出力してください。";
        }

        var acCandidates = GetCandidateParentIds(acceptedNodes, allEdges, TrilogusNodeKind.AchievementCriterion, TrilogusNodeKind.TestViewpoint);
        if (acCandidates.Count > 0)
        {
            return DefaultJsonExtractionInstruction + "\n" +
                   $"【現在フェーズ: 3/3 TV/TS検証】親 AC が未選択です。既存 AC 候補（{string.Join(", ", acCandidates)}）のいずれかを source にし、test_viewpoint（relation: verifies）と test_spec（relation: refines_test、bdd 必須）を出力してください。";
        }

        return DefaultJsonExtractionInstruction + "\n" +
               "【現在フェーズ: 3/3 TV/TS検証】確定済み AC がまだありません。先に achievement_criterion（AC）または test_viewpoint / test_spec の骨格を出力してください。";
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
