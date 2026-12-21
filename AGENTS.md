# AGENTS.md — Trilogus 開発規約・エージェント指針

このリポジトリは、ソフトウェアの確実性を高める 3 層プラットフォーム（**Trilogus → ReqPipeline → Specustos**）の最上流を担う OSS ツール **Trilogus**（Three Amigos ワイガヤ駆動開発: WDD Studio）である。

コーディングエージェント（Antigravity 等）は、実装・テスト・リファクタリングの全工程において本規約と `docs/` 配下の正本仕様を厳守すること。

---

## 1. プラットフォームにおける位置づけと厳格な責務境界

| 層 | ツール | 責務 | 本リポジトリでの扱い |
| :--- | :--- | :--- | :--- |
| **上流（合意形成）** | **Trilogus** | 共和制ローマの対話広場「LOGUS」で PO・キケロ（Dev）・カトー（QA）が対話し、6 レーン（`RAT`〜`TS`）で AC と根拠を合意形成する | **本リポジトリの対象** |
| **中流（形式仕様化）** | **ReqPipeline v2.3.1** | AC を EARS・Composite/Atomic 要求・BehaviorCatalog・FSM・Delta Spec Packet へ仕様化する | JSON 契約（`docs/trilogus_reqpipeline_contract.md`）で疎結合連携 |
| **下流（形式検証）** | **Specustos (Z3)** | 形式仕様の矛盾・網羅性・決定性・到達可能性を Z3 で検証し、実装の検収ゲートを担う | ReqPipeline 経由の最終消費先（Glossary の ASCII・型・初期状態の清潔さがここで効く） |

### 絶対禁止事項（Non-Negotiables）
1. **「AC 止め」の厳守**:
   - `system_requirement`（REQ）レーンを復活させないこと。LLM が誤って返しても `Trilogus.Core` 側で決定論的に破棄すること。
   - 初回エクスポート時、`requirements: []`, `behaviorCatalog: []`, `escapeRecords: []`, `linkedCompositeIds: []`, `journeys[].steps: []` を厳守すること（`LINT-004` 回避）。
2. **DB・バックエンドサーバーの追加禁止**:
   - ユーザー管理・ログイン・RDB は一切導入しない。完全クライアントサイド（Blazor WebAssembly + ブラウザ `localStorage` + ローカル Ollama API 直結）で完結させること。
3. **ReqPipeline 側所有データの破壊禁止**:
   - 往復マージ（2 回目以降のエクスポート）において、ベース JSON に含まれる `requirements`, `behaviorCatalog`, `escapeRecords`, `journeys[].steps`, `AC.linkedCompositeIds`, `AC.manualVerificationNote`, 既存 `glossary[]` エントリ、および Trilogus 側に無いベース専用 `AC`/`JRN` を決して削除・上書きしないこと。
4. **独立ビルド性の維持（案 A: 疎結合プラグイン設計）**:
   - `Trilogus.Core` は `ReqPipeline.Core` のローカルパスやサブモジュールへ直接依存しないこと（`git clone` 直後に単体で `dotnet build` / `dotnet test` が通ること）。
   - ReqPipeline 契約 DTO とプリフライト Linter は `Trilogus.Core` 内に最小互換実装を持ち、`IReqPipelinePreflightValidator` インターフェース経由で将来 `ReqPipeline.Core` NuGet パッケージへ無改造で差し替えられる構造を維持すること。
5. **LOGUS 世界観と実務視認性のバランス**:
   - 左ペイン（チャット）は共和制ローマの対話広場「LOGUS」として演出する（Dev = **キケロ / Cicero**, QA = **カトー / Cato**, PO = **議長**）。
   - JSON ペイロード内の `role` 値は仕様互換のため `"dev_ai"` / `"qa_ai"` のみを維持すること。
   - 右ペイン（6 レーンマップ）は設計ツールとしての明瞭さ・操作性を最優先すること。

---

## 2. Single Source of Truth（SSOT）参照優先順位

仕様の判断に迷った場合、以下の優先順位で正本を参照すること：

1. `docs/trilogus_reqpipeline_contract.md` — ReqPipeline v2.3.1 境界契約（Contract v1.3）・Linter ルール・リファレンス JSON
2. `docs/trilogus_architecture_blueprint.md` — システム全体設計・C# モジュール構成・LOGUS UI/UX 仕様
3. `prompts/Modelfile.trilogus` — Ollama ローカル LLM の 5 モード契約（`[両方]` / `[キケロ]` / `[カトー]` / `[JSON]` / `[GLOSSARY]`）
4. `prototype/trilogus_ollama_studio.html` — 動作検証済みの単一 HTML リファレンス実装（v1.4）

---

## 3. 技術スタック・コーディング規約

- **Runtime / SDK**: .NET 10 / C#（`Nullable` 有効、`ImplicitUsings` 有効）
- **Frontend**: Blazor WebAssembly（スタンドアロン、GitHub Pages デプロイ対応）
- **Testing**: xUnit（`tests/Trilogus.Core.Tests`）
- **アーキテクチャ分離**:
  - `src/Trilogus.Core/`: **UI（Blazor / JSInterop / HttpClient）に一切依存しない純粋 C# ライブラリ**。ドメインモデル、決定論的マージ、TS→AC 蒸留、Linter、プロンプト構築、JSON シリアライズを収容する。
  - `src/Trilogus.Web/`: Blazor WASM アプリ。`OllamaChatClient`、`LocalStorageService`、LOGUS チャット UI、6 レーンマップ UI、Export Bridge モーダルを収容する。
- **JSON シリアライズ規約（`ReqPipeline.Core` 完全互換）**:
  - `PropertyNamingPolicy = JsonNamingPolicy.CamelCase`
  - `PropertyNameCaseInsensitive = true`
  - `DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull`
  - Enum は `JsonStringEnumConverter`（PascalCase / 定数名そのまま文字列化）
  - ポリモーフィズム用の `$type` は出力しない。

---

## 4. テスト・完了判定基準（Definition of Done）

エージェントは、いかなるタスク・Phase においても **以下の検証を通過せずに完了を宣言してはならない**：

1. **ビルド＆全単体テスト通過**:
   ```bash
   dotnet build --configuration Release
   dotnet test --configuration Release --verbosity normal
   ```
2. **Contract v1.3 ゴールデン検証（`Trilogus.Core.Tests` 必須テストケース）**:
   - 初回エクスポート（ゴミ出しアプリ プリセット）が `Error = 0`、`schemaVersion = "2.2"`、`language = "ja"`、`requirements = []`、`behaviorCatalog = []` で生成されること。
   - TS → AC 根拠刻印が冪等であること（2 回連続実行しても `[Trilogus: ...]` が二重刻印されないこと）。
   - `Event` 抽出漏れ（`BRIDGE-WARN-EVT`）、`LifecycleState` 欠落（`BRIDGE-WARN-FSM`）、`LifecycleState` 先頭要素の非初期状態（`BRIDGE-WARN-INIT`）、プレフィックス不整合（`BRIDGE-WARN-PREFIX`）を正確に検出すること。
   - `LINT-004`, `LINT-009`, `LINT-010`, `LINT-011`, `AC-ERR-001`〜`004`, `JRN-STATE` の各 Error をテストケースで網羅していること。
   - 往復部分マージで、ベース JSON の `requirements` / `behaviorCatalog` / `journeys[].steps` / `AC.linkedCompositeIds` / `AC.manualVerificationNote` / 既存 `glossary` / ベース専用 `AC`・`JRN` が 100% 温存されること。
   - `AcTraceabilityAnalyzer` 相当の横展開影響（`AC-001 ↔ AC-002` の共有 `TERM-LC-002`）が検出されること。
3. **UI フェーズのブラウザ確認（Phase 2 以降）**:
   - モック LLM 切替モードで、LOGUS 広場（キケロ＆カトー発言ブロック）表示 → 点線ノード承認 → 6 レーンハイライト → Export Bridge プレビュー＆プリフライト Error 0 件 → リロード後復元をブラウザ上で確認すること。

- UI Design Rule: Avoid unnecessary secondary labels and descriptions. Let the layout do the explaining.
- Before calling any UI phase done, run `npx github:AdrianKrebs/design-slop-cop <local-url>` against the running app and fix any AI-slop findings.
