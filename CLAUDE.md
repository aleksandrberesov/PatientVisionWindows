# PatientVision (Win) — notes for Claude Code

Bedside patient-monitor simulator (Philips IntelliVue-style, portrait). Part of the VLN simulation
environment: other VLN apps (NeoCryBaby, CardioSimulator) drive it over JSON-over-TCP.

## Layout
- `src/PatientVision.Core` — net8.0, no UI: `Domain/MonitorState.cs` (single model, defaults = concept
  screen), `Waveforms/` (engine, `SampleRing`, `SweepTrace`), `Alarms/`, `Network/`, `Localization/`.
- `src/PatientVision.App` — WinUI 3 + Win2D. The whole monitor is ONE `CanvasControl` drawn by
  `Rendering/MonitorRenderer` in a fixed 1080x1840 design space, scaled uniformly to the window.
- `tests/PatientVision.Core.Tests` — xunit.
- Shared with other platforms: `..\shared\i18n\*.json` (string catalog), `..\docs\spec\visual-spec.md`
  (layout contract), `..\docs\protocol\` (TCP protocol).

## Build / run
- `dotnet build src\PatientVision.App\PatientVision.App.csproj -c Debug -p:Platform=x64`
- `dotnet test tests\PatientVision.Core.Tests`
- Exe: `src\PatientVision.App\bin\x64\Debug\net8.0-windows10.0.19041.0\PatientVision.exe`
- Production: `.\tools\build-production.ps1` (clean Release + tests + self-contained publish, mirrored to
  `G:\Мой диск\PatientVision\WinVersion\Full`: the localized My Drive folder is auto-detected; `-OutputPath`
  overrides). It wraps `tools\build.ps1 -Publish`. It also copies the developer notes listed in `$deliveryDocs`
  (e.g. `..\docs\protocol\network-overview-ru.pdf`) to `G:\Мой диск\PatientVision\docs`, shared by all platforms
  (`-DocsPath` overrides).
- Toolchain is the dotnet CLI only (SDK 8.0.4xx, no Visual Studio). `LongPathsEnabled=0` on this
  machine: keep build paths short (never build from deep temp/worktree paths > ~120 chars).
- The machine-wide dotnet (`C:\Program Files\dotnet`) has runtimes only, no SDK: the SDK is the private
  `D:\VLN_Project\.tools\dotnet-8`. The `tools\` build scripts pick it up via `tools\dotnet-env.ps1`; before
  the plain `dotnet` commands above, run `. .\tools\dotnet-env.ps1` in the same PowerShell call.

## Verify visuals against the concept
- `.\tools\snapshot.ps1` renders the monitor headless (`PatientVision.exe --snapshot out.png`) and runs
  `tools\compare_concept.py`, which writes side-by-side / blend / diff images and per-region crops
  versus `..\Concept\concept_rectified.png` (the concept photo, perspective-corrected).
  The `corr` column (structural correlation at the photo's resolution) is the meaningful one: the
  photo is blurry and washed out, so raw colour differences stay high even for a perfect layout.
- `.\tools\goldens.ps1` renders the 10 scenario goldens into `..\docs\spec\golden\` (Android reference);
  `--snapshot-scenario NAME` renders one (`default`, `vtach`, `hypoxia`, `leads_off`, `nbp_measuring`,
  `audio_paused`, `privacy`, `standby`, `frozen`, `ru`).
- `.\tools\selftest.ps1` checks the real window: opens Main Setup and the HR setup on a schedule, captures
  the window with PrintWindow into `artifacts\selftest\`, and prints the frame log (must keep advancing).
- `python tools\pv_send.py ...` drives a running monitor over TCP (presets, NeoCryBaby vitals, CardioSimulator
  ECG emulation). Launch with `--bind 127.0.0.1 --port 15001 --port 15002` for local tests (no firewall prompt).
- Optionally verify interactive behaviour with App Clicker (`E:\Automation_projects\App_Clicker`);
  Win2D-drawn text is invisible to UIA, use its OCR assertions.

## Conventions
- C# MVVM-lite, CommunityToolkit.Mvvm where view models are needed; no DI container.
- Monitor colours/geometry live in `Rendering/MonitorLayout.cs` + `MonitorPalette.cs` only.
- Every UI string goes through `Strings.S(key, fallback)` with the key in `..\shared\i18n\en.json`.
- **Cross-platform parity & plans**: Every task/session that changes `Win/` behavior, features, protocol, or UI
  must also apply the corresponding change to `..\Android`, and save a general, platform-independent
  implementation plan in `..\docs\plans\YYYY-MM-DD_<snake_case>.md`. Keep `..\docs\plans\win\` strictly for
  Windows-specific implementation plans only.
