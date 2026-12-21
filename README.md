# Trilogus

**English** | [日本語](README.ja.md)

**Three Amigos Wai-Gaya Driven Development (WDD) Studio** — an open-source, 100% client-side Blazor WebAssembly workbench for upstream requirement consensus and deterministic handoff to **ReqPipeline v2.3.1**.

- **Zero backend / zero database**: Runs entirely in the browser (`.NET 10` Blazor WebAssembly + `localStorage`) and connects directly to your local **Ollama** instance — or runs offline in built-in **Mock** mode.
- **AC-Stop boundary**: Stops cleanly at agreed **Achievement Criteria (`AC`)** backed by BDD test evidence (`TV` / `TS`), handing off error-free `KnowledgeGraphDocument` JSON (`Contract v1.3`) to downstream formal specification and verification tools.

> **日本語サマリ**: Trilogus は、ソフトウェアの確実性を高める 3 層プラットフォーム（**Trilogus → ReqPipeline → Specustos**）の最上流を担う OSS ツールです。共和制ローマの対話広場「**LOGUS**」で PO（議長）・**キケロ（Dev）**・**カトー（QA）** が対話し、6 レーン（`RAT`〜`TS`）で達成基準（AC）と検証根拠を合意形成したうえで、**Error 0 件保証の `KnowledgeGraphDocument` JSON** を ReqPipeline v2.3.1 へ引き渡します。完全クライアントサイド（Blazor WASM + `localStorage` + ローカル Ollama 直結）で動作し、Mock モードなら Ollama なしでも即座に試用できます。

---

## 3-Layer Platform Architecture

Trilogus is the upstream consensus layer of a three-layer software assurance platform:

```mermaid
flowchart LR
    subgraph L1["1. Upstream: Trilogus (This Repo)"]
        LOGUS["LOGUS Forum<br/>PO · Cicero (Dev) · Cato (QA)"] --> Map["6-Lane Traceability Map<br/>RAT → JRN → US → AC │ TV → TS"]
        Map --> Bridge["Export Bridge<br/>TS Distillation · Ownership Merge · Preflight Linter"]
    end

    subgraph L2["2. Midstream: ReqPipeline v2.3.1"]
        RP["EARS · Composite / Atomic Req<br/>BehaviorCatalog · FSM · Delta Spec Packet"]
    end

    subgraph L3["3. Downstream: Specustos (Z3)"]
        Z3["Formal Verification<br/>Consistency · Determinism · Reachability Gate"]
    end

    Bridge -->|"KnowledgeGraphDocument JSON<br/>(Contract v1.3, Error = 0)"| RP
    RP -.->|"Round-trip Base JSON<br/>(Ownership-based Merge)"| Bridge
    RP --> Z3
```

| Layer | Tool | Responsibility |
| :--- | :--- | :--- |
| **Upstream (Consensus)** | **Trilogus** | Natural-language Three Amigos dialogue in **LOGUS**, 6-lane consensus (`RAT` to `TS`), TS→AC evidence distillation, and preflight-verified JSON handoff (**AC-Stop**). |
| **Midstream (Formal Spec)** | **ReqPipeline v2.3.1** | Formalizes agreed ACs into EARS `Composite`/`Atomic` requirements, `BehaviorCatalog`, FSMs, and Delta Spec Packets. |
| **Downstream (Verification)** | **Specustos (Z3)** | Formally verifies specification consistency, completeness, determinism, and reachability with Z3. |

---

## Concept: LOGUS × 6-Lane WDD (AC-Stop)

### The LOGUS Forum (Three Amigos)
- **PO (Chair / Human)**: Sets goals, resolves ambiguity, and approves or rejects proposed cards.
- **Cicero (Dev AI)**: Clarifies user journeys (`JRN`), user stories (`US`), and achievement criteria (`AC`) against existing domain rules (RAG).
- **Cato (QA AI)**: Challenges optimistic assumptions and extracts boundary/exception viewpoints (`TV`) and Given/When/Then test specs (`TS`).

### 6-Lane Traceability Map
Trilogus intentionally omits `system_requirement` (`REQ`) to prevent premature design ("How") and ownership conflicts with ReqPipeline (`LINT-004`).

| Group | Lane | Kind | Stable ID | Handoff Target in ReqPipeline |
| :--- | :---: | :--- | :---: | :--- |
| **Core Handoff (1–4)** | 1 | `wish` | `RAT-###` | `rationales[]` |
| **Core Handoff (1–4)** | 2 | `journey_step` | `JRN-###` | `journeys[]` (frames & `initialStates`) |
| **Core Handoff (1–4)** | 3 | `user_story` | `US-###` | Context & Event/Glossary extraction source |
| **Core Handoff (1–4)** | 4 | `achievement_criterion` | `AC-###` | `achievementCriteria[]` |
| **Evidence (5–6)** | 5 | `test_viewpoint` | `TV-###` | Distilled into `AC.viewpointTags` & stamp |
| **Evidence (5–6)** | 6 | `test_spec` (BDD) | `TS-###` | Distilled into `AC.description` & `Event` hints |

Allowed transitions:
`wish --motivates--> journey_step --next_step--> journey_step --focuses_on--> user_story --derives_ac--> achievement_criterion --verifies--> test_viewpoint --refines_test--> test_spec`

---

## Quick Start

### Option A: Try Instantly on GitHub Pages (No Install)
Open the hosted Blazor WebAssembly app:

- **Live App**: `https://boxdate.github.io/Trilogues/`

The app starts in **Mock** mode by default with the built-in *Garbage Collection Guide* preset so you can test the entire workflow (LOGUS dialogue → proposed dashed cards → approval → Export Bridge) without any local setup. Switch the header toggle to **Ollama** whenever you want to connect to your local model.

### Option B: Run Locally with .NET 10

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/)

```bash
git clone https://github.com/boxdate/Trilogues.git
cd Trilogues
dotnet run --project src/Trilogus.Web
```

Open the displayed `http://localhost:<port>` URL in your browser.

### Connecting Local Ollama (Optional, Recommended for Real Dialogue)

1. **Create the custom `trilogus` model** using the bundled Modelfile:
   ```bash
   ollama create trilogus -f prompts/Modelfile.trilogus.txt
   ```
   *(Baseline tested on RTX 3060 12GB VRAM + 32GB RAM with `Qwen4-35B-A3B-ja-clean-GGUF` and `think: false`.)*

2. **Enable CORS on Ollama** so the browser-based Blazor WASM app can reach `http://localhost:11434`:
   ```bash
   sudo systemctl edit ollama
   ```
   Add the following under `[Service]` and restart:
   ```ini
   [Service]
   Environment="OLLAMA_ORIGINS=*"
   Environment="OLLAMA_FLASH_ATTENTION=1"
   Environment="OLLAMA_KV_CACHE_TYPE=q8_0"
   ```
   ```bash
   sudo systemctl restart ollama
   ```

3. In the Trilogus header, switch **Mock → Ollama**, confirm the endpoint (`http://localhost:11434`) and model (`trilogus`), and click **接続確認**.

---

## ReqPipeline v2.3.1 Integration Guide

### 1. Initial Handoff (AC-Stop)
1. Agree on `RAT` → `JRN` → `US` → `AC` and back each AC with `TV` / `TS` (BDD) cards, then approve all dashed proposals.
2. Click **Export** in the header to open **Export Bridge**.
3. Run **Glossary 抽出** (`[GLOSSARY]`) to generate ReqPipeline-compatible `Event` (`TERM-EVT-###`), `LifecycleState` (`TERM-LC-###`, Index 0 = initial state for `LINT-012`), `StateVariable` (`TERM-SV-###`), and shared `journeys[].initialStates`.
4. Verify **Error 0** in Step 3 (Preflight Linter + Bridge Quality Gate + Lateral Impact Preview), then download `{documentid}.v2.json`.
   - Initial exports guarantee `schemaVersion: "2.2"`, `language: "ja"`, `requirements: []`, `behaviorCatalog: []`, `escapeRecords: []`, `journeys[].steps: []`, `linkedCompositeIds: []`, and idempotent TS evidence stamps (`[Trilogus: TV-001, TV-002, TS-001..003]`).

### 2. Round-Trip Merge & Delta Mode (2nd Export Onward)
When specifications have evolved in ReqPipeline (`requirements`, `behaviorCatalog`, `journeys[].steps`, `AC.linkedCompositeIds`, `manualVerificationNote`, formal `glossary`):

1. Open **Export Bridge** and load the current ReqPipeline JSON via **JSON読込** (or click **往復サンプル読込** to test the built-in round-trip sample).
2. Trilogus automatically bumps the minor version (without a leading `v`, e.g., `0.1.0` → `0.2.0`) and preserves all ReqPipeline-owned collections, existing glossary terms, base-only `AC`/`JRN`/`RAT` entries, and unknown `[JsonExtensionData]` fields losslessly.
3. Import the merged `{documentid}.v2.json` into ReqPipeline v2.3.1's `SpecDiffEngine` / `ChangeImpactAnalyzer` to generate a **Delta Spec Packet**.

---

## Repository Structure

```text
Trilogues/
├── docs/
│   ├── trilogus_reqpipeline_contract.md   # Interface Contract v1.3 (SSOT)
│   └── trilogus_architecture_blueprint.md # Architecture & UI Blueprint
├── prompts/
│   └── Modelfile.trilogus.txt             # Custom Ollama Modelfile (5 modes)
├── prototype/
│   └── trilogus_ollama_studio.html        # Single-file HTML reference prototype (v1.4)
├── src/
│   ├── Trilogus.Core/                     # Pure C# domain, bridge, linting, prompts & presets
│   └── Trilogus.Web/                      # Blazor WebAssembly workbench UI
├── tests/
│   └── Trilogus.Core.Tests/               # xUnit golden, idempotency, merge & linter tests
└── .github/workflows/
    ├── ci.yml                             # Build & test CI on push / PR
    └── pages.yml                          # GitHub Pages Blazor WASM deployment
```

## Build & Test

```bash
dotnet build --configuration Release
dotnet test --configuration Release --verbosity normal
dotnet publish src/Trilogus.Web/Trilogus.Web.csproj --configuration Release
```

## License

This project is licensed under the [MIT License](LICENSE).
