# Trilogus × ReqPipeline v2.3.1 境界仕様書（Interface Contract）

- **Contract Version**: `1.3`（実機 E2E 検証反映済み）
- **対象システム**:
  - 上流（発散・合意）: **Trilogus**（Three Amigos ワイガヤ駆動開発: WDD Studio）
  - 下流（収束・検証・仕様化）: **ReqPipeline v2.3.1**（`ReqPipeline.Core` / Blazor Web UI / Delta Mode）
- **交換フォーマット**: `KnowledgeGraphDocument` JSON（`schemaVersion: "2.2"` 推奨 / `"2.3"` 受理可）

---

## 1. 責務境界と全体アーキテクチャ

Trilogus と ReqPipeline は、要求工学における**「曖昧な願いの合意形成（上流）」**と**「矛盾のない形式仕様化・静的検証（下流）」**を明確に分離する。

| 観点 | Trilogus（上流・WDD） | ReqPipeline v2.3.1（下流・形式仕様） |
| --- | --- | --- |
| **主目的** | Three Amigos（PO / Dev AI / QA AI）の対話で「なぜやるか・何をもって良しとするか」を合意形成する | 合意済み AC を EARS・状態遷移・原子要求へ形式化し、静的検証・FSM・テスト生成・影響分析を行う |
| **思考モード** | 自然言語・生活文脈・暗黙の前提や例外の炙り出し（設計行為 How は禁止） | 厳格な型・ASCII シンボル・事前条件（`EQ`/`NEQ`/`IN`）・決定論的 Linter |
| **正本（SoT）領域** | `Wish (RAT)` / `Journey 枠 (JRN)` / `User Story (US)` / `AC` / 根拠 `TV`・`TS`・対話ログ | `CompositeReq`・`AtomicReq` / `BehaviorCatalog` / `JourneyStep` / `EscapeRecord` / 正式版 `Glossary` / `AC.linkedCompositeIds` |
| **初回引渡状態** | `requirements: []`, `behaviorCatalog: []`, `escapeRecords: []`, `linkedCompositeIds: []`, `steps: []`（**AC止め**） | Linter **Error 0 件**で受理し、`AC-WARN-001` と `LINT-013` を仕様化 ToDo リストとして起動する |

### 1.1 「AC 止め」を原則とする理由
- `GraphLinter.ValidateNodeStructure` は、子要求を 1 件も持たない `Composite` 要求に対して無条件で Error（`LINT-004`）を発生させる。
- Trilogus 側で中途半端に `Composite` / `Atomic` / `Behavior` を生成すると ReqPipeline の責務を侵食し二重管理になるため、**Trilogus の最終成果物は `AC` で止める**。
- `behaviorCatalog: []` も維持し、ReqPipeline 側の責務（初回入力負荷は ReqPipeline 側の「標準動詞プリセット読込」で解消）とする。

---

## 2. Trilogus 内部 6 レーン構造とトレーサビリティ規約

Trilogus は `REQ` レーンを廃止し、**「ReqPipeline へ引き継ぐ主骨格 4 レーン」**と**「AC を鍛える根拠 2 レーン」**の計 6 レーンで構成する。

| レーン | 区分 | `kind` | 安定 ID 規約 | ReqPipeline 対応先 |
| :---: | --- | --- | --- | --- |
| 1 | 引継骨格 | `wish` | `RAT-###` | `rationales[]` |
| 2 | 引継骨格 | `journey_step` | `JRN-###` | `journeys[]`（枠と `initialStates`） |
| 3 | 引継骨格 | `user_story` | `US-###` | Trilogus 内部文脈（Glossary/Event 抽出ソース） |
| 4 | 引継骨格 | `achievement_criterion` | `AC-###` | `achievementCriteria[]` |
| 5 | 根拠レーン | `test_viewpoint` | `TV-###` | `AC.viewpointTags` / `AC.description` 参照元刻印へ蒸留 |
| 6 | 根拠レーン | `test_spec` | `TS-###` | `AC.description` 根拠メモ・`Event` 抽出ソース（`When` 句）へ蒸留 |

