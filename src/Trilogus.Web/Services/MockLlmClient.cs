using System.Diagnostics;
using System.Text.Json;
using Trilogus.Core.Bridge;
using Trilogus.Core.Domain;
using Trilogus.Core.Prompts;

namespace Trilogus.Web.Services;

public sealed class MockLlmClient : ILlmClient
{
    public string ModeName => "Mock";

    public async Task<LlmChatResponse> SendChatAsync(
        LlmChatRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var sw = Stopwatch.StartNew();
        await Task.Delay(180, cancellationToken);

        var content = request.Mode switch
        {
            ForumPromptMode.Cicero => BuildCiceroReply(request.WorkspaceContext),
            ForumPromptMode.Cato => BuildCatoReply(request.WorkspaceContext),
            ForumPromptMode.Json => BuildJsonPatchReply(request.WorkspaceContext),
            ForumPromptMode.Glossary => BuildGlossaryReply(),
            _ => BuildBothReply(request.WorkspaceContext)
        };

        sw.Stop();
        return new LlmChatResponse(content, Model: "mock-trilogus", Elapsed: sw.Elapsed);
    }

    private static string GetLatestPoTopic(TrilogusWorkspaceDocument? workspace)
    {
        var lastPo = workspace?.Messages
            .LastOrDefault(m => string.Equals(m.Sender, "po", StringComparison.OrdinalIgnoreCase))
            ?.Text?.Trim();

        if (string.IsNullOrWhiteSpace(lastPo))
        {
            return "今回の合意対象";
        }

        return lastPo.Length > 42 ? lastPo[..42] + "…" : lastPo;
    }

    private static string BuildBothReply(TrilogusWorkspaceDocument? workspace)
    {
        var topic = GetLatestPoTopic(workspace);
        var targetAc = FindAnchorAc(workspace);
        var acRef = targetAc is not null ? $"（{targetAc.Id}）" : string.Empty;

        return
            $"【キケロ (Dev)】\n" +
            $"「{topic}」について、利用者が迷わず判断できる体験の筋道{acRef}として整理できます。既存の確定レーンと整合する形で、達成基準の境界を明確に保ちましょう。\n\n" +
            $"【カトー (QA)】\n" +
            $"楽観的な前提は置けません。データ更新遅延や通信断・未定義ルールが重なった異常系でも誤案内を起こさないよう、フォールバック条件を根拠観点（TV）とBDD（TS）へ切り出すべきです。\n\n" +
            $"【POへ】\n" +
            $"異常系・境界条件を点線提案として6レーンへ追加しますか？ よろしければ「マップ抽出」を押してください。";
    }

    private static string BuildCiceroReply(TrilogusWorkspaceDocument? workspace)
    {
        var topic = GetLatestPoTopic(workspace);
        return
            $"【キケロ (Dev)】\n" +
            $"「{topic}」の意図をユーザー体験の流れとして見直すと、利用者が操作前に期待結果を把握できる状態が要になります。まずは対象ストーリーと達成基準の粒度を揃えてから細部を詰めましょう。\n\n" +
            $"【POへ】\n" +
            $"この体験の区切りで進めてよいでしょうか？";
    }

    private static string BuildCatoReply(TrilogusWorkspaceDocument? workspace)
    {
        var topic = GetLatestPoTopic(workspace);
        return
            $"【カトー (QA)】\n" +
            $"「{topic}」に対する反証観点を挙げます。入力未確定・権限不足・外部データ未更新の3条件で期待結果が曖昧です。判定不能時に安全側へ倒す振る舞いを BDD の Given/When/Then で固定してください。\n\n" +
            $"【POへ】\n" +
            $"この異常系フォールバックをマップ抽出して検証根拠に加えますか？";
    }

