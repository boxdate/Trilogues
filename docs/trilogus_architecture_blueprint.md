# Trilogus システム設計図（Architecture Blueprint）

- **対象プロジェクト**: Trilogus（Three Amigos ワイガヤ駆動開発: WDD Studio）
- **連携先**: ReqPipeline v2.3.1（`KnowledgeGraphDocument` / Delta Mode）
- **推論基盤**: Local Ollama（`Qwen4-35B-A3B-ja-clean-GGUF` / `nothink` ベースライン）
- **設計方針**: 上流の「発散・合意形成（AC止め）」に特化し、下流の「形式仕様化・検証」を ReqPipeline へクリーンに委譲する。

---

## 1. システム全体アーキテクチャ

Trilogus は **「対話・合意レイヤー（自然言語 6 レーン）」** と **「ハンドオフ変換レイヤー（Export Bridge）」** の 2 層構造で設計する。

```mermaid
flowchart LR
    PO[👤 PO / リードエンジニア] -->|ワイガヤ対話 / 承認| UI[🖥️ Trilogus Studio UI]

    subgraph Trilogus["Trilogus（上流：発散・合意）"]
        UI <--> ChatSvc[Chat & Context Builder]
        UI <--> GraphSvc[6-Lane Graph Store & Linter]
        UI <--> Bridge[Export Bridge Engine]
        Bridge --> Preflight[ReqPipeline 互換 Preflight Linter]
    end

    subgraph LocalLLM["Local Ollama (localhost:11434)"]
        Model["trilogus (Qwen4-35B-A3B)<br/>think: false / format: json"]
    end

    ChatSvc <-->|"[両方] / [Dev] / [QA] / [JSON]"| Model
    Bridge <-->|"[GLOSSARY] 抽出"| Model

    BaseJSON[(既存 ReqPipeline JSON<br/>2回目以降の往復用)] -.->|Glossary再利用 & 部分マージ| Bridge
    Preflight -->|"Error 0件保証<br/>{docId}.v2.json"| ReqPipeline["⚙️ ReqPipeline v2.3.1<br/>(FSM / SpecDiff / Delta Spec Packet)"]
```

### レイヤー別の責務
| レイヤー | 責務 | 扱わないこと（禁止・委譲） |
| --- | --- | --- |
| **対話・合意レイヤー** | RAG 前提注入、Dev/QA AI との短い掛け合い、差分 JSON パッチの点線提案、人間による承認・確定 ID 採番 | 設計行為（How）、`system_requirement (REQ)` の生成 |
| **Export Bridge レイヤー** | `TV/TS` の根拠蒸留・刻印、Glossary スケルトン抽出、所有権ベース部分マージ、プリフライト Linter による Error 0 件保証 | `Composite/AtomicReq`・`BehaviorCatalog`・`JourneyStep` の生成や上書き |

---

## 2. コア・ドメインモデル（6 レーン・AC 止め）

Trilogus 内部では、ReqPipeline へ引き継ぐ **主骨格 4 レーン** と、AC を鍛える **根拠 2 レーン** の計 6 レーンをグラフ構造で管理する。

```mermaid
erDiagram
    WISH ||--o{ JOURNEY_STEP : "motivates"
    JOURNEY_STEP ||--o{ JOURNEY_STEP : "next_step"
    JOURNEY_STEP ||--o{ USER_STORY : "focuses_on"
    USER_STORY ||--o{ ACHIEVEMENT_CRITERION : "derives_ac"
    ACHIEVEMENT_CRITERION ||--o{ TEST_VIEWPOINT : "verifies"
    TEST_VIEWPOINT ||--o{ TEST_SPEC : "refines_test"

    WISH {
        string id "RAT-###"
        string title
        string description
        string stakeholder
        string status "proposed | accepted"
    }
    JOURNEY_STEP {
        string id "JRN-###"
        string title
        string description
        string status
    }
    USER_STORY {
        string id "US-###"
        string title
        string description
        string status
    }
    ACHIEVEMENT_CRITERION {
        string id "AC-###"
        string title
        string description
        string[] viewpointTags
        string status
    }
    TEST_VIEWPOINT {
        string id "TV-###"
        string title
        string[] viewpointTags
        string status
    }
    TEST_SPEC {
        string id "TS-###"
        string title
        object bdd "given / when / then"
        string[] viewpointTags
        string status
    }
```