### 2.1 許可リレーション（6 レーン遷移制約）
| Source `kind` | Target `kind` | `relation` | 備考 |
| --- | --- | --- | --- |
| `wish` | `journey_step` | `motivates` | 要望から体験枠へ |
| `journey_step` | `journey_step` | `next_step` | 体験ステップの連結 |
| `journey_step` | `user_story` | `focuses_on` | 体験からユーザーストーリーへ |
| `user_story` | `achievement_criterion` | `derives_ac` | ストーリーから達成基準へ |
| `achievement_criterion` | `test_viewpoint` | `verifies` | 達成基準から検証観点へ |
| `test_viewpoint` | `test_spec` | `refines_test` | 観点から BDD（Given/When/Then）へ |

- `test_spec` は `bdd: { given, when, then }` と `viewpointTags` を必須とする。
- LLM が誤って `system_requirement` を提案した場合は Trilogus 側で自動破棄する。
- ID（`RAT-###`, `JRN-###`, `AC-###`）は Trilogus 側で最初から ReqPipeline 規約に合わせて採番し、再エクスポート（Diff 追跡）時も変更しない。

---

## 3. JSON シリアライズ＆スキーマ契約（`KnowledgeGraphDocument`）

### 3.1 シリアライズ規約（`ReqPipeline.Core` 準拠）
- **命名規則**: `camelCase` 統一（`PropertyNameCaseInsensitive = true` だが小文字開始で出力）。
- **Enum 表現**: 文字列（`JsonStringEnumConverter`、PascalCase / 大文字定数そのまま。例: `"LifecycleState"`, `"StateVariable"`, `"Event"`, `"Enum"`）。
- **Null 扱い**: `DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull`（任意フィールドは省略可）。
- **ポリモーフィズム**: `$type` 不要（`CanonicalRequirementNode.nodeKind` で `"Composite"` / `"Atomic"` を判別）。
- **ファイル名規約**: `{documentId.toLowerCase()}.v2.json`（例: `doc-garbage-guide-001.v2.json`）。

### 3.2 ルートスキーマ
| キー | 型 | 必須 | 規約・初期値 |
| --- | --- | :---: | --- |
| `schemaVersion` | `string` | 推奨 | `"2.2"` 固定推奨（受理範囲: `"2.0"` 〜 `"2.3"`） |
| `documentId` | `string` | 推奨 | 安定 ID（例: `"DOC-GARBAGE-GUIDE-001"`） |
| `documentVersion` | `string?` | 任意 | **先頭に `v` を付けない** SemVer（例: `"0.1.0"`。UI Diff が自動で `v` を付与するため） |
| `title` | `string` | 必須 | ドキュメント名 |
| `description` | `string?` | 任意 | ドキュメント概要 |
| `language` | `string` | 必須 | `"ja"` を必ず明示（省略すると `2.2`/`2.3` では `"en"` にフォールバック） |
| `rationales` | `RationaleNode[]` | 必須 | 1 件以上（`RAT-###`） |
| `glossary` | `ApprovedGlossaryTerm[]` | 必須 | コア語彙スケルトン（`TERM-xxx-###`） |
| `behaviorCatalog` | `BehaviorDefinition[]` | 任意 | 初回は `[]`（ReqPipeline 所有） |
| `requirements` | `CanonicalRequirementNode[]` | 任意 | 初回は `[]`（ReqPipeline 所有、`LINT-004` 回避） |
| `escapeRecords` | `FreeTextEscapeRecord[]` | 任意 | 初回は `[]`（ReqPipeline 所有） |
| `journeys` | `UserJourney[]` | 任意 | 体験枠（`steps: []`、`initialStates` に共有状態を設定） |
| `achievementCriteria` | `AchievementCriterion[]` | 必須 | 確定 AC 群（`linkedCompositeIds: []`） |

---

## 4. Export Bridge 変換・蒸留ルール（実機検証 v1.3 反映）

ワイガヤ対話のテンポを壊さないため、Trilogus は **「対話・合意フェーズ（自然言語 6 レーン）」** と **「ハンドオフ変換フェーズ（Export Bridge）」** を分離する。Export Bridge では以下の 6 ルールを適用する。

