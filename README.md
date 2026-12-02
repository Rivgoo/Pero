<div align="center">

<h1>🪶 Pero</h1>

<p>
  <strong>Offline-first Ukrainian proofreading and linguistic analysis engine running locally in your browser via .NET WebAssembly.</strong>
</p>

<p>
  <a href="https://github.com/Rivgoo/Pero/actions/workflows/ci-build-check.yml">
    <img src="https://img.shields.io/github/actions/workflow/status/Rivgoo/Pero/ci-build-check.yml?branch=main&style=flat-square&label=CI" alt="CI Status" />
  </a>
  <a href="https://github.com/Rivgoo/Pero/releases">
    <img src="https://img.shields.io/github/v/release/Rivgoo/Pero?style=flat-square&color=E86A33" alt="Latest Release" />
  </a>
  <img src="https://img.shields.io/badge/.NET-11.0%20WASM-512BD4?style=flat-square&logo=dotnet&logoColor=white" alt=".NET 11 WASM" />
  <img src="https://img.shields.io/badge/TypeScript-5.9-3178C6?style=flat-square&logo=typescript&logoColor=white" alt="TypeScript" />
  <img src="https://img.shields.io/badge/Manifest-V3-4285F4?style=flat-square&logo=googlechrome&logoColor=white" alt="Chrome Manifest V3" />
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/License-PolyForm%20Noncommercial%201.0-lightgrey?style=flat-square" alt="License" />
  </a>
</p>

<p>
  <a href="#-what-pero-checks">Features</a> &nbsp;·&nbsp;
  <a href="#-installation">Installation</a> &nbsp;·&nbsp;
  <a href="#-built-in-workbench">Workbench</a> &nbsp;·&nbsp;
  <a href="#-architecture">Architecture</a> &nbsp;·&nbsp;
  <a href="#-development">Development</a> &nbsp;·&nbsp;
  <a href="#-license">License</a>
</p>

</div>

---

Pero is a Chromium browser extension (Manifest V3) for real-time Ukrainian (`uk-UA`) spellchecking, morphosyntactic grammar validation, punctuation (Правопис 2019), and typography.

> [!IMPORTANT]
> **100% Local & Private:** Your text never leaves your device. The entire linguistic engine—compiled finite-state morphological dictionary, N-gram language model, and syntactic parser—runs locally inside an isolated `.NET 11` WebAssembly worker. Zero cloud APIs, zero accounts, zero telemetry.

---

## ✨ What Pero Checks

Pero ships with **83 Ukrainian rules** organized into 7 diagnostic categories:

| Category | Rules | Examples of What It Catches |
| :--- | :---: | :--- |
| 🔴 **Spelling** | `3` | Typos, keyboard slips, elongations (`привіііт`), anagrams, missing apostrophes/soft signs, unknown words, and contextual real-word errors (`на знаю` → `не знаю`). |
| 🟠 **Grammar** | `7` | Preposition case government (`без книга` → `без книги`), adjective–noun agreement, numeral agreement, subject–verb concord, modal infinitives (`треба читаю` → `треба читати`), and accidental word/phrase duplications. |
| 🔵 **Punctuation** | `34` | Subordinate and adversative clauses, parentheticals and false-friend particles (`навіть,`), vocatives, participial/gerundial detachment, predicate dashes, direct speech formatting, quote/parenthesis mark placement, and spacing around punctuation. |
| 📐 **Typography & Numbers** | `16` | En-dash numeric ranges (`10-20` → `10–20`), ordinal endings (`5-ого` → `5-го`), unit/percent spacing, Cyrillic Roman numerals (`ХХІ` → `XXI`), em-dashes, and unmatched brackets/quotes. |
| ␣ **Word Boundaries & Spacing** | `8` | Glued words, CamelCase joins, shifted space boundaries (`вм істі` → `в місті`), split words, prefix/suffix stutters, PDF line-break hyphenation, and extra/trailing spaces. |
| ⌨️ **Typing & Encoding Artifacts** | `9` | Wrong keyboard layout (`Ghbdtn` → `Привіт`), Russian layout intrusions (`ы`, `э`, `ъ`, `ё`), mixed Cyrillic/Latin homoglyphs, OCR/mobile digits (`сл0во`), CP1251/UTF-8 mojibake, HTML entity leaks (`&nbsp;`), and Latynka transliteration. |
| 🟣 **Style & Case** | `5` | Sentence-start capitalization, inverted/mixed case (`пРИВІТ`), accidental CapsLock runs, and excessive exclamation/question marks. |

### 🛡️ Non-Intrusive Browser Integration

