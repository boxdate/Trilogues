# Trilogus

[English](README.md) | **日本語**

**Three Amigos ワイガヤ駆動開発（WDD）スタジオ** — 上流の要求合意形成と **ReqPipeline v2.3.1** への決定論的ハンドオフに特化した、完全クライアントサイド（Blazor WebAssembly）の OSS ワークベンチです。

- **バックエンド不要・DB 不要**: ブラウザ単体（`.NET 10` Blazor WebAssembly + `localStorage`）で動作し、ローカルの **Ollama** に直接接続します。内蔵の **Mock** モードを使えば、Ollama なしでもオフラインで全フローを試用できます。
- **「AC 止め」境界の厳守**: 合意済みの**達成基準（`AC`）**と BDD 検証根拠（`TV` / `TS`）で cleanly に止め、プリフライト検証済みの `KnowledgeGraphDocument` JSON（`Contract v1.3`・Error 0 件）を下流の形式仕様化・形式検証ツールへ引き渡します。

---

## 3 層プラットフォーム全体像

Trilogus は、ソフトウェアの確実性を高める 3 層プラットフォームの最上流（合意形成層）を担います。

```mermaid
flowchart LR
    subgraph L1["1. 上流：Trilogus（本リポジトリ）"]
        LOGUS["LOGUS 対話広場<br/>PO · キケロ (Dev) · カトー (QA)"] --> Map["6 レーン・マップ<br/>RAT → JRN → US → AC │ TV → TS"]
        Map --> Bridge["Export Bridge<br/>TS根拠蒸留 · 所有権マージ · プリフライトLinter"]
    end

    subgraph L2["2. 中流：ReqPipeline v2.3.1"]
        RP["EARS · Composite / Atomic 要求<br/>BehaviorCatalog · FSM · Delta Spec Packet"]
    end

    subgraph L3["3. 下流：Specustos (Z3)"]
        Z3["形式検証（検収ゲート）<br/>矛盾・網羅性・決定性・到達可能性"]
    end

    Bridge -->|"KnowledgeGraphDocument JSON<br/>(Contract v1.3, Error = 0)"| RP
    RP -.->|"往復用ベース JSON<br/>(所有権ベース部分マージ)"| Bridge
    RP --> Z3
```

| 層 | ツール | 責務 |
| :--- | :--- | :--- |
| **上流（合意形成）** | **Trilogus** | 対話広場 **LOGUS** での Three Amigos 議論、6 レーン（`RAT`〜`TS`）の合意形成、TS→AC 根拠蒸留、プリフライト検証済み JSON の出力（**AC 止め**）。 |
| **中流（形式仕様化）** | **ReqPipeline v2.3.1** | 合意済み AC を EARS・`Composite`/`Atomic` 要求・`BehaviorCatalog`・FSM・Delta Spec Packet へ形式化。 |
| **下流（形式検証）** | **Specustos (Z3)** | 形式仕様の矛盾・網羅性・決定性・到達可能性を Z3 で検証し、実装の検収ゲートを担う。 |

---

## コンセプト：LOGUS × 6 レーン WDD（AC 止め）

### 共和制ローマの対話広場「LOGUS」（Three Amigos）
- **PO（議長・人間）**: 目的と前提を示し、曖昧な論点を決断し、点線提案カードの承認・却下を行います。
- **キケロ（Dev AI）**: 既存業務ルール（RAG）と整合させながら、ユーザー体験（`JRN`）・ストーリー（`US`）・達成基準（`AC`）の筋道を整えます。
- **カトー（QA AI）**: 楽観的な前提を疑い、境界値・異常系の検証観点（`TV`）と Given / When / Then 形式のテスト仕様（`TS`）を炙り出します。

### 6 レーン・トレーサビリティ構造
Trilogus は技術設計（How）への逸脱と ReqPipeline との二重管理（`LINT-004`）を防ぐため、`system_requirement`（`REQ`）レーンを持たず、以下の 6 レーンで構成します。

| 区分 | レーン | `kind` | 安定 ID | ReqPipeline 引き継ぎ先 |
| :--- | :---: | :--- | :---: | :--- |
| **引継骨格（1〜4）** | 1 | `wish` | `RAT-###` | `rationales[]` |
| **引継骨格（1〜4）** | 2 | `journey_step` | `JRN-###` | `journeys[]`（体験枠と `initialStates`） |
| **引継骨格（1〜4）** | 3 | `user_story` | `US-###` | 文脈・Glossary / Event 抽出ソース |
| **引継骨格（1〜4）** | 4 | `achievement_criterion` | `AC-###` | `achievementCriteria[]` |
| **根拠レーン（5〜6）** | 5 | `test_viewpoint` | `TV-###` | `AC.viewpointTags` 集約・参照元刻印へ蒸留 |
| **根拠レーン（5〜6）** | 6 | `test_spec` (BDD) | `TS-###` | `AC.description` 根拠メモ・`Event` 抽出ヒント（`When` 句） |

許可リレーション：
`wish --motivates--> journey_step --next_step--> journey_step --focuses_on--> user_story --derives_ac--> achievement_criterion --verifies--> test_viewpoint --refines_test--> test_spec`

---

## クイックスタート

### 方法 A：GitHub Pages からすぐ試す（インストール不要）
ブラウザからそのまま利用できます：

- **公開アプリ**: `https://boxdate.github.io/Trilogues/`

