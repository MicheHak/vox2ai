# Vox2AI — offline voice dictation for Windows, with optional AI

Press a hotkey, speak, and the text is typed into whatever application has focus.
Speech recognition runs entirely on your PC; AI rewriting is an opt-in extra.

[![CI](https://github.com/MicheHak/vox2ai/actions/workflows/ci.yml/badge.svg)](https://github.com/MicheHak/vox2ai/actions/workflows/ci.yml)
[![License: PolyForm Strict 1.0.0](https://img.shields.io/badge/license-PolyForm%20Strict%201.0.0-blue)](LICENSE)

<p align="center">
  <img src="docs/media/demo.gif" width="640" alt="The Vox2AI dictation badge going through its states: listening, speaking with a live text preview, decoding, then text delivered">
</p>
<p align="center"><sub>The real dictation badge (French labels) driven through its actual states: listening, speaking
with live preview, decoding, text delivered. Rendered offscreen from the app's own WPF code with scripted
text and a synthetic microphone level, not a screen recording of a dictation.</sub></p>

Solo project: product, specification, architecture and code, built with AI coding agents
working from a written spec ([how](#how-this-project-is-built--spec-driven-agent-assisted)).
Vox2AI was previously called **VoxLocal**: the project file, the executable (`VoxLocal.exe`)
and the C# namespaces still use the old name.

## What it does

- **Dictate anywhere.** A global hotkey (`Ctrl + ²` by default) starts dictation; a floating
  badge shows live previews while you speak; the final text is pasted into the focused window.
  Dictation stops on the hotkey or after 2 s of silence (55 s cap); `Esc` cancels.
- **Offline transcription.** NVIDIA Parakeet TDT 0.6B v3 (int8) through sherpa-onnx, CPU only.
  25 European languages with automatic detection; punctuation and casing come from the model.
- **Personal vocabulary** (fuzzy corrections for jargon and franglais), hesitation filtering,
  and a **continuous dictation** mode that delivers sentence by sentence.
- **Optional AI, off by default**, with the user's own API key (Anthropic or an
  OpenAI-compatible service): rewrite a selection or a note from a spoken instruction, ask a
  dictated question (optionally with a clipboard image), auto-correct each dictation, have the
  answer read aloud (OpenAI preset).
- **Local MCP server** (`ask_user`): a coding agent such as Claude Code can ask the user a
  question and receive a spoken answer.
- Tray app with a custom "Liquid Glass" WPF visual language, a 7-screen first-run onboarding,
  French and English UI, a light installer (the ~650 MB model downloads on first launch) and
  in-app delta updates.

<p align="center">
  <img src="docs/media/screenshot.png" width="480" alt="Vox2AI first-run onboarding, dictation trial screen in English with a sample transcription">
</p>
<p align="center"><sub>First-run onboarding, dictation trial screen (English UI, rendered offscreen from the app;
sample text).</sub></p>
## Engineering highlights

- **Audio pipeline tuned on a real microphone.** WASAPI capture → mono 16 kHz → automatic gain
  control → Silero VAD → segment decoding, plus a **full re-decode at the end of the session**.
  The AGC, the re-decode and the two-level silence detection (400 ms closes a segment, 2 s ends
  the dictation) each fix a defect measured with a real microphone and logged in the spec.
- **Privacy by construction.** Microphone audio is never written to disk and never leaves the
  machine; logs record lengths and durations, never transcribed text; clipboard writes carry
  the Windows exclusion formats (no Win+V history, no cloud sync). Network calls are limited to
  the model download, the update check (can be turned off) and the opt-in AI features.
- **Secrets.** API keys are encrypted with DPAPI, one file per provider, never stored in
  `settings.json`; a failed decryption means "no key", not a crash.
- **Hardened HTTP transport for AI providers.** HTTPS only (plain `http` only for a true
  loopback URI), credentials in URLs rejected, checked at load, in the UI and again right
  before sending; redirects refused; responses capped at 4 MiB.
- **Pluggable AI providers.** An `IAiProvider` contract with Anthropic and OpenAI-compatible
  implementations. Callers ask for a **capability** (`SupportsImages`, `SupportsSpeech`, …),
  never "is this Anthropic?". User text sent to a model is a delimited data block, never an
  instruction.
- **Explicit concurrency rules.** A lock-guarded state machine; never two concurrent calls on
  the same native recognizer; an immutable session id so the MCP broker can only cancel the
  session it owns; a native call that overruns is never disposed or "cancelled by timeout",
  the recognizer refuses new work instead.
- **1,500+ xUnit tests.** Every decision that sends something over the network or overwrites
  user text is a pure function under test, and the suite never touches the network, the
  microphone or an external process. Audit findings are closed by a test that fails when the
  defect is reintroduced.
- **Strict build.** Nullable reference types, `AnalysisLevel=latest-recommended`,
  `EnforceCodeStyleInBuild` and `TreatWarningsAsErrors` on both projects; SDK pinned by
  `global.json`, NuGet versions pinned.
- **Gated release pipeline.** Pushing a `vX.Y.Z` tag runs
  [`windows-release.yml`](.github/workflows/windows-release.yml): it checks the tag against the
  project version, reruns the tests, rebuilds the Velopack history from object storage, signs
  when a certificate is configured (an unsigned build needs an explicit opt-in **and** a
  password-protected site, which CI checks by expecting a 401), refuses to overwrite a
  published version with different bytes, then downloads the published installer again and
  compares its SHA-256. A real 1.4.0 → 1.4.1 in-place update has been verified.

## Architecture

`App.xaml.cs` is the composition root: it creates every service and wires the events.

```
HotkeyManager (message-only window, WM_HOTKEY, 250 ms debounce per hotkey)
  → App.ToggleDictation (remembers the foreground window = paste target)
    → TranscriptionSession                       ← central orchestrator
        AudioCapture: WASAPI → mono → 16 kHz → AGC (×15 max) → 60 s ring buffer
        Silero VAD: blocks of exactly 512 samples, segment closed after a 400 ms pause
        Segments → FIFO decoding ("final" recognizer); partial loop → badge previews
        End (hotkey / 2 s silence / 55 s) → full re-decode if ≤ 20 s of speech
        VocabularyService, then optional AI correction (fail-open)
    → HistoryService (always BEFORE pasting: dictated text is never lost)
    → TextInjector (STA thread: serialized clipboard + Ctrl+V, target re-validated)
BadgeWindow and the tray icon only listen to state changes and text events.
```

The full rationale, with the pitfalls that actually broke something, is in
[`windows/CLAUDE.md`](windows/CLAUDE.md) (French).

## Repository layout

| Path | Content |
|---|---|
| [`windows/`](windows/) | The product: C# 12 / .NET 8 / WPF app, xUnit tests, installer scripts, documentation |
| [`landing-page/`](landing-page/) | Public website: Laravel 13 / Blade, Tailwind CSS 4, Alpine.js, Vite, with HTTP tests |
| [`ios/`](ios/) | Placeholder for a future iOS app; no stack chosen yet |
| [`harness/`](harness/) | Autonomous agent loop used for implementation campaigns (vendored copy of a separate engine) |
| [`.claude/commands/`](.claude/commands/) | Claude Code commands that drive the harness lifecycle |
| [`.github/workflows/`](.github/workflows/) | CI and the Windows release pipeline |
| `CLAUDE.md`, `AGENTS.md` | Instructions read by coding agents (Claude Code, Codex) before touching the repo |

## Getting started

**Windows app** — requires Windows 10 1809+ x64 and the .NET 8 SDK (version pinned in
[`windows/global.json`](windows/global.json)). From the repository root:

```powershell
cd windows
dotnet restore VoxLocal.sln
dotnet build VoxLocal.csproj -c Release --no-restore
dotnet test Tests/VoxLocal.Tests.csproj
.\bin\Release\net8.0-windows\win-x64\VoxLocal.exe
```

On first launch the onboarding downloads the speech model from the sherpa-onnx releases.
Running the app also needs the Visual C++ Redistributable 2015-2022 (x64). Installer builds
and offline model setup: [`windows/BUILD.md`](windows/BUILD.md).

**Landing page** — PHP 8.4+, Composer, Node.js 22.12+; see
[`landing-page/README.md`](landing-page/README.md).

## Testing & CI

- `dotnet test windows/Tests/VoxLocal.Tests.csproj` runs the whole suite offline, with no
  microphone and no API key.
- `php artisan test` (from `landing-page/`) covers both languages, the remembered locale and
  the download redirect.
- [`ci.yml`](.github/workflows/ci.yml) builds and tests both products;
  [`windows-release.yml`](.github/workflows/windows-release.yml) publishes tagged releases.
- The harness has its own test bench (`harness/selftest.sh`, driven by a scripted fake agent)
  and a linter (`harness/lint.sh`).

## How this project is built — spec-driven, agent-assisted

**The spec comes first.** [`windows/docs/SPEC.md`](windows/docs/SPEC.md) (about 7,800 lines)
is normative. Code comments cite its sections (`§7.18.4`), and every changed decision is
logged in its **Annexe D** (now at entry 193): the spec is amended first, then the code,
never silently.

**Plans are frozen before implementation.** Each feature lot or audit gets a `PLAN-*.md`
whose decisions are frozen; a superseded plan keeps a header saying why (PLAN-26 was
cancelled the same day; a decision of PLAN-19 was dropped after a field test).

**Autonomous campaigns.** [`harness/`](harness/) turns a frozen plan into a task list and runs
a coding agent (Claude Code or Codex) **one task per turn**. The agent has no memory beyond
the repository files. After each turn the loop replays the test suite itself (never trusting
the agent), refuses a drop in the test count or a change to frozen files, and has a second,
read-only agent review the diff. A campaign is closed by a human review of its commits
(`/finish-harness-campaign`).

**Reading the history.** A commit titled `ia : <description> (§x.y) [O8]` was written by an AI
agent (95 of 274 commits at the time of writing); `[O8]` is the task id in the campaign's
`TODO.md` and `§x.y` the spec sections it implements.

**What verification caught.** The onboarding campaign (PLAN-31) closed 21 tasks and took the
suite from 1,087 to 1,381 green tests. An independent production review still judged the flow
not shippable: the tests exercised the classes, never their wiring, and 12 of 25 targeted
mutations survived. All 24 findings were fixed, each closed by a test that fails on the
reintroduced defect (1,381 → 1,524 tests), and the wiring contracts went into the spec
(§17.10, Annexe D 186, [`harness/PROGRESS.md`](harness/PROGRESS.md)).

**What stays human:** the spec and its arbitrations, architecture and trade-offs, freezing
plans, reviewing agent commits, and acceptance testing with a real microphone, real hotkeys
and real applications. What still awaits that testing is listed in
[`windows/docs/TODO.md`](windows/docs/TODO.md).

> [!WARNING]
> **Do not run `harness/` casually.** The loop runs Claude Code with
> `--dangerously-skip-permissions` (Codex with `approval_policy="never"`) and commits with
> `git add -A` without review. Its tool deny-list is a name-based refusal, **not a sandbox**.
> Only run it on a throwaway branch, inside a VM or container that holds no credentials you
> care about.

## Known trade-offs

- **No MVVM, no DI container.** A tray app made of non-activating glass windows, with
  `App.xaml.cs` as the composition root. Testability comes from extracting decisions into
  pure functions rather than from mocking frameworks.
- **French by project convention.** Comments, logs, spec, commit messages and test names are
  in French; user-visible strings live in `.resx` files (French and English), under French
  keys. Code identifiers (types, members, files) are in English: the last French ones, such as
  the onboarding classes, were renamed (`OnboardingFinish`, `OnboardingMicDevice`).
- **Memory for latency.** Two resident recognizers; the spec targets 1.1–1.4 GB of RAM.
- **Two installer chains.** Velopack is the distribution channel; the older Inno Setup script
  stays in the repo for legacy installs.
- **Still open before public launch:** Authenticode signing, the update rollback test, the
  model's reference hashes (the SHA-256 check is wired, the table is empty), and
  real-microphone acceptance of the latest lots. Dictated actions delegated to Claude Code
  keep read-only tools: write actions stay disabled until a preventive control exists.

## Documentation (French)

- [`windows/README.md`](windows/README.md) — product overview
- [`windows/CLAUDE.md`](windows/CLAUDE.md) — architecture, commands and verified pitfalls
- [`windows/BUILD.md`](windows/BUILD.md) — from source to installer
- [`windows/docs/README.md`](windows/docs/README.md) — index of the spec, plans, audits and journals
- [`windows/docs/SPEC.md`](windows/docs/SPEC.md) — the normative specification
- [`harness/README.md`](harness/README.md) — the agent loop engine
- [`landing-page/README.md`](landing-page/README.md) — the website

## License

**Source-available, not open source.** The code is published under the
[PolyForm Strict License 1.0.0](LICENSE); read it for what is and is not permitted. Vox2AI is a
commercial product: the name and logo are covered by [`TRADEMARKS.md`](TRADEMARKS.md), and
third-party components and model licenses are listed in
[`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