### 4.1 TS → AC 根拠蒸留と参照元スタンプ刻印（冪等）
- `TV` / `TS` は ReqPipeline へ独立ノードとして流さず、紐づく `AC` へ以下を自動蒸留する：
  1. `AC.viewpointTags`: 紐づく `TV` / `TS` のタグを重複排除して集約。
  2. `AC.description`: 合意本体に加え、紐づく `TS` のタイトルから境界・例外条件を 1 行に要約し、末尾に Trilogus 側の参照元 ID を刻印する。
- **書式例**:
  ```text
  前日20時までに翌日のゴミ種類が正確に表示され、判定不能時は「不明」と表示される。
  - 境界・例外根拠: 祝日振替で収集日が2日以上ズレた場合のゴミ種別表示 / 12/29〜1/7の年末年始特別収集ルール適用時の表示 / 特別収集ルール未定義時の「不明」表示による誤案内防止
  [Trilogus: TV-001, TV-002, TS-001..003]
  ```
- 再エクスポート時は既存の `- 境界・例外根拠:` および `[Trilogus: ...]` ブロックを剥がしてから再付与することで冪等性を保つ。

### 4.2 `Event` 語彙の必須抽出（取りこぼし防止）
- AC・User Story・TS（特に **`When` 句**）から、ユーザー操作や外部トリガーを **各 AC につき最低 1 件以上** `conceptType: "Event"`（ID: `TERM-EVT-###`, `logicalType: { "kind": "None", "allowedValues": [] }`）として抽出する。
- Export Bridge の LLM 呼び出し時には、確定済み `TS` の `When` 句を抜き出した `[TRIGGER_HINTS_FROM_TS_WHEN]` ブロックをプロンプトへ自動注入する。

### 4.3 `LifecycleState` と `StateVariable` の仕分け（FSM 描画の前提）
ReqPipeline の FSM ビューは `conceptType: "LifecycleState"` のみを描画対象とするため、すべての状態を `StateVariable` に寄せてはならない。

| `conceptType` | ID 規約 | 役割・分類基準 | 例（ゴミ出しアプリ） |
| --- | --- | --- | --- |
| **`LifecycleState`** | `TERM-LC-###` | システム／アプリがイベントを受けて遷移させる**主役の状態**（FSM 描画対象） | `CollectionDisplayState`, `MunicipalitySelectionState` |
| **`StateVariable`** | `TERM-SV-###` | 外部条件・カレンダー区分・設定・権限など、事前条件（ガード）として参照する**環境・条件の状態** | `ScheduleRuleState` |

### 4.4 `LifecycleState` の Index 0（先頭要素）＝初期状態ルール（`LINT-012` 対策）
- ReqPipeline の FSM は `LifecycleState` の `logicalType.allowedValues[0]` を自動的に **Initial 状態（到達可能性チェック `LINT-012` の起点）** として扱う。
- したがって、`LifecycleState` の `allowedValues` 先頭要素（Index 0）には**必ず未確定・初期状態**（例: `Unknown`, `Unconfirmed`, `Idle`, `Initial`, `NotStarted`）を配置する。
- `Resolved` / `Confirmed` / `Completed` 等の確定・完了系を先頭に置いてはならない。

### 4.5 `journeys[].initialStates` による横展開影響（Lateral Impact）の先行可視化
- 複数の AC（Journey）にまたがる共有状態（例: `TERM-LC-002` `MunicipalitySelectionState`）を各 `journeys[].initialStates` に設定しておくことで、`AcTraceabilityAnalyzer` が `linkedJourneyIds` 経由で参照語彙を収集し、**`requirements: []` のインポート直後から AC 間の横展開影響が自動検出される**。
- `initialStates` のキーは `glossary[].id` に、値は対象語彙の `allowedValues` に実在する値のみを許可する。

### 4.6 Glossary シンボル規約（`LINT-009` / `LINT-010` / `LINT-011`）
- `canonicalName` および `Enum` の `allowedValues` はすべて ASCII 識別子 `^[A-Za-z][A-Za-z0-9_]*$` とし、`canonicalName` はドキュメント内で一意、`allowedValues` は語彙内で一意とする（`LINT-009`）。
- `valueLabels` のキーは `allowedValues`（`Boolean` の場合は `"true"` / `"false"`）に含まれる文字列のみとする（`LINT-010`）。
- `deprecatedLabels` に指定した文字列がドキュメント内の他の `displayName` / `aliases` / `title` / `description` に含まれないこと（`LINT-011`）。