### 2.1 ノード状態遷移（Human-in-the-Loop）
1. **提案状態（`proposed`）**: LLM が `[JSON]` モードで返却した差分ノード。仮 ID（`tempId`: 例 `T-TV-1`）を持ち、UI 上は点線カードで表示される。
2. **承認状態（`accepted`）**: PO が「承認」を押した時点で決定論的に確定 ID（`RAT-001`, `JRN-001`, `AC-001`, `TV-001`, `TS-001` 等）へ連番採番され、関連エッジの参照先も一括書き換えされる。
3. **却下（削除）**: PO が「却下」を押した時点でノードと接続エッジを破棄する。

---

## 3. Ollama 連携・プロンプトモード設計

ローカル LLM（`POST http://localhost:11434/api/chat`）へは、会話履歴全体ではなく **「RAG スニペット ＋ 確定済みキャンバス要約 ＋ 直近 6 ターンの会話」** をステートレスに組み立てて送信する。

| モードタグ | 用途 | API オプション | 出力形式 |
| --- | --- | --- | --- |
| `[両方]` | Dev / QA の短い掛け合い＋PO への論点 1 つ | `think: false` | 自然言語テキスト（`【Dev】`/`【QA】`/`【POへ】`） |
| `[Dev]` | 体験・US・AC の整理案 | `think: false` | 自然言語テキスト |
| `[QA]` | 境界値・異常系の TV / TS 案 | `think: false` | 自然言語テキスト |
| `[JSON]` | 直前の合意から 2〜5 ノードの差分パッチ抽出 | `think: false`, `format: "json"` | `{ role, message, addNodes, addEdges }` |
| `[GLOSSARY]` | ReqPipeline 用 Glossary ＆ `initialStates` 抽出 | `think: false`, `format: "json"` | `{ newGlossaryTerms, journeyInitialStates }` |

### 3.1 安全ガード（LLM 出力の決定論的フィルタ）
- `[JSON]` 応答に `system_requirement` が混入した場合は自動破棄し、UI に通知する。
- `[GLOSSARY]` 実行時は、確定済み `TS` の `When` 句を自動抽出した `[TRIGGER_HINTS_FROM_TS_WHEN]` ブロックと、ベース JSON の既存 `glossary[]` 一覧をプロンプトへ自動注入する。

---

## 4. Export Bridge 処理パイプライン（ReqPipeline v2.3.1 連携）

Export Bridge は、以下の 5 ステップを順番に実行して `KnowledgeGraphDocument` JSON を生成する。

```mermaid
sequenceDiagram
    actor PO as PO
    participant UI as Export Bridge UI
    participant LLM as Ollama ([GLOSSARY])
    participant Merge as Ownership Merge Engine
    participant Lint as Preflight Linter

    opt 2回目以降の往復（Delta Mode）
        PO->>UI: 既存 ReqPipeline JSON を読込
        UI->>UI: documentVersion をマイナーバンプ (vなし)
    end

    PO->>UI: 「Glossary 抽出」を実行
    UI->>LLM: 確定ノード + TS(When句ヒント) + 既存Glossary一覧
    LLM-->>UI: newGlossaryTerms + journeyInitialStates (JSON)

    UI->>Merge: 6レーン確定グラフ + Glossaryドラフト + ベースJSON
    Merge->>Merge: 1. TS → AC 根拠蒸留＆[Trilogus: ...] 冪等刻印
    Merge->>Merge: 2. 既存 Glossary 完全温存＋新規のみ追加
    Merge->>Merge: 3. ReqPipeline所有領域の完全保護 & 孤立ベースAC/JRN温存
    Merge-->>Lint: マージ済み KnowledgeGraphDocument

    Lint->>Lint: LINT-004/009/010/011, AC-ERR-001..004, JRN-STATE
    Lint->>Lint: 品質ゲート (Event必須 / LifecycleState / Index 0初期状態)
    Lint->>Lint: Lateral Impact (共有状態による AC↔AC 接続) 検出
    Lint-->>UI: 検証結果 (Error 0件確認) & JSONプレビュー
    PO->>UI: {documentId}.v2.json をダウンロード
```

### 4.1 抽出・変換の重要ルール
1. **Event 必須抽出**: 各 AC につき最低 1 件以上の `conceptType: "Event"`（`TERM-EVT-###`）を抽出する。
2. **`LifecycleState` と `StateVariable` の仕分け**:
   - `LifecycleState`（`TERM-LC-###`）: イベントで遷移する主役の状態（ReqPipeline FSM 描画対象）。
   - `StateVariable`（`TERM-SV-###`）: 事前条件（ガード）として参照する環境・条件の状態。
