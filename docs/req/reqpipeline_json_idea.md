## 1. WDD → ReqPipeline v2.3.1 最小インポート契約（AC 止め ＋ Glossary スケルトン）

### 1.1 JSON シリアライズ規約（`ReqPipeline.Core` 準拠）
- **命名規則**: `camelCase`（読み込み時は `PropertyNameCaseInsensitive = true` だが、出力は `camelCase` に統一）
- **Enum 表現**: 文字列（`JsonStringEnumConverter`、PascalCase / 大文字定数そのまま。例: `"StateVariable"`, `"Enum"`, `"EQ"`, `"IMMEDIATE"`）
- **Null 扱い**: `DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull`（任意フィールドは省略可）
- **ポリモーフィズム**: なし（`$type` 不要。要求の種別は `CanonicalRequirementNode.nodeKind` で `"Composite"` / `"Atomic"` を判別）
- **インポート経路**: Web UI (`MainLayout.razor` → `WorkspaceStateService.TryImportJson`) も Core (`KnowledgeGraphDocument.FromJson`) を直接呼び出す。

---

### 1.2 「AC 止め」で Linter Error 0 件にする最重要境界ルール

> **結論: WDD 側では `requirements: []`（`CompositeReq` を出力しない）とし、`achievementCriteria[].linkedCompositeIds` は `[]` にする。**

- **理由（`LINT-004` の制約）**: `GraphLinter.ValidateNodeStructure` は、子要求を 1 件も持たない `Composite` 要求に対して **無条件で Error (`LINT-004`: `Composite requirement '...' must have at least one child requirement.`)** を出す。
- 一方、`requirements: []` かつ `linkedCompositeIds: []` とすると、Error は **0 件** になり、代わりに **`AC-WARN-001`（Warning: `Unrealized AC: '...' has no linked Composite Requirement.`）** が出る。これは ReqPipeline 側で「これから `CompositeReq` / `AtomicReq` に仕様化していく ToDo」として意図された設計である。
- **補足（もし将来 WDD 側から `CompositeReq` をどうしても出したい場合）**: Error 0 件を維持するには、各 `Composite` に最低 1 件の子 `Atomic` 要求をぶら下げ、さらにその `Atomic` に対して `behavior` または `status: "PENDING"` の `FreeTextEscapeRecord` を紐づける必要がある（`LINT-004` 回避。ただし `LINT-007` Warning が増え、かつ「`AtomicReq` / `Behavior` は ReqPipeline 側の責務」という境界を越えるため、**AC 止めでは `requirements: []` を推奨**）。
- **Tips（AC 間の共有状態変数の先行可視化）**: `journeys[].initialStates` に `TermId -> 初期値` を入れておくと、`AcTraceabilityAnalyzer` が `linkedJourneyIds` 経由で参照語彙を収集するため、**`requirements: []` のインポート直後でも AC 間の横展開影響（Lateral Impact）が自動検出される**。

---

### 1.3 ルートスキーマ（`KnowledgeGraphDocument`）

| キー | 型 | 必須 | 値・規約 |
| --- | --- | --- | --- |
| `schemaVersion` | `string` | 推奨 | `"2.2"`（`CurrentSchemaVersion`。受理可能: `"2.0"`, `"2.1"`, `"2.2"`, `"2.3"`。範囲外は `JsonException`） |
| `documentId` | `string` | 推奨 | 安定 ID（例: `"DOC-GARBAGE-GUIDE-001"`）。エクスポート時のファイル名 `{documentId.ToLower()}.v2.json` に使用 |
| `documentVersion` | `string?` | 任意 | **先頭に `v` を付けない** SemVer 文字列推奨（例: `"0.1.0"`）。Web UI の Diff 画面が自動で `v{documentVersion}` を付与するため |
| `title` | `string` | 必須 | ドキュメント名 |
| `description` | `string?` | 任意 | 概要説明 |
| `language` | `string` | 必須 | `"ja"` または `"en"`（未指定時、`schemaVersion` が `"2.2"` / `"2.3"` だと `"en"` にフォールバックするため必ず `"ja"` を明示） |
| `rationales` | `RationaleNode[]` | 必須 | WDD の Wish 群（1 件以上） |
| `glossary` | `ApprovedGlossaryTerm[]` | 必須 | AC に登場するコア語彙スケルトン |
| `behaviorCatalog` | `BehaviorDefinition[]` | 任意 | WDD 側は `[]`（ReqPipeline 側の責務） |
| `requirements` | `CanonicalRequirementNode[]` | 任意 | WDD 側は `[]`（AC 止め・`LINT-004` 回避） |
| `escapeRecords` | `FreeTextEscapeRecord[]` | 任意 | WDD 側は `[]` |
| `journeys` | `UserJourney[]` | 任意 | AC に対応するジャーニー枠（`steps: []` 可） |
| `achievementCriteria` | `AchievementCriterion[]` | 必須 | WDD で確定した AC 群 |