- **Zero-DOM-Mutation Overlays:** Underlines, status indicators, and correction popovers render inside a single isolated Shadow DOM host (`<pero-overlay-root>`). Pero never modifies the host page's DOM structure, keeping rich-text editors (Gmail, Notion, Telegram Web, ProseMirror, Lexical, TipTap) and native `Ctrl+Z` undo intact.
- **Automatic Sensitive Field Protection:** Password, email, phone, OTP, credit card (`autocomplete`), search, and code editor fields (Monaco, CodeMirror, Ace, xterm) are automatically skipped.
- **Granular Control:** Disable Pero globally, per host/domain, or per individual text field (for the current session or persistently).

---

## 📦 Installation

Pero is distributed as an unpacked Chromium extension via GitHub Releases.

1. Download the latest `Pero_vX.X.X.zip` archive from the **[Releases page](https://github.com/Rivgoo/Pero/releases)**.
2. Extract the archive to a permanent folder on your machine (e.g., `Pero_v0.2.15`).
3. Open `chrome://extensions` in Chrome, Edge, Brave, or another Chromium-based browser.
4. Enable **Developer mode** (toggle in the top-right corner).
5. Click **Load unpacked** and select the extracted `Pero_vX.X.X` folder.

---

## 🧰 Built-in Workbench

Click the Pero toolbar icon to access the popup controls or open the full **Workbench** tab:

| View | Description |
| :--- | :--- |
| 📊 **Dashboard** | Live dictionary/N-gram statistics, active rule coverage by category, and a local quick-check playground. |
| 🔬 **Pipeline Inspector** | Step-by-step diagnostic debugger exposing raw vs. normalized `SourceMap` offset anchors, pre-tokenized protected entities (URLs, emails, code blocks), token morphology, sweep-line arbitration (suppressed diagnostics), 9-feature spell-check energy breakdowns, and per-stage millisecond telemetry. |
| 📚 **Morphology Explorer** | Instant Ukrainian word lookup with full declension and conjugation paradigm matrices (`Case × Number` for nouns/adjectives; `Tense × Person/Gender` for verbs). |
| ⚙️ **Settings** | Toggle any of the 83 rules or override severities, manage your personal dictionary (`.txt`/`.json` import & export), configure site/field exclusions, and switch between light (*Archival Paper*) and dark (*Graphite Ink*) themes. |

---

## 🏗️ Architecture

Pero is structured as a two-part monorepo: a host-agnostic C# / `.NET 11` NLP engine compiled to WebAssembly (`source/pero-engine`) and a TypeScript / React Manifest V3 browser extension (`source/pero-browser`).

```text
┌────────────────────────────────────────────────────────────────────────────┐
│ Web Page (Content Script — Vanilla TS, zero React overhead)                │
│  Target Adapters (<textarea>, <input>, contenteditable)                    │
│  4-Tier Eligibility Classifier · Delta Sync Coordinator · Shadow DOM UI    │
└───────────────────────────────────┬────────────────────────────────────────┘
                                    │ chrome.runtime messaging
┌───────────────────────────────────▼────────────────────────────────────────┐
│ MV3 Service Worker (MessageBroker + OffscreenManager)                      │
│  Lifecycle routing · 5-min idle shutdown via chrome.alarms                 │
└───────────────────────────────────┬────────────────────────────────────────┘
                                    │
┌───────────────────────────────────▼────────────────────────────────────────┐
│ MV3 Offscreen Document (WasmLoader + RequestScheduler)                     │
│  .NET 11 AOT WebAssembly Host (Pero.WasmHost -> Pero.Host.Json)            │
│  ┌──────────────────────────────────────────────────────────────────────┐  │
│  │ Pero.Engine + Pero.Languages.Uk_UA                                   │  │
│  │  1. Normalization + Lossless UTF-16 SourceMap                        │  │
│  │  2. Pre-Tokenization (ReDoS-safe code/URL/email/entity shielding)    │  │
│  │  3. Ukrainian Lexer + Compound Resolver + Document Structure Builder │  │
│  │  4. Morphology: FST Lookup -> Shallow Chunker -> AC-3 Disambiguator  │  │
│  │     -> UPAS MWE Signal Tagger & Clause/Delimiter Topology Parser     │  │
│  │  5. Pre-Spelling Analyzers (Artifacts, Layout, Word Boundaries)      │  │
│  │  6. 6-Tier Spellchecker + 9-Feature Log-Linear Ranker + Real-Word    │  │
│  │  7. Post-Spelling Analyzers (Morphosyntax, UPAS Punctuation, Style)  │  │
│  │  8. O(M log M) Sweep-Line Diagnostic Arbiter -> Raw Offset Projection│  │
│  └──────────────────────────────────────────────────────────────────────┘  │
└────────────────────────────────────────────────────────────────────────────┘
```

### ⚙️ Engine Highlights

- **Custom Compressed Binary Formats (`Pero.Formats`):**
  - `.perodic` (v2): Minimal acyclic FST (DAWG) storing both forward surface-form lookups and reverse lemma-to-paradigm tables, Deflate-compressed and IEEE CRC-32 verified.
  - `.perongram` (v2): Bucketed 48-bit MurmurHash3 bigram and trigram language model with quantized logarithmic scores.
  - `.peroanagram` (v1): Sorted-character signature index for `O(1)` multi-character permutation recovery.
- **6-Tier Spellchecker:** Combines a zero-allocation signal classifier, run-length elongation collapsing, anagram lookup with Kendall-Tau inversion scoring, keyboard hand-shift probing, syllable stutter recovery, kinematics-weighted SymSpell, FST subsequence omission solving, 2D Viterbi word segmentation, and a 9-feature log-linear ranker with graceful abstention on keyboard mash.
- **Incremental Delta Analysis:** Client and engine synchronize edits via FNV-1a32 verified deltas. Documents are partitioned into shift-invariant paragraph chunks (with `±1` sentence dirty-window caching for large paragraphs) and evaluated under a 35 ms viewport-prioritized time budget.
- **AOT & Trimming Safe:** All JSON transport (`Pero.Host.Json`) and linguistic asset loaders use compile-time `System.Text.Json` source generation with zero runtime reflection.

---

## 🛠️ Development

### Prerequisites

- **[.NET 11.0 SDK](https://dotnet.microsoft.com/)** with the WebAssembly workload:
  ```bash
  dotnet workload install wasm-tools
  ```
- **[Node.js 20+](https://nodejs.org/)** (with `npm`)

### Setup & Build

```bash
git clone https://github.com/Rivgoo/Pero.git
cd Pero
npm install
```

Build the full `.NET` WASM engine and bundle the browser extension:

```bash
npm run build
```

> [!TIP]
> The compiled unpacked extension is written to **`source/pero-browser/dist`**. Load that directory in `chrome://extensions` via **Load unpacked**.

### Watch Mode

```bash
npm run dev
```

Runs `dotnet watch` on `Pero.WasmHost`, syncs updated WASM artifacts into `source/pero-browser/public/wasm/`, and rebuilds the extension with Vite on every change.

### Running Tests

```bash
# .NET Engine unit tests, Ukrainian linguistic benchmarks, and Architecture Fitness Gates
dotnet test ./source/pero-engine/PeroEngine.slnx -c Release

# Browser extension unit tests (Vitest)
npm run test -w pero-browser

# TypeScript type-checking
npm run typecheck -w pero-browser
```

<details>
<summary><strong>📂 Repository Layout</strong></summary>

```text
Pero/
├── .github/workflows/          # CI verification and automated GitHub Releases
├── source/
│   ├── pero-browser/           # Manifest V3 extension (TypeScript, React 19, Vite 7)
│   │   ├── public/             # manifest.json, content-loader, theme-init
│   │   └── src/
│   │       ├── app/            # Workbench UI (Dashboard, Inspector, Morphology, Settings)
│   │       ├── background/     # Service Worker, MessageBroker, OffscreenManager
│   │       ├── content/        # Zero-React adapters, eligibility classifier, Shadow DOM UI
│   │       ├── core/           # EngineClient, WasmLoader, StorageRepository, i18n presenters
│   │       ├── offscreen/      # Offscreen WASM host & request scheduler
│   │       ├── popup/          # Toolbar popup UI
│   │       └── shared/         # Contracts, design tokens, text/URL/color utilities
│   └── pero-engine/            # .NET 11 / C# 15 NLP Engine
│       ├── src/
│       │   ├── Pero.Core/      # Domain models, Result pattern, pipeline contracts
│       │   ├── Pero.Formats/   # Binary headers, CRC-32, MurmurHash3, N-gram/Anagram hashers
│       │   ├── Pero.Engine/    # Pipeline, FST/N-gram readers, incremental engine, spellchecker
│       │   ├── Pero.Host.Json/ # Source-generated JSON Anti-Corruption Layer
│       │   ├── Pero.WasmHost/  # WebAssembly JSExport shim
│       │   ├── Pero.Tools.Compiler/ # Offline FST, N-gram, and Anagram binary compilers
│       │   └── languages/
│       │       ├── Pero.Languages.Uk_UA/               # Ukrainian pack (83 rules, AC-3, UPAS)
│       │       └── Pero.Languages.Uk_UA.Tools.Console/ # Interactive CLI for building assets
│       └── tests/              # Unit, integration, golden, benchmark, and architecture tests
└── package.json                # Root workspace orchestration scripts
```

</details>

---

## 📄 License

Copyright Pavlo Panko. Licensed under the **[PolyForm Noncommercial License 1.0.0](LICENSE)**.