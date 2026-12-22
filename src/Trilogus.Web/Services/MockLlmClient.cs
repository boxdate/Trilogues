using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Trilogus.Core.Bridge;
using Trilogus.Core.Domain;
using Trilogus.Core.Presets;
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
            ForumPromptMode.Glossary => BuildGlossaryReply(request.WorkspaceContext, request.BaseDocumentContext),
            _ => BuildBothReply(request.WorkspaceContext)
        };

        sw.Stop();
        var inputChars = (request.SystemPrompt?.Length ?? 0) + (request.Prompt?.Length ?? 0);
        var estimatedPromptTokens = Math.Max(1, (int)Math.Ceiling(inputChars / 2.0));
        var estimatedOutputTokens = Math.Max(1, (int)Math.Ceiling(content.Length / 2.0));
        return new LlmChatResponse(
            content,
            Model: "mock-trilogus",
            Elapsed: sw.Elapsed,
            PromptTokens: estimatedPromptTokens,
            OutputTokens: estimatedOutputTokens,
            DoneReason: "stop");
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

    private static string BuildGlossaryReply(
        TrilogusWorkspaceDocument? workspace,
        KnowledgeGraphDocument? baseDocument)
    {
        if (workspace is null)
        {
            return JsonSerializer.Serialize(new GlossaryDraftPayload(), ReqPipelineJsonOptions.Indented);
        }

        var acceptedNodes = workspace.Nodes
            .Where(n => n.Status == TrilogusNodeStatus.Accepted)
            .ToList();
        var acceptedJourneys = acceptedNodes
            .Where(n => n.Kind == TrilogusNodeKind.JourneyStep)
            .ToList();
        var acceptedAcs = acceptedNodes
            .Where(n => n.Kind == TrilogusNodeKind.AchievementCriterion)
            .ToList();

        // Round-trip mode: preserve existing glossary (do not duplicate), return only missing delta.
        if (baseDocument is not null)
        {
            var existingTermIds = new HashSet<string>(
                baseDocument.Glossary.Select(g => g.Id),
                StringComparer.Ordinal);
            var existingCanonicalNames = new HashSet<string>(
                baseDocument.Glossary.Select(g => g.CanonicalName),
                StringComparer.Ordinal);
            var existingJourneyIds = new HashSet<string>(
                baseDocument.Journeys.Select(j => j.Id),
                StringComparer.Ordinal);
            var existingAcIds = new HashSet<string>(
                baseDocument.AchievementCriteria.Select(a => a.Id),
                StringComparer.Ordinal);

            var delta = new GlossaryDraftPayload();

            var newAcs = acceptedAcs.Where(ac => !existingAcIds.Contains(ac.Id)).ToList();
            if (newAcs.Count > 0)
            {
                var nextEvtNum = baseDocument.Glossary.Count(g =>
                    string.Equals(g.ConceptType, ReqPipelineConceptTypes.Event, StringComparison.Ordinal)) + 1;
                foreach (var ac in newAcs)
                {
                    var evtId = $"TERM-EVT-{nextEvtNum.ToString("D3", CultureInfo.InvariantCulture)}";
                    var canonical = $"AcTrigger{nextEvtNum.ToString(CultureInfo.InvariantCulture)}";
                    while (existingTermIds.Contains(evtId) || existingCanonicalNames.Contains(canonical))
                    {
                        nextEvtNum++;
                        evtId = $"TERM-EVT-{nextEvtNum.ToString("D3", CultureInfo.InvariantCulture)}";
                        canonical = $"AcTrigger{nextEvtNum.ToString(CultureInfo.InvariantCulture)}";
                    }

                    existingTermIds.Add(evtId);
                    existingCanonicalNames.Add(canonical);
                    delta.NewGlossaryTerms.Add(new ApprovedGlossaryTerm
                    {
                        Id = evtId,
                        CanonicalName = canonical,
                        DisplayName = $"{ac.Id} 実行トリガー",
                        ConceptType = ReqPipelineConceptTypes.Event,
                        Description = $"{ac.Id}（{ac.Title}）の操作トリガー。",
                        Aliases = [],
                        LogicalType = new GlossaryLogicalType { Kind = ReqPipelineLogicalTypeKinds.None, AllowedValues = [] }
                    });
                    nextEvtNum++;
                }
            }

            var primaryLc = baseDocument.Glossary.FirstOrDefault(g =>
                string.Equals(g.ConceptType, ReqPipelineConceptTypes.LifecycleState, StringComparison.Ordinal)
                && g.LogicalType.AllowedValues.Count > 0);

            foreach (var jrn in acceptedJourneys)
            {
                if (!existingJourneyIds.Contains(jrn.Id) && primaryLc is not null)
                {
                    delta.JourneyInitialStates[jrn.Id] = new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        [primaryLc.Id] = primaryLc.LogicalType.AllowedValues[0]
                    };
                }
            }

            return JsonSerializer.Serialize(delta, ReqPipelineJsonOptions.Indented);
        }

        // Initial export mode: if garbage preset document, return full garbage glossary draft.
        if (string.Equals(workspace.DocMeta.DocumentId, "DOC-GARBAGE-GUIDE-001", StringComparison.Ordinal)
            && acceptedJourneys.Any(j => string.Equals(j.Id, "JRN-001", StringComparison.Ordinal)))
        {
            var garbageDraft = BuiltInPresets.CreateGarbagePreset().GlossaryDraft;
            return JsonSerializer.Serialize(garbageDraft, ReqPipelineJsonOptions.Indented);
        }

        if (acceptedAcs.Count == 0 && acceptedJourneys.Count == 0)
        {
            return JsonSerializer.Serialize(new GlossaryDraftPayload(), ReqPipelineJsonOptions.Indented);
        }

        var draft = new GlossaryDraftPayload();
        var sysDisplayName = string.IsNullOrWhiteSpace(workspace.DocMeta.Title)
            ? "対象システム"
            : workspace.DocMeta.Title.Trim();

        draft.NewGlossaryTerms.Add(new ApprovedGlossaryTerm
        {
            Id = "TERM-SYS-001",
            CanonicalName = "TargetSystem",
            DisplayName = sysDisplayName,
            ConceptType = ReqPipelineConceptTypes.System,
            Description = $"{sysDisplayName} の対象システム。",
            Aliases = [],
            LogicalType = new GlossaryLogicalType { Kind = ReqPipelineLogicalTypeKinds.None, AllowedValues = [] }
        });

        draft.NewGlossaryTerms.Add(new ApprovedGlossaryTerm
        {
            Id = "TERM-LC-001",
            CanonicalName = "WorkflowState",
            DisplayName = "処理状態",
            ConceptType = ReqPipelineConceptTypes.LifecycleState,
            Description = "イベントを受けて遷移する主役状態（Index 0 = Idle を初期状態とする）。",
            Aliases = [],
            LogicalType = new GlossaryLogicalType
            {
                Kind = ReqPipelineLogicalTypeKinds.Enum,
                AllowedValues = ["Idle", "InProgress", "Completed"],
                ValueLabels = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["Idle"] = "待機中",
                    ["InProgress"] = "処理中",
                    ["Completed"] = "完了"
                }
            }
        });

        draft.NewGlossaryTerms.Add(new ApprovedGlossaryTerm
        {
            Id = "TERM-SV-001",
            CanonicalName = "PreconditionState",
            DisplayName = "前提条件状態",
            ConceptType = ReqPipelineConceptTypes.StateVariable,
            Description = "事前条件（ガード）として参照する外部条件。",
            Aliases = [],
            LogicalType = new GlossaryLogicalType
            {
                Kind = ReqPipelineLogicalTypeKinds.Enum,
                AllowedValues = ["Normal", "Fallback"],
                ValueLabels = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["Normal"] = "通常",
                    ["Fallback"] = "フォールバック"
                }
            }
        });

        var evtIndex = 1;
        foreach (var ac in acceptedAcs)
        {
            draft.NewGlossaryTerms.Add(new ApprovedGlossaryTerm
            {
                Id = $"TERM-EVT-{evtIndex.ToString("D3", CultureInfo.InvariantCulture)}",
                CanonicalName = $"UserAction{evtIndex.ToString(CultureInfo.InvariantCulture)}",
                DisplayName = $"{ac.Id} 操作イベント",
                ConceptType = ReqPipelineConceptTypes.Event,
                Description = $"{ac.Id}（{ac.Title}）に対応する操作トリガー。",
                Aliases = [],
                LogicalType = new GlossaryLogicalType { Kind = ReqPipelineLogicalTypeKinds.None, AllowedValues = [] }
            });
            evtIndex++;
        }

        foreach (var jrn in acceptedJourneys)
        {
            draft.JourneyInitialStates[jrn.Id] = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["TERM-LC-001"] = "Idle",
                ["TERM-SV-001"] = "Normal"
            };
        }

        return JsonSerializer.Serialize(draft, ReqPipelineJsonOptions.Indented);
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