---

## 5. 往復運用（2 回目以降）・所有権ベース部分マージ規約

ReqPipeline 側で仕様化（`CompositeReq` / `AtomicReq` / `BehaviorCatalog` / `JourneyStep` / 正式版 `Glossary`）が進んだ後に、Trilogus 側で AC の変更や新規 AC 追加を行う場合、**丸ごと上書きではなくベース JSON に対する所有権ベースの部分マージ**を行う。

### 5.1 既存 ReqPipeline Glossary の最優先再利用
- 2 回目以降の Export Bridge では、現在の ReqPipeline JSON（ベースファイル）を入力として読み込む。
- LLM への `[GLOSSARY]` プロンプトへ既存の `glossary[]` 一覧（ID・`conceptType`・`canonicalName`・`allowedValues`）を注入し、**「意味が合致する語彙は既存 `TERM-xxx` ID を再利用し、不足分のみ新規連番 ID で提案する」**ルールを強制する。
- マージ処理側でも決定論的に既存 `id` / `canonicalName` との重複をスキップし、ReqPipeline 側で正式化した語彙定義の上書きを防止する。

### 5.2 フィールド別所有権マトリクス
| フィールド | 所有権 | 部分マージ時の挙動（ベース JSON がある場合） |
| --- | --- | --- |
| `documentVersion` | Trilogus / ユーザー | SemVer をインクリメント（先頭 `v` なし、例: `0.1.0` → `0.2.0`） |
| `rationales[]` | **Trilogus** | `RAT-###` キーで追加・更新（ベース専用 `RAT` は安全温存） |
| `achievementCriteria[]` | **ハイブリッド** | `title` / `description`（TS根拠再刻印） / `rationaleId` / `linkedJourneyIds` / `viewpointTags` を Trilogus 側で更新。<br>**`linkedCompositeIds` と `manualVerificationNote` は ReqPipeline 側の値を完全温存** |
| `journeys[]` | **ハイブリッド** | `title` / `description` を更新、`initialStates` は既存キーを温存しつつ未設定キーを追記。<br>**`steps[]` は ReqPipeline 側の値を完全温存** |
| `glossary[]` | **ReqPipeline 優先** | 既存 `TERM-###` は一切変更せず完全温存し、Trilogus の新規提案のみ末尾に追加 |
| `requirements[]` | **ReqPipeline** | **完全温存** |
| `behaviorCatalog[]` | **ReqPipeline** | **完全温存** |
| `escapeRecords[]` | **ReqPipeline** | **完全温存** |

### 5.3 孤立参照防止と Delta Mode 連携
- **削除の安全ガード**: ベース JSON 側に存在するが Trilogus 側に無い `AC` / `JRN` を検知した場合、自動削除せず**ベース側を安全温存して警告を表示**する（ReqPipeline 側の `linkedCompositeIds` や `AC-ERR-003` 破綻を防止）。
- **Delta Mode 接続フロー**:
  1. Trilogus で `AC-001` を変更、または `AC-003` を追加する。
  2. Export Bridge に現行 ReqPipeline JSON（例: `v0.1.0`）を読み込み、部分マージ済み `v0.2.0` を出力する。
  3. ReqPipeline v2.3 の `SpecDiffEngine` と `ChangeImpactAnalyzer` に `v0.1.0` と `v0.2.0` を入力し、影響する `AtomicReq` と他 AC への横飛び火を自動算出して **Delta Spec Packet** を生成する。

---

## 6. プリフライト検証（Linter エラー・警告コード一覧）

Trilogus の Export Bridge は出力前に以下の決定論的検証を実行し、**ReqPipeline インポート時の Error 0 件**を保証する。

### 6.1 Error（0 件必須・インポート阻害要因）
| コード | 検証内容 |
| --- | --- |
| `SCHEMA` | `schemaVersion` が `"2.0"`〜`"2.3"` の範囲内、`language` が `"ja"`/`"en"`、`conceptType` が有効値であること |
| `LINT-004` | `Composite` 要求に子要求が存在すること（初回エクスポートは `requirements: []` で回避） |
| `LINT-009` | Glossary の `id` / `canonicalName` 一意性、`canonicalName` および `Enum.allowedValues` の ASCII 規約 `^[A-Za-z][A-Za-z0-9_]*$` |
| `LINT-010` | `valueLabels` のキーがすべて `allowedValues`（Boolean は `"true"`/`"false"`）に含まれること |
| `LINT-011` | `deprecatedLabels` の文字列が他フィールドに含まれていないこと |
| `AC-ERR-001` | `AC.rationaleId` が `rationales[].id` に存在すること |
| `AC-ERR-002` | `AC.linkedCompositeIds` が有効な `Composite` 要求を参照していること |
| `AC-ERR-003` | `AC.linkedJourneyIds` が `journeys[].id` に存在すること |
| `AC-ERR-004` | `AC.id` の非空・一意性、および `AC.title` の非空 |
| `JRN-STATE` | `journeys[].initialStates` のキーが `glossary[].id` に、値が `allowedValues` に存在すること |

### 6.2 Warning（正常な仕様化待ち ToDo ＆ Export Bridge 品質ゲート）
| コード | 区分 | 意味・対処 |
| --- | --- | --- |
| `AC-WARN-001` | ReqPipeline 正常 ToDo | `linkedCompositeIds: []` の未実現 AC（ReqPipeline 側で仕様化する対象） |
| `AC-WARN-002` | ReqPipeline 確認 | `linkedJourneyIds` も `manualVerificationNote` も未設定の AC |
| `LINT-013` | ReqPipeline 正常 ToDo | 仕様化待ちの未使用 Glossary 語彙 |
| `BRIDGE-WARN-EVT` | Trilogus 品質ゲート | `Event` 語彙が 0 件、または確定 AC 件数未満（`When` 句からの抽出漏れ確認） |
| `BRIDGE-WARN-FSM` | Trilogus 品質ゲート | `LifecycleState` が 0 件（ReqPipeline FSM タブが空になるのを防止） |
| `BRIDGE-WARN-INIT` | Trilogus 品質ゲート | `LifecycleState` の `allowedValues[0]` が確定/完了系（`LINT-012` 起点ズレ防止） |
| `BRIDGE-WARN-PREFIX` | Trilogus 品質ゲート | `LifecycleState` に `TERM-SV-`、または `StateVariable` に `TERM-LC-` が付与されている |

---

## 7. ローカル LLM 実行構成（実機検証済みベースライン）

Trilogus のワイガヤ対話・6 レーン差分 JSON 抽出・Glossary スケルトン抽出は、蒸留ファインチューニングや翻訳ラッパーなしで以下のローカル構成により実用稼働することを確認済みである。

- **ベースモデル**: `hf.co/en0002/Qwen4-35B-A3B-ja-clean-GGUF`（カスタム Modelfile: `Modelfile.trilogus.txt` → モデル名 `trilogus`）
- **ハードウェア実績**: RTX 3060 12GB VRAM + 32GB RAM（Ollama）
- **推論パラメータ**:
  - `num_ctx 6144` / `num_predict 2048` / `temperature 0.4` / `top_p 0.85` / `min_p 0.05` / `repeat_penalty 1.02`
  - API 呼び出し時は `think: false`（高速化・`num_predict` 消費防止）、構造化モード（`[JSON]` / `[GLOSSARY]`）では `format: "json"` を併用
- **Ollama サーバー推奨環境変数**:
  ```ini
  Environment="OLLAMA_ORIGINS=*"
  Environment="OLLAMA_FLASH_ATTENTION=1"
  Environment="OLLAMA_KV_CACHE_TYPE=q8_0"
  ```

---

## 8. リファレンス JSON（ゴミ出し案内アプリ・Contract v1.3 準拠）

実機検証（Errors: 0、FSM 描画、`AC-001 ↔ AC-002` 横展開影響自動検出、テスト自動生成）の基準となるリファレンス出力：