初回起動時は **Mock** モード＋「ゴミ出し案内アプリ」プリセットで開くため、Ollama なしでも「LOGUS 議論 → 点線提案生成 → 承認による確定 ID 採番 → Export Bridge」の全フローを体験できます。ローカル Ollama へ繋ぐ場合はヘッダーの切替を **Ollama** にしてください。

### 方法 B：.NET 10 でローカル実行

前提：[.NET 10 SDK](https://dotnet.microsoft.com/)

```bash
git clone https://github.com/boxdate/Trilogues.git
cd Trilogues
dotnet run --project src/Trilogus.Web
```

表示された `http://localhost:<port>` をブラウザで開きます。

### ローカル Ollama の接続手順（実対話を行う場合）

1. **専用モデル `trilogus` を作成**（同梱の Modelfile を使用）：
   ```bash
   ollama create trilogus -f prompts/Modelfile.trilogus.txt
   ```
   *（RTX 3060 12GB VRAM + 32GB RAM 環境、`Qwen4-35B-A3B-ja-clean-GGUF` + `think: false` で実機検証済み）*

2. **Ollama の CORS を許可**（ブラウザ上の Blazor WASM から `http://localhost:11434` へ接続するため）：
   ```bash
   sudo systemctl edit ollama
   ```
   `[Service]` セクションに以下を追記して再起動します：
   ```ini
   [Service]
   Environment="OLLAMA_ORIGINS=*"
   Environment="OLLAMA_FLASH_ATTENTION=1"
   Environment="OLLAMA_KV_CACHE_TYPE=q8_0"
   ```
   ```bash
   sudo systemctl restart ollama
   ```

3. Trilogus のヘッダーで **Mock → Ollama** に切り替え、Endpoint（`http://localhost:11434`）・Model（`trilogus`）を確認して **接続確認** を押します。

---

## ReqPipeline v2.3.1 連携ガイド

### 1. 初回エクスポート（AC 止め）
1. LOGUS での議論と 6 レーンマップ上で `RAT` → `JRN` → `US` → `AC` と根拠 `TV` / `TS`（BDD）を合意し、点線提案を承認します。
2. ヘッダーの **Export** から **Export Bridge** を開きます。
3. **Glossary 抽出**（`[GLOSSARY]`）を実行し、`Event`（`TERM-EVT-###`）、`LifecycleState`（`TERM-LC-###`・先頭 Index 0 ＝初期状態）、`StateVariable`（`TERM-SV-###`）、共有 `journeys[].initialStates` を生成します。
4. Step 3 で **Error 0**（プリフライト検証・品質ゲート・横展開影響プレビュー）を確認し、`{documentid}.v2.json` をダウンロードします。
   - 初回エクスポートは `schemaVersion: "2.2"`, `language: "ja"`, `requirements: []`, `behaviorCatalog: []`, `escapeRecords: []`, `journeys[].steps: []`, `linkedCompositeIds: []` と冪等な TS 根拠刻印（`[Trilogus: TV-001, TV-002, TS-001..003]`）を保証します。

### 2. 往復部分マージ ＆ Delta Mode 連携（2 回目以降）
ReqPipeline 側で仕様化（`requirements`, `behaviorCatalog`, `journeys[].steps`, `AC.linkedCompositeIds`, `manualVerificationNote`, 正式版 `glossary`）が進んだ後に Trilogus で AC を変更・追加する場合：

1. **Export Bridge** の Step 1 で **JSON読込** から現行の ReqPipeline JSON を読み込みます（試用時は **往復サンプル読込** を利用可能）。
2. Trilogus が `documentVersion` のマイナーバージョンを自動バンプ（先頭 `v` なし、例：`0.1.0` → `0.2.0`）し、ReqPipeline 所有領域・既存 Glossary・ベース専用 `AC`/`JRN`/`RAT`・未知フィールド（`[JsonExtensionData]`）を 100% ロスレス温存してマージします。
3. 出力した `{documentid}.v2.json` を ReqPipeline v2.3.1 の `SpecDiffEngine` / `ChangeImpactAnalyzer` に渡すことで、**Delta Spec Packet** を自動生成できます。

---

## リポジトリ構成

```text
Trilogues/
├── docs/
│   ├── trilogus_reqpipeline_contract.md   # 境界仕様書 Contract v1.3（正本）
│   └── trilogus_architecture_blueprint.md # システム設計図
├── prompts/
│   └── Modelfile.trilogus.txt             # Ollama カスタム Modelfile（5 モード）
├── prototype/
│   └── trilogus_ollama_studio.html        # 単一 HTML リファレンス実装（v1.4）
├── src/
│   ├── Trilogus.Core/                     # 純粋 C# ドメイン・Bridge・Linter・プロンプト・プリセット
│   └── Trilogus.Web/                      # Blazor WebAssembly ワークベンチ UI
├── tests/
│   └── Trilogus.Core.Tests/               # xUnit ゴールデン・冪等性・往復マージ・Linter テスト
└── .github/workflows/
    ├── ci.yml                             # PR / push 時のビルド＆テスト CI
    └── pages.yml                          # GitHub Pages Blazor WASM 自動デプロイ
```

## ビルド・テスト

```bash
dotnet build --configuration Release
dotnet test --configuration Release --verbosity normal
dotnet publish src/Trilogus.Web/Trilogus.Web.csproj --configuration Release
```

## ライセンス

[MIT License](LICENSE) の下で公開しています。