---

### 1.4 各セクションのキー・型・enum・ID 規約

#### 1) `rationales[]`（`RationaleNode` — WDD の Wish）
| キー | 型 | 必須 | 備考 |
| --- | --- | --- | --- |
| `id` | `string` | 必須 | 規約: `RAT-001`, `RAT-002` ...（`AC.rationaleId` から参照。欠落・不一致は `AC-ERR-001` Error） |
| `title` | `string` | 必須 | Wish の短い表現 |
| `description` | `string` | 必須 | 背景・WDD 側の元 ID（例: `WDD WISH-001 由来`）を記載可 |
| `stakeholder` | `string?` | 任意 | ステークホルダー名 |

#### 2) `glossary[]`（`ApprovedGlossaryTerm`）
| キー | 型 | 必須 | 備考 |
| --- | --- | --- | --- |
| `id` | `string` | 必須 | 規約: `TERM-SYS-001` / `TERM-ACT-001` / `TERM-OBJ-001` / `TERM-ATTR-001` / `TERM-EVT-001` / `TERM-SV-001` / `TERM-LC-001` |
| `canonicalName` | `string` | 必須 | **ASCII 識別子 `^[A-Za-z][A-Za-z0-9_]*$` かつドキュメント内で一意**（違反は `LINT-009` Error） |
| `displayName` | `string` | 推奨 | 日本語表示名（未指定時は `canonicalName` にフォールバック） |
| `conceptType` | `enum` | 必須 | `"System"` \| `"Actor"` \| `"DomainObject"` \| `"Attribute"` \| `"Event"` \| `"StateVariable"` \| `"LifecycleState"` |
| `namespace` | `string?` | 任意 | 名前空間 |
| `description` | `string` | 推奨 | 用語の定義 |
| `aliases` | `string[]` | 任意 | 別名一覧（空配列 `[]` 可） |
| `unit` | `string?` | 任意 | 単位 |
| `abstractionNote` | `string?` | 任意 | 連続値→離散状態の抽象化メモ |
| `deprecatedLabels` | `string[]` | 任意 | 非推奨表記（指定文字列が他の `displayName`/`aliases`/`Title`/`Description` に含まれると `LINT-011` Error になるため注意） |
| `logicalType` | `object` | 必須 | 下記参照 |

- `logicalType` (`LogicalTypeDefinition`):
  - `kind`: `"None"` \| `"Boolean"` \| `"Enum"`（`System` / `Event` / `DomainObject` / `Actor` は `"None"`、`StateVariable` / `LifecycleState` は `"Enum"` または `"Boolean"`）
  - `allowedValues`: `string[]`（`kind == "Enum"` の場合、各要素は **`^[A-Za-z][A-Za-z0-9_]*$` かつ語彙内で一意**。違反は `LINT-009` Error）
  - `valueLabels`: `Record<string, string>`（任意。日本語ラベルマップ。**キーは必ず `allowedValues` に含まれる値（`Boolean` なら `"true"`/`"false"`）のみ**。不正キーは `LINT-010` Error）

#### 3) `journeys[]`（`UserJourney` — ジャーニー枠）
| キー | 型 | 必須 | 備考 |
| --- | --- | --- | --- |
| `id` | `string` | 必須 | 規約: `JRN-001`, `JRN-002` ...（`AC.linkedJourneyIds` から参照） |
| `title` | `string` | 必須 | ジャーニー名 |
| `description` | `string?` | 任意 | シナリオ概要 |
| `initialStates` | `Record<string, string>` | 任意 | `{ "TERM-SV-xxx": "AllowedValue" }`。空 `{}` も可だが、共有状態変数を入れておくと AC 間の横展開影響が即座に可視化される |
| `steps` | `JourneyStep[]` | 任意 | WDD 側は `[]`（`AtomicReq` 未作成のため）。`JourneySimulator` も `steps: []` で正常動作 |