3. **`LifecycleState` Index 0 ＝ 初期状態**: `allowedValues[0]` には必ず未確定・初期状態（`Unknown`, `Unconfirmed`, `Idle` 等）を配置し、`LINT-012`（到達可能性）の起点を一致させる。
4. **所有権ベースの部分マージ**:
   - **Trilogus 更新**: `rationales`, `achievementCriteria` の本文・タグ・参照、`journeys` のタイトル・説明・`initialStates` 補完。
   - **ReqPipeline 完全温存**: `requirements`, `behaviorCatalog`, `escapeRecords`, `journeys[].steps`, `AC.linkedCompositeIds`, `AC.manualVerificationNote`, 既存 `glossary[]`。

---

## 5. UI / UX 画面構成

```text
+---------------------------------------------------------------------------------+
| [Header] Trilogus v1.3 | Endpoint / Model / nothink / 🔌接続確認 | お題 | +追加 | 🚀Export Bridge |
+-----------------------------------+---------------------------------------------+
| [Left Pane: Wai-Gaya Chat]        | [Right Pane: 6-Lane Traceability Map]       |
| +-------------------------------+ | [Toolbar] 6レーン整合性OK | 未承認提案一括承認 |
| | 📚 RAG 既存仕様・業務ルール     | | +-------+-------+-------+-------+ | +-------+-------+ |
| +-------------------------------+ | |1.Wish |2.JRN  |3.US   |4.AC   | | |5.TV   |6.TS   | |
| | 💬 対話ログ                    | | |(RAT)  |(JRN)  |(US)   |(AC)   | | |(根拠) |(BDD)  | |
| |  👤 PO / 🛠️ Dev / 🧪 QA       | | |       |       |       |       | | |       |       | |
| +-------------------------------+ | | [確定] | [確定] | [確定] | [確定] | | | [点線] | [点線] | |
| | [入力欄]                       | | |       |       |       |       | | | ✓承認 | ✓承認 | |
| | [💬ワイガヤ][🛠️Dev][🧪QA][✨マップ化] | | +-------+-------+-------+-------+ | +-------+-------+ |
+-----------------------------------+---------------------------------------------+
```

- **視覚的境界**: レーン 4（`AC`）とレーン 5（`TV`）の間にディバイダーを配置し、「ReqPipeline へ引き継ぐ主骨格」と「AC を鍛える根拠」を一目で区別する。
- **トレースハイライト**: 任意のカードをクリックすると、上流（`RAT` 方向）と下流（`TS` 方向）に繋がるすべての関連カードをハイライトする。

---

## 6. 本実装向けモジュール構成（C# / .NET / Blazor 想定）

プロトタイプ（単一 HTML）のロジックをそのまま本実装へ移植する場合の推奨ソリューション構成。

```text
Trilogus/
├── docs/
│   ├── trilogus_reqpipeline_contract.md   # 境界仕様書 (Contract v1.3)
│   └── trilogus_architecture_blueprint.md # 本設計図
├── ollama/
│   └── Modelfile.trilogus.txt             # Qwen4-35B-A3B 向けカスタム Modelfile
├── src/
│   ├── Trilogus.Core/                     # 純粋ドメイン＆変換ロジック（UI非依存・単体テスト対象）
│   │   ├── Models/
│   │   │   ├── TrilogusGraph.cs           # 6レーン Node / Edge / BddSpec
│   │   │   ├── ReqPipelineDocument.cs     # KnowledgeGraphDocument DTO (v2.2/v2.3)
│   │   │   └── PatchPayload.cs            # [JSON] / [GLOSSARY] 応答 DTO
│   │   ├── Services/
│   │   │   ├── PatchApplier.cs            # tempId 解決・連番採番・REQ破棄ガード
│   │   │   ├── CanvasLinter.cs            # 6レーン遷移・BDD必須チェック
│   │   │   ├── EvidenceDistiller.cs       # TS → AC 根拠要約・[Trilogus: ...] 冪等刻印
│   │   │   ├── OwnershipMergeEngine.cs    # 既存 ReqPipeline JSON との所有権ベース部分マージ
│   │   │   └── PreflightLinter.cs         # LINT-004/009/010/011, AC-ERR, FSM/Event 品質ゲート
│   │   └── Llm/
│   │       ├── IOllamaClient.cs
│   │       ├── OllamaChatClient.cs        # localhost:11434/api/chat (think:false, format:json)
│   │       └── PromptBuilder.cs           # 5モードのプロンプト組み立て・When句ヒント注入
│   └── Trilogus.Web/                      # Blazor UI (または軽量フロントエンド)
│       ├── Components/
│       │   ├── WaiGayaChatPane.razor
│       │   ├── SixLaneCanvas.razor
│       │   └── ExportBridgeModal.razor
│       └── State/
│           └── WorkspaceStateService.cs
└── tests/
    └── Trilogus.Core.Tests/               # MergeEngine / EvidenceDistiller / PreflightLinter の回帰テスト
```