using Trilogus.Core.Bridge;
using Trilogus.Core.Domain;

namespace Trilogus.Core.Presets;

public sealed record TrilogusPreset(
    string Key,
    string Name,
    TrilogusWorkspaceDocument Workspace,
    GlossaryDraftPayload GlossaryDraft);

public static class BuiltInPresets
{
    public const string KeyGarbage = "garbage";
    public const string KeyCafe = "cafe";
    public const string KeyEmpty = "empty";

    public static IReadOnlyList<string> AvailableKeys { get; } = [KeyGarbage, KeyCafe, KeyEmpty];

    public static TrilogusPreset GetByKey(string key) => key?.ToLowerInvariant() switch
    {
        KeyGarbage => CreateGarbagePreset(),
        KeyCafe => CreateCafePreset(),
        KeyEmpty => CreateEmptyPreset(),
        _ => throw new ArgumentException($"未知のプリセットキーです: '{key}'", nameof(key))
    };

    public static TrilogusPreset CreateGarbagePreset()
    {
        var workspace = new TrilogusWorkspaceDocument
        {
            DocMeta = new TrilogusDocumentMeta
            {
                DocumentId = "DOC-GARBAGE-GUIDE-001",
                DocumentVersion = "0.1.0",
                SchemaVersion = "2.2",
                Title = "ゴミ出し案内アプリ"
            },
            RagSnippets =
            [
                "City_ops.md: 自治体ごとに収集曜日が異なる。祝日振替・年末年始（12/29〜1/7）は特別スケジュールで動く。",
                "Sodai_rule.md: 隔週回収・月2回回収の資源ゴミが存在する。誤案内による収集拒否は近隣トラブルになる。"
            ],
            Messages =
            [
                new TrilogusChatMessage
                {
                    Sender = "po",
                    Text = "ゴミ捨ての度に調べる必要がない状態にしたいんだよね。前日20時までに翌日のゴミの種類が分かるようにしたい。"
                },
                new TrilogusChatMessage
                {
                    Sender = "ai",
                    Text = "【キケロ (Dev)】\n前夜20時までに翌日のゴミ種類が分かる体験（JRN-001）と、自治体を間違えた際にフリーワード検索で再確定できる体験（JRN-002）に筋道を整えました。まずはこの2本柱で合意できそうです。\n\n【カトー (QA)】\n甘い前提は許しません。祝日振替の連鎖ズレ、年末年始（12/29〜1/7）の特別規則、そしてルール未定義時に推定せず「不明」と表示する防波堤まで TV・TS に刻んでおきました。\n\n【POへ】\nこの6レーンで納得いただけましたか？ まだ詰めたい例外があれば広場で議論を続け、良ければ右上の Export Bridge から ReqPipeline v2.3.1 へ引き渡しましょう。"
                }
            ],
            Nodes =
            [
                new TrilogusNode
                {
                    Id = "RAT-001",
                    Kind = TrilogusNodeKind.Wish,
                    Title = "ゴミ捨ての度に調べる必要がない状態にしたい",
                    Description = "日々のゴミ出し前に自治体ルールを調べ直す手間をなくし、前夜のうちに迷わず翌日のゴミ種類を把握・準備できる状態を実現する。",
                    Stakeholder = "住民（アプリ利用者）",
                    Status = TrilogusNodeStatus.Accepted
                },
                new TrilogusNode
                {
                    Id = "JRN-001",
                    Kind = TrilogusNodeKind.JourneyStep,
                    Title = "前夜に翌日のゴミ種類を確認して準備する",
                    Description = "前日20時までにアプリを開き、翌日のゴミ種類を確認してゴミ出しの準備を行う。",
                    Status = TrilogusNodeStatus.Accepted
                },
                new TrilogusNode
                {
                    Id = "JRN-002",
                    Kind = TrilogusNodeKind.JourneyStep,
                    Title = "自治体確認で「違う」を選び検索から再確定する",
                    Description = "確認画面で仮表示された自治体に対して「違う」を選択し、フリーワード検索から再確定または別自治体を検索する。",
                    Status = TrilogusNodeStatus.Accepted
                },
                new TrilogusNode
                {
                    Id = "US-001",
                    Kind = TrilogusNodeKind.UserStory,
                    Title = "前日20時までに翌日のゴミ種別をアプリで確認する",
                    Description = "隔週・月2回回収や年末年始も含めて迷わず準備したい。",
                    Status = TrilogusNodeStatus.Accepted
                },
                new TrilogusNode
                {
                    Id = "US-002",
                    Kind = TrilogusNodeKind.UserStory,
                    Title = "仮表示された自治体が違う場合にフリーワード検索で再確定する",
                    Description = "誤った自治体のカレンダーを見続けないようにしたい。",
                    Status = TrilogusNodeStatus.Accepted
                },
                new TrilogusNode
                {
                    Id = "AC-001",
                    Kind = TrilogusNodeKind.AchievementCriterion,
                    Title = "前日20時までの翌日ゴミ種類表示と判定不能時の「不明」表示",
                    Description = "前日20時までに翌日のゴミ種類が正確に表示され、判定不能時は「不明」と表示される。",
                    Status = TrilogusNodeStatus.Accepted
                },
                new TrilogusNode
                {
                    Id = "AC-002",
                    Kind = TrilogusNodeKind.AchievementCriterion,
                    Title = "自治体確認「違う」選択後のフリーワード検索による再確定・別自治体検索",
                    Description = "確認画面で「違う」選択後のフリーワード検索で、仮表示自治体名（プレースホルダー）から同一自治体を再確定、または該当なし時に別自治体を検索できる。",
                    Status = TrilogusNodeStatus.Accepted
                },
                new TrilogusNode
                {
                    Id = "TV-001",
                    Kind = TrilogusNodeKind.TestViewpoint,
                    Title = "祝日振替による収集日ズレの判定精度",
                    ViewpointTags = ["Boundary", "Exception"],
                    Status = TrilogusNodeStatus.Accepted
                },
                new TrilogusNode
                {
                    Id = "TV-002",
                    Kind = TrilogusNodeKind.TestViewpoint,
                    Title = "年末年始（12/29〜1/7）特別収集ルールと未定義時のフォールバック",
                    ViewpointTags = ["Boundary", "Exception"],
                    Status = TrilogusNodeStatus.Accepted
                },
                new TrilogusNode
                {
                    Id = "TV-003",
                    Kind = TrilogusNodeKind.TestViewpoint,
                    Title = "自治体確認「違う」選択後の再検索フロー",
                    ViewpointTags = ["Flow", "Boundary"],
                    Status = TrilogusNodeStatus.Accepted
                },
                new TrilogusNode
                {
                    Id = "TS-001",
                    Kind = TrilogusNodeKind.TestSpec,
                    Title = "祝日振替で収集日が2日以上ズレた場合のゴミ種別表示",
                    ViewpointTags = ["Boundary"],
                    Bdd = new BddSpec
                    {
                        Given = "祝日振替の連鎖で収集日が通常より2日以上後ろにずれている",
                        When = "前日20時にアプリを開く",
                        Then = "最終的な収集日に応じた正しいゴミ種別が表示される"
                    },
                    Status = TrilogusNodeStatus.Accepted
                },
                new TrilogusNode
                {
                    Id = "TS-002",
                    Kind = TrilogusNodeKind.TestSpec,
                    Title = "12/29〜1/7の年末年始特別収集ルール適用時の表示",
                    ViewpointTags = ["Boundary"],
                    Bdd = new BddSpec
                    {
                        Given = "対象日が12/29〜1/7の年末年始特別収集期間に該当する",
                        When = "前日20時にアプリを開く",
                        Then = "自治体の特別収集ルールに基づく正しいゴミ種別が表示される"
                    },
                    Status = TrilogusNodeStatus.Accepted
                },
                new TrilogusNode
                {
                    Id = "TS-003",
                    Kind = TrilogusNodeKind.TestSpec,
                    Title = "特別収集ルール未定義時の「不明」表示による誤案内防止",
                    ViewpointTags = ["Exception"],
                    Bdd = new BddSpec
                    {
                        Given = "対象日の収集ルールが自治体データに未定義または判定不能である",
                        When = "前日20時にアプリを開く",
                        Then = "誤った種別を推定せず「不明」と表示される"
                    },
                    Status = TrilogusNodeStatus.Accepted
                },
                new TrilogusNode
                {
                    Id = "TS-004",
                    Kind = TrilogusNodeKind.TestSpec,
                    Title = "「違う」選択後にプレースホルダーから再確定・別自治体検索できる",
                    ViewpointTags = ["Flow"],
                    Bdd = new BddSpec
                    {
                        Given = "自治体確認画面で仮表示された自治体に対し「違う」を選択した",
                        When = "フリーワード検索欄から自治体名を検索する",
                        Then = "同一自治体を再確定でき、該当なしの場合は別自治体を検索できる"
                    },
                    Status = TrilogusNodeStatus.Accepted
                }
            ],
            Edges =
            [
                new TrilogusEdge { Id = "E-1", Source = "RAT-001", Target = "JRN-001", Relation = TrilogusRelations.Motivates, Status = TrilogusNodeStatus.Accepted },
                new TrilogusEdge { Id = "E-2", Source = "RAT-001", Target = "JRN-002", Relation = TrilogusRelations.Motivates, Status = TrilogusNodeStatus.Accepted },
                new TrilogusEdge { Id = "E-3", Source = "JRN-001", Target = "US-001", Relation = TrilogusRelations.FocusesOn, Status = TrilogusNodeStatus.Accepted },
                new TrilogusEdge { Id = "E-4", Source = "JRN-002", Target = "US-002", Relation = TrilogusRelations.FocusesOn, Status = TrilogusNodeStatus.Accepted },
                new TrilogusEdge { Id = "E-5", Source = "US-001", Target = "AC-001", Relation = TrilogusRelations.DerivesAc, Status = TrilogusNodeStatus.Accepted },
                new TrilogusEdge { Id = "E-6", Source = "US-002", Target = "AC-002", Relation = TrilogusRelations.DerivesAc, Status = TrilogusNodeStatus.Accepted },
                new TrilogusEdge { Id = "E-7", Source = "AC-001", Target = "TV-001", Relation = TrilogusRelations.Verifies, Status = TrilogusNodeStatus.Accepted },
                new TrilogusEdge { Id = "E-8", Source = "AC-001", Target = "TV-002", Relation = TrilogusRelations.Verifies, Status = TrilogusNodeStatus.Accepted },
                new TrilogusEdge { Id = "E-9", Source = "AC-002", Target = "TV-003", Relation = TrilogusRelations.Verifies, Status = TrilogusNodeStatus.Accepted },
                new TrilogusEdge { Id = "E-10", Source = "TV-001", Target = "TS-001", Relation = TrilogusRelations.RefinesTest, Status = TrilogusNodeStatus.Accepted },
                new TrilogusEdge { Id = "E-11", Source = "TV-002", Target = "TS-002", Relation = TrilogusRelations.RefinesTest, Status = TrilogusNodeStatus.Accepted },
                new TrilogusEdge { Id = "E-12", Source = "TV-002", Target = "TS-003", Relation = TrilogusRelations.RefinesTest, Status = TrilogusNodeStatus.Accepted },
                new TrilogusEdge { Id = "E-13", Source = "TV-003", Target = "TS-004", Relation = TrilogusRelations.RefinesTest, Status = TrilogusNodeStatus.Accepted }
            ]
        };

        return new TrilogusPreset(KeyGarbage, "ゴミ出し案内アプリ", workspace, CreateGarbageGlossaryDraft());
    }