#### 4) `achievementCriteria[]`（`AchievementCriterion`）
| キー | 型 | 必須 | 備考 |
| --- | --- | --- | --- |
| `id` | `string` | 必須 | 規約: `AC-001`, `AC-002` ...（空・重複は `AC-ERR-004` Error） |
| `rationaleId` | `string` | 必須 | `rationales[].id` への参照（空・未定義は `AC-ERR-001` Error） |
| `title` | `string` | 必須 | 空文字は `AC-ERR-004` Error |
| `description` | `string` | 推奨 | AC の具体的な達成条件・境界条件・例外条件 |
| `linkedCompositeIds` | `string[]` | 必須 | WDD 側は `[]`（空で `AC-WARN-001` Warning となる。存在しない ID や非 Composite を指すと `AC-ERR-002` Error） |
| `linkedJourneyIds` | `string[]` | 必須 | 対応する `journeys[].id` の配列（未定義 ID は `AC-ERR-003` Error。空かつ `manualVerificationNote` も空だと `AC-WARN-002` Warning） |
| `viewpointTags` | `string[]` | 任意 | 観点タグ（自由文字列配列。例: `["Boundary", "Exception"]`, `["Flow", "Boundary"]`） |
| `manualVerificationNote` | `string?` | 任意 | 手動検証メモ |

#### 5) `requirements[]`（`CanonicalRequirementNode` — ReqPipeline 側で追記する領域）
- WDD インポート時は `[]`。
- ReqPipeline 側で仕様化を進める際は、`nodeKind: "Composite"`（`REQ-001`）と子 `nodeKind: "Atomic"`（`REQ-001-1`）を作成し、`AC.linkedCompositeIds` に `REQ-001` を紐づける。
- 参考 enum:
  - `nodeKind`: `"Composite"` \| `"Atomic"`
  - `earsPattern`: `"Ubiquitous"` \| `"EventDriven"` \| `"StateDriven"` \| `"UnwantedBehavior"` \| `"OptionalFeature"`
  - `preconditions[].operator`: `"EQ"` \| `"NEQ"` \| `"IN"`
  - `behavior.timing`: `"UNSPECIFIED"` \| `"IMMEDIATE"` \| `"EVENTUAL"`

---

### 1.5 WDD 側で必ず守るルール（チェックリスト）
1. **`schemaVersion` は `"2.2"`（または `"2.3"`）** を固定出力する。
2. **`language` は必ず `"ja"` を明示**する（省略すると `"en"` になる）。
3. **`documentVersion` は `"v"` を付けない**（例: `"0.1.0"`）。
4. **ID の安定性と規約**: `RAT-###`, `TERM-{SYS|SV|LC|EVT|OBJ|ACT|ATTR}-###`, `JRN-###`, `AC-###` を再エクスポート時にも変えない（Diff 追跡のため）。
5. **Glossary の ASCII シンボル規約 (`LINT-009`)**: `canonicalName` と `Enum` の `allowedValues` はすべて `^[A-Za-z][A-Za-z0-9_]*$`、かつ `canonicalName` はドキュメント全体で一意、`allowedValues` は語彙内で一意。
6. **`valueLabels` 整合性 (`LINT-010`)**: `valueLabels` のキーは `allowedValues` に含まれる値のみ。
7. **参照整合性 (`AC-ERR-001` / `AC-ERR-003`)**: `AC.rationaleId` は `rationales[].id` に、`AC.linkedJourneyIds` は `journeys[].id` に必ず存在すること。
8. **`requirements` は `[]` で止める (`LINT-004` 回避)**。

---

### 1.6 実測した検証結果（ゴミ出しアプリ版 JSON）