    private static string BuildJsonPatchReply(TrilogusWorkspaceDocument? workspace)
    {
        var anchorAc = FindAnchorAc(workspace);
        TrilogusPatchPayload payload;

        if (anchorAc is not null)
        {
            var topic = GetLatestPoTopic(workspace);
            var proposedCount = workspace?.Nodes.Count(n => n.Status == TrilogusNodeStatus.Proposed) ?? 0;
            var suffix = proposedCount > 0 ? $"-{proposedCount + 1}" : string.Empty;
            var tvTempId = $"T-TV-1{suffix}";
            var tsTempId = $"T-TS-1{suffix}";

            payload = new TrilogusPatchPayload
            {
                Role = "qa_ai",
                Message = $"{anchorAc.Id} に対する異常系・境界条件の根拠観点とテスト仕様を提案します。",
                AddNodes =
                [
                    new TrilogusPatchNode
                    {
                        TempId = tvTempId,
                        Kind = "test_viewpoint",
                        Title = $"データ未更新・通信断時の安全側フォールバック観点",
                        Description = $"議論「{topic}」を踏まえ、{anchorAc.Id} で最新データ取得不可時の誤案内を防止する。",
                        ViewpointTags = ["Exception", "Boundary"]
                    },
                    new TrilogusPatchNode
                    {
                        TempId = tsTempId,
                        Kind = "test_spec",
                        Title = "オフライン・データ未取得時に誤案内せず保留表示する",
                        Description = "キャッシュ期限切れまたは取得失敗時に推定表示を行わない。",
                        ViewpointTags = ["Exception"],
                        Bdd = new BddSpec
                        {
                            Given = "対象データの最新取得に失敗し有効なキャッシュが存在しない",
                            When = "利用者が対象画面を開いて案内結果を確認する",
                            Then = "誤った結果を推定表示せず「不明」と再取得導線を表示する"
                        }
                    }
                ],
                AddEdges =
                [
                    new TrilogusPatchEdge
                    {
                        Source = anchorAc.Id,
                        Target = tvTempId,
                        Relation = TrilogusRelations.Verifies
                    },
                    new TrilogusPatchEdge
                    {
                        Source = tvTempId,
                        Target = tsTempId,
                        Relation = TrilogusRelations.RefinesTest
                    }
                ]
            };
        }
        else
        {
            var topic = GetLatestPoTopic(workspace);
            payload = new TrilogusPatchPayload
            {
                Role = "dev_ai",
                Message = "新規プロジェクト向けの最小6レーン骨格を提案します。",
                AddNodes =
                [
                    new TrilogusPatchNode
                    {
                        TempId = "T-RAT-1",
                        Kind = "wish",
                        Title = topic,
                        Description = "初期の合意対象となる要望。",
                        Stakeholder = "利用者"
                    },
                    new TrilogusPatchNode
                    {
                        TempId = "T-JRN-1",
                        Kind = "journey_step",
                        Title = "対象機能を開いて結果を確認する",
                        Description = "利用者が主要タスクを迷わず完了する体験。"
                    },
                    new TrilogusPatchNode
                    {
                        TempId = "T-US-1",
                        Kind = "user_story",
                        Title = "必要な情報を即座に確認して判断する",
                        Description = "誤操作や再確認の手間を減らしたい。"
                    },
                    new TrilogusPatchNode
                    {
                        TempId = "T-AC-1",
                        Kind = "achievement_criterion",
                        Title = "正常時に期待結果を表示し判定不能時は安全側へ倒す",
                        Description = "条件を満たす場合は確定結果を表示し、未確定時は誤案内しない。"
                    },
                    new TrilogusPatchNode
                    {
                        TempId = "T-TV-1",
                        Kind = "test_viewpoint",
                        Title = "条件未確定・境界値でのフォールバック観点",
                        ViewpointTags = ["Boundary", "Exception"]
                    },
                    new TrilogusPatchNode
                    {
                        TempId = "T-TS-1",
                        Kind = "test_spec",
                        Title = "条件未確定時に誤案内せず保留表示する",
                        ViewpointTags = ["Exception"],
                        Bdd = new BddSpec
                        {
                            Given = "判定に必要な前提条件が未確定である",
                            When = "利用者が確認操作を実行する",
                            Then = "推定による誤案内を行わず未確定状態を表示する"
                        }
                    }
                ],
                AddEdges =
                [
                    new TrilogusPatchEdge { Source = "T-RAT-1", Target = "T-JRN-1", Relation = TrilogusRelations.Motivates },
                    new TrilogusPatchEdge { Source = "T-JRN-1", Target = "T-US-1", Relation = TrilogusRelations.FocusesOn },
                    new TrilogusPatchEdge { Source = "T-US-1", Target = "T-AC-1", Relation = TrilogusRelations.DerivesAc },
                    new TrilogusPatchEdge { Source = "T-AC-1", Target = "T-TV-1", Relation = TrilogusRelations.Verifies },
                    new TrilogusPatchEdge { Source = "T-TV-1", Target = "T-TS-1", Relation = TrilogusRelations.RefinesTest }
                ]
            };
        }

        return JsonSerializer.Serialize(payload, ReqPipelineJsonOptions.Indented);
    }

    private static string BuildGlossaryReply()
    {
        return "{\"newGlossaryTerms\":[],\"journeyInitialStates\":{}}";
    }

    private static TrilogusNode? FindAnchorAc(TrilogusWorkspaceDocument? workspace)
    {
        if (workspace is null)
        {
            return null;
        }

        return workspace.Nodes
            .LastOrDefault(n => n.Kind == TrilogusNodeKind.AchievementCriterion
                && n.Status == TrilogusNodeStatus.Accepted);
    }
}