    public static GlossaryDraftPayload CreateGarbageGlossaryDraft() => new()
    {
        NewGlossaryTerms = CreateGarbageGlossaryTerms(),
        JourneyInitialStates = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal)
        {
            ["JRN-001"] = new(StringComparer.Ordinal)
            {
                ["TERM-LC-002"] = "Confirmed",
                ["TERM-SV-001"] = "Regular",
                ["TERM-LC-001"] = "Unknown"
            },
            ["JRN-002"] = new(StringComparer.Ordinal)
            {
                ["TERM-LC-002"] = "Tentative"
            }
        }
    };

    public static TrilogusPreset CreateCafePreset()
    {
        var workspace = new TrilogusWorkspaceDocument
        {
            DocMeta = new TrilogusDocumentMeta
            {
                DocumentId = "DOC-CAFE-ORDER-001",
                DocumentVersion = "0.1.0",
                SchemaVersion = "2.2",
                Title = "カフェのモバイルオーダー"
            },
            RagSnippets =
            [
                "POS_spec.md: 店舗のコーヒーマシンは1時間あたり最大60杯が処理上限。混雑時はモバイルオーダーを一時停止できる。",
                "Store_ops.md: 店頭受取棚は常温管理。完成から30分経過したドリンクは品質劣化のため廃棄ルール。"
            ],
            Messages =
            [
                new TrilogusChatMessage
                {
                    Sender = "system",
                    Text = "🏛️ Logus（対話の広場）に「カフェのモバイルオーダー」を開きました。議長（PO）として最初の要望をキケロとカトーへ投げかけてみましょう。"
                }
            ]
        };

        return new TrilogusPreset(KeyCafe, "カフェのモバイルオーダー", workspace, new GlossaryDraftPayload());
    }

    public static TrilogusPreset CreateEmptyPreset()
    {
        var workspace = new TrilogusWorkspaceDocument
        {
            DocMeta = new TrilogusDocumentMeta
            {
                DocumentId = "DOC-NEW-PROJECT-001",
                DocumentVersion = "0.1.0",
                SchemaVersion = "2.2",
                Title = "新規プロジェクト"
            },
            Messages =
            [
                new TrilogusChatMessage
                {
                    Sender = "system",
                    Text = "🏛️ Logus（対話の広場）を新規に開きました。法典（RAG）に前提を入れ、議長（PO）から要望を話しかけてみてください。"
                }
            ]
        };

        return new TrilogusPreset(KeyEmpty, "新規プロジェクト", workspace, new GlossaryDraftPayload());
    }

    public static KnowledgeGraphDocument CreateSampleBaseReqPipelineDocument() => new()
    {
        SchemaVersion = "2.2",
        DocumentId = "DOC-GARBAGE-GUIDE-001",
        DocumentVersion = "0.1.0",
        Title = "ゴミ出し案内アプリ",
        Description = "ReqPipeline 側で AC-001 の仕様化が進行中のベースドキュメント（往復E2E検証用）。",
        Language = "ja",
        Rationales =
        [
            new RationaleNode
            {
                Id = "RAT-001",
                Title = "ゴミ捨ての度に調べる必要がない状態にしたい",
                Description = "WDD RAT-001 由来。",
                Stakeholder = "住民（アプリ利用者）"
            }
        ],
        Glossary = CreateGarbageGlossaryTerms(),
        BehaviorCatalog =
        [
            new BehaviorDefinition
            {
                Id = "BEH-001",
                Name = "DisplayUnknownFallback",
                Description = "判定不能時に不明表示を行う（ReqPipeline所有・温存確認用）"
            }
        ],
        Requirements =
        [
            new CanonicalRequirementNode
            {
                Id = "REQ-001",
                NodeKind = ReqPipelineNodeKinds.Composite,
                Title = "翌日ゴミ収集案内機能（ReqPipeline所有・温存確認用）",
                ChildIds = ["REQ-001-1"]
            },
            new CanonicalRequirementNode
            {
                Id = "REQ-001-1",
                NodeKind = ReqPipelineNodeKinds.Atomic,
                ParentId = "REQ-001",
                EarsPattern = "StateDriven",
                Title = "ルール未定義時は不明と表示する（ReqPipeline所有・温存確認用）"
            }
        ],
        EscapeRecords = [],
        Journeys =
        [
            new UserJourney
            {
                Id = "JRN-001",
                Title = "前夜に翌日のゴミ種類を確認して準備する",
                Description = "前日20時までにアプリを開き翌日のゴミ種類を確認する。",
                InitialStates = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["TERM-LC-002"] = "Confirmed",
                    ["TERM-SV-001"] = "Regular",
                    ["TERM-LC-001"] = "Unknown"
                },
                Steps =
                [
                    new JourneyStep
                    {
                        StepNumber = 1,
                        EventId = "TERM-EVT-001",
                        RequirementId = "REQ-001-1",
                        Note = "ReqPipeline所有ステップ・温存確認用"
                    }
                ]
            },
            new UserJourney
            {
                Id = "JRN-002",
                Title = "自治体確認で「違う」を選び検索から再確定する",
                Description = "確認画面で「違う」を選択し検索から再確定する。",
                InitialStates = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["TERM-LC-002"] = "Tentative"
                },
                Steps = []
            }
        ],
        AchievementCriteria =
        [
            new AchievementCriterion
            {
                Id = "AC-001",
                RationaleId = "RAT-001",
                Title = "前日20時までの翌日ゴミ種類表示と判定不能時の「不明」表示",
                Description = "初回インポート時の説明。",
                LinkedCompositeIds = ["REQ-001"],
                LinkedJourneyIds = ["JRN-001"],
                ViewpointTags = ["Boundary", "Exception"],
                ManualVerificationNote = "ReqPipeline側で追記した手動検証メモ（温存確認用）"
            },
            new AchievementCriterion
            {
                Id = "AC-002",
                RationaleId = "RAT-001",
                Title = "自治体確認「違う」選択後のフリーワード検索による再確定・別自治体検索",
                Description = "初回インポート時の説明。",
                LinkedCompositeIds = [],
                LinkedJourneyIds = ["JRN-002"],
                ViewpointTags = ["Flow", "Boundary"]
            }
        ]
    };

    private static List<ApprovedGlossaryTerm> CreateGarbageGlossaryTerms() =>
    [
        new ApprovedGlossaryTerm
        {
            Id = "TERM-SYS-001",
            CanonicalName = "GarbageGuideApp",
            DisplayName = "ゴミ出し案内アプリ",
            ConceptType = ReqPipelineConceptTypes.System,
            Description = "登録済み自治体の収集スケジュールに基づき、翌日のゴミ種類を案内し自治体選択を管理するアプリケーション。",
            Aliases = [],
            LogicalType = new GlossaryLogicalType { Kind = ReqPipelineLogicalTypeKinds.None, AllowedValues = [] }
        },
        new ApprovedGlossaryTerm
        {
            Id = "TERM-LC-001",
            CanonicalName = "CollectionDisplayState",
            DisplayName = "収集表示状態",
            ConceptType = ReqPipelineConceptTypes.LifecycleState,
            Description = "翌日のゴミ収集案内の画面表示状態（FSM主役状態）。初期状態は Index 0 の Unknown（不明）とし、判定不能時は誤案内防止のため Unknown を維持する。",
            Aliases = [],
            LogicalType = new GlossaryLogicalType
            {
                Kind = ReqPipelineLogicalTypeKinds.Enum,
                AllowedValues = ["Unknown", "Resolved", "NoCollection"],
                ValueLabels = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["Unknown"] = "不明表示",
                    ["Resolved"] = "収集品目確定表示",
                    ["NoCollection"] = "収集なし表示"
                }
            }
        },
        new ApprovedGlossaryTerm
        {
            Id = "TERM-LC-002",
            CanonicalName = "MunicipalitySelectionState",
            DisplayName = "自治体選択状態",
            ConceptType = ReqPipelineConceptTypes.LifecycleState,
            Description = "利用者の対象自治体の確定状態（FSM主役状態）。初期状態は Unconfirmed。AC-001（収集案内）と AC-002（自治体再検索）の共有状態。",
            Aliases = [],
            LogicalType = new GlossaryLogicalType
            {
                Kind = ReqPipelineLogicalTypeKinds.Enum,
                AllowedValues = ["Unconfirmed", "Tentative", "Confirmed"],
                ValueLabels = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["Unconfirmed"] = "未確定",
                    ["Tentative"] = "仮表示",
                    ["Confirmed"] = "確定済み"
                }
            }
        },
        new ApprovedGlossaryTerm
        {
            Id = "TERM-SV-001",
            CanonicalName = "ScheduleRuleState",
            DisplayName = "収集スケジュール規則状態",
            ConceptType = ReqPipelineConceptTypes.StateVariable,
            Description = "事前条件（ガード）として参照する収集カレンダー規則区分（通常・隔週/月2回、祝日振替、年末年始 12/29〜1/7、未定義）。",
            Aliases = [],
            LogicalType = new GlossaryLogicalType
            {
                Kind = ReqPipelineLogicalTypeKinds.Enum,
                AllowedValues = ["Regular", "HolidayShift", "YearEndNewYear", "Undefined"],
                ValueLabels = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["Regular"] = "通常収集",
                    ["HolidayShift"] = "祝日振替",
                    ["YearEndNewYear"] = "年末年始（12/29〜1/7）",
                    ["Undefined"] = "未定義"
                }
            }
        },
        new ApprovedGlossaryTerm
        {
            Id = "TERM-EVT-001",
            CanonicalName = "AppOpened",
            DisplayName = "アプリ起動",
            ConceptType = ReqPipelineConceptTypes.Event,
            Description = "利用者がゴミ出し案内アプリを起動または前面表示したイベント（AC-001 / TS-001..003 When句由来）。",
            Aliases = [],
            LogicalType = new GlossaryLogicalType { Kind = ReqPipelineLogicalTypeKinds.None, AllowedValues = [] }
        },
        new ApprovedGlossaryTerm
        {
            Id = "TERM-EVT-002",
            CanonicalName = "MunicipalityRejected",
            DisplayName = "自治体確認で「違う」選択",
            ConceptType = ReqPipelineConceptTypes.Event,
            Description = "自治体確認画面で仮表示された自治体に対し、利用者が「違う」を選択したイベント（AC-002 / TS-004 由来）。",
            Aliases = [],
            LogicalType = new GlossaryLogicalType { Kind = ReqPipelineLogicalTypeKinds.None, AllowedValues = [] }
        },
        new ApprovedGlossaryTerm
        {
            Id = "TERM-EVT-003",
            CanonicalName = "MunicipalitySearched",
            DisplayName = "自治体フリーワード検索実行",
            ConceptType = ReqPipelineConceptTypes.Event,
            Description = "利用者がフリーワード検索欄から自治体名を入力・検索したイベント（AC-002 / TS-004 When句由来）。",
            Aliases = [],
            LogicalType = new GlossaryLogicalType { Kind = ReqPipelineLogicalTypeKinds.None, AllowedValues = [] }
        }
    ];
}