`ReqPipeline.Core`（.NET 10）で直接検証した結果：
- **`KnowledgeGraphDocument.FromJson`**: 例外なく読み込み成功（`IsJapanese = True`、`ToJson() → FromJson()` ラウンドトリップも一致）
- **`GraphLinter.Lint`**: **Error = 0 件 / Warning = 9 件**
  - `[Warning] LINT-013` × 7 件（仕様化待ちの未使用 Glossary 語彙）:
    - `TERM-SYS-001` (`GarbageGuideApp`)
    - `TERM-SV-001` (`CollectionDisplayState`)
    - `TERM-SV-002` (`ScheduleRuleState`)
    - `TERM-SV-003` (`MunicipalitySelectionState`)
    - `TERM-EVT-001` (`AppOpened`)
    - `TERM-EVT-002` (`MunicipalityRejected`)
    - `TERM-EVT-003` (`MunicipalitySearched`)
  - `[Warning] AC-WARN-001` × 2 件（仕様化待ちの未実現 AC）:
    - `AC-001`: `Unrealized AC: 'AC-001' has no linked Composite Requirement.`
    - `AC-002`: `Unrealized AC: 'AC-002' has no linked Composite Requirement.`
- **`AcTraceabilityAnalyzer.AnalyzeAll`**: `JRN-001` / `JRN-002` の `initialStates` 経由で、**`AC-001` ↔ `AC-002` の横展開影響（共有語彙: `MunicipalitySelectionState`）が 1 件ずつ自動検出**。
- **`JourneySimulator.Simulate`**: `JRN-001` / `JRN-002` ともに `Steps = 0`, `IsAllPassed = True` で例外なし。
- **`KnowledgeGraphViewModelBuilder.Build`**: `Nodes = 5, Edges = 3` で例外なし。

---

## 2. 検証済みの実 JSON 全文（ゴミ出しアプリ版）