```json
{
  "schemaVersion": "2.2",
  "documentId": "DOC-GARBAGE-GUIDE-001",
  "documentVersion": "0.1.0",
  "title": "ゴミ出し案内アプリ",
  "description": "Trilogus（WDD）から引き継いだゴミ出し案内アプリの初期仕様スケルトン（AC止め＋TS根拠刻印＋FSM対応Glossaryスケルトン）。",
  "language": "ja",
  "rationales": [
    {
      "id": "RAT-001",
      "title": "ゴミ捨ての度に調べる必要がない状態にしたい",
      "description": "Trilogus RAT-001 由来。日々のゴミ出し前に自治体ルールやカレンダーを毎回調べ直す手間をなくし、前夜のうちに迷わず翌日のゴミ種類を把握・準備できる状態を実現する。",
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
      "id": "TERM-LC-001",
      "canonicalName": "CollectionDisplayState",
      "displayName": "収集表示状態",
      "conceptType": "LifecycleState",
      "description": "翌日のゴミ収集案内の画面表示状態（FSM主役状態）。初期状態は Index 0 の Unknown（不明）とし、判定不能時は誤案内防止のため Unknown を維持する。",
      "aliases": [],
      "logicalType": {
        "kind": "Enum",
        "allowedValues": [
          "Unknown",
          "Resolved",
          "NoCollection"
        ],
        "valueLabels": {
          "Unknown": "不明表示",
          "Resolved": "収集品目確定表示",
          "NoCollection": "収集なし表示"
        }
      }
    },
    {
      "id": "TERM-LC-002",
      "canonicalName": "MunicipalitySelectionState",
      "displayName": "自治体選択状態",
      "conceptType": "LifecycleState",
      "description": "利用者の対象自治体の確定状態（FSM主役状態）。初期状態は Unconfirmed。AC-001（収集案内）と AC-002（自治体再検索）の共有状態。",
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
      "id": "TERM-SV-001",
      "canonicalName": "ScheduleRuleState",
      "displayName": "収集スケジュール規則状態",
      "conceptType": "StateVariable",
      "description": "事前条件（ガード）として参照する収集カレンダー規則区分（通常・隔週/月2回、祝日振替、年末年始 12/29〜1/7、未定義）。",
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
      "id": "TERM-EVT-001",
      "canonicalName": "AppOpened",
      "displayName": "アプリ起動",
      "conceptType": "Event",
      "description": "利用者がゴミ出し案内アプリを起動または前面表示したイベント（AC-001 / TS-001..003 When句由来）。",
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
      "description": "自治体確認画面で仮表示された自治体に対し、利用者が「違う」を選択したイベント（AC-002 / TS-004 由来）。",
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
      "description": "利用者がフリーワード検索欄から自治体名を入力・検索したイベント（AC-002 / TS-004 When句由来）。",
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
        "TERM-LC-002": "Confirmed",
        "TERM-SV-001": "Regular",
        "TERM-LC-001": "Unknown"
      },
      "steps": []
    },
    {
      "id": "JRN-002",
      "title": "自治体確認で「違う」を選び検索から再確定する",
      "description": "確認画面で仮表示された自治体に対して「違う」を選択し、プレースホルダーを手掛かりにフリーワード検索から同一自治体を再確定、または該当なし時に別自治体を検索するジャーニー枠。",
      "initialStates": {
        "TERM-LC-002": "Tentative"
      },
      "steps": []
    }
  ],
  "achievementCriteria": [
    {
      "id": "AC-001",
      "rationaleId": "RAT-001",
      "title": "前日20時までの翌日ゴミ種類表示と判定不能時の「不明」表示",
      "description": "前日20時までに翌日のゴミ種類が正確に表示され、判定不能時は「不明」と表示される。\n- 境界・例外根拠: 祝日振替で収集日が2日以上ズレた場合のゴミ種別表示 / 12/29〜1/7の年末年始特別収集ルール適用時の表示 / 特別収集ルール未定義時の「不明」表示による誤案内防止\n[Trilogus: TV-001, TV-002, TS-001..003]",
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
      "description": "確認画面で「違う」選択後のフリーワード検索で、仮表示自治体名（プレースホルダー）から同一自治体を再確定、または該当なし時に別自治体を検索できる。\n- 境界・例外根拠: 「違う」選択後にプレースホルダーから再確定・別自治体検索できる\n[Trilogus: TV-003, TS-004]",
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