```json
{
  "schemaVersion": "2.2",
  "documentId": "DOC-GARBAGE-GUIDE-001",
  "documentVersion": "0.1.0",
  "title": "ゴミ出し案内アプリ",
  "description": "WDD（Why Driven Development）から引き継いだゴミ出し案内アプリの初期仕様スケルトン（AC 止め＋Glossary スケルトン）。",
  "language": "ja",
  "rationales": [
    {
      "id": "RAT-001",
      "title": "ゴミ捨ての度に調べる必要がない状態にしたい",
      "description": "WDD WISH-001 由来。日々のゴミ出し前に自治体ルールやカレンダーを毎回調べ直す手間をなくし、前夜のうちに迷わず翌日のゴミ種類を把握・準備できる状態を実現する。",
      "stakeholder": "住民（アプリ利用者）"
    }
  ],
  "glossary": [
    {
      "id": "TERM-SYS-001",
      "canonicalName": "GarbageGuideApp",
      "displayName": "ゴミ出し案内アプリ",
      "conceptType": "System",
      "description": "登録済み自治体の収集スケジュールに基づき、翌日のゴミ種類を案内し自治体選択を管理するアプリケーション。",
      "aliases": [],
      "logicalType": {
        "kind": "None",
        "allowedValues": []
      }
    },
    {
      "id": "TERM-SV-001",
      "canonicalName": "CollectionDisplayState",
      "displayName": "収集表示状態",
      "conceptType": "StateVariable",
      "description": "翌日のゴミ収集案内の画面表示状態。判定不能時は誤案内防止のため Unknown（不明）とする。",
      "aliases": [],
      "logicalType": {
        "kind": "Enum",
        "allowedValues": [
          "Resolved",
          "NoCollection",
          "Unknown"
        ],
        "valueLabels": {
          "Resolved": "収集品目確定表示",
          "NoCollection": "収集なし表示",
          "Unknown": "不明表示"
        }
      }
    },
    {
      "id": "TERM-SV-002",
      "canonicalName": "ScheduleRuleState",
      "displayName": "収集スケジュール規則状態",
      "conceptType": "StateVariable",
      "description": "対象日に適用される収集カレンダー規則の区分（通常・隔週/月2回、祝日振替、年末年始 12/29〜1/7、未定義）。",
      "aliases": [],
      "logicalType": {
        "kind": "Enum",
        "allowedValues": [
          "Regular",
          "HolidayShift",
          "YearEndNewYear",
          "Undefined"
        ],
        "valueLabels": {
          "Regular": "通常収集",
          "HolidayShift": "祝日振替",
          "YearEndNewYear": "年末年始（12/29〜1/7）",
          "Undefined": "未定義"
        }
      }
    },
    {
      "id": "TERM-SV-003",
      "canonicalName": "MunicipalitySelectionState",
      "displayName": "自治体選択状態",
      "conceptType": "StateVariable",
      "description": "利用者の対象自治体の確定状態。AC-001（収集案内）と AC-002（自治体再検索）の共有状態変数候補。",
      "aliases": [],
      "logicalType": {
        "kind": "Enum",
        "allowedValues": [
          "Unconfirmed",
          "Tentative",
          "Confirmed"
        ],
        "valueLabels": {
          "Unconfirmed": "未確定",
          "Tentative": "仮表示",
          "Confirmed": "確定済み"
        }
      }
    },
    {
      "id": "TERM-EVT-001",
      "canonicalName": "AppOpened",
      "displayName": "アプリ起動",
      "conceptType": "Event",
      "description": "利用者がゴミ出し案内アプリを起動または前面表示したイベント。",
      "aliases": [],
      "logicalType": {
        "kind": "None",
        "allowedValues": []
      }
    },
    {
      "id": "TERM-EVT-002",
      "canonicalName": "MunicipalityRejected",
      "displayName": "自治体確認で「違う」選択",
      "conceptType": "Event",
      "description": "自治体確認画面で仮表示された自治体に対し、利用者が「違う」を選択したイベント。",
      "aliases": [],
      "logicalType": {
        "kind": "None",
        "allowedValues": []
      }
    },
    {
      "id": "TERM-EVT-003",
      "canonicalName": "MunicipalitySearched",
      "displayName": "自治体フリーワード検索実行",
      "conceptType": "Event",
      "description": "利用者がフリーワード検索欄から自治体名を入力・検索したイベント。",
      "aliases": [],
      "logicalType": {
        "kind": "None",
        "allowedValues": []
      }
    }
  ],
  "behaviorCatalog": [],
  "requirements": [],
  "escapeRecords": [],
  "journeys": [
    {
      "id": "JRN-001",
      "title": "前夜に翌日のゴミ種類を確認して準備する",
      "description": "前日20時までにアプリを開き、翌日のゴミ種類（隔週・月2回・祝日振替・年末年始 12/29〜1/7 対応、未定義時は「不明」）を確認してゴミ出しの準備を行うジャーニー枠。",
      "initialStates": {
        "TERM-SV-003": "Confirmed",
        "TERM-SV-002": "Regular",
        "TERM-SV-001": "Unknown"
      },
      "steps": []
    },
    {
      "id": "JRN-002",
      "title": "自治体確認で「違う」を選び検索から再確定する",
      "description": "確認画面で仮表示された自治体に対して「違う」を選択し、プレースホルダーを手掛かりにフリーワード検索から同一自治体を再確定、または該当なし時に別自治体を検索するジャーニー枠。",
      "initialStates": {
        "TERM-SV-003": "Tentative"
      },
      "steps": []
    }
  ],
  "achievementCriteria": [
    {
      "id": "AC-001",
      "rationaleId": "RAT-001",
      "title": "前日20時までの翌日ゴミ種類表示と判定不能時の「不明」表示",
      "description": "前日20時までに翌日のゴミ種類が正確に表示され、判定不能時は「不明」と表示される（隔週・月2回・祝日振替・年末年始 12/29〜1/7 に対応。自治体データ未定義時は「不明」表示で誤案内防止）。",
      "linkedCompositeIds": [],
      "linkedJourneyIds": [
        "JRN-001"
      ],
      "viewpointTags": [
        "Boundary",
        "Exception"
      ]
    },
    {
      "id": "AC-002",
      "rationaleId": "RAT-001",
      "title": "自治体確認「違う」選択後のフリーワード検索による再確定・別自治体検索",
      "description": "確認画面で「違う」選択後のフリーワード検索で、仮表示自治体名（プレースホルダー）から同一自治体を再確定、または該当なし時に別自治体を検索できる。",
      "linkedCompositeIds": [],
      "linkedJourneyIds": [
        "JRN-002"
      ],
      "viewpointTags": [
        "Flow",
        "Boundary"
      ]
    }
  ]
}
```
