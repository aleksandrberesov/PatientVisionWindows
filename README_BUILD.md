# PatientVision (Win) — build, run, verify

## Checkout
This repository is the `Win/` folder of the [PatientVision](https://github.com/aleksandrberesov/PatientVision) tree.
Clone it as `PatientVision\Win`, next to `shared\`, `Concept\` and `docs\`. The build embeds the string catalog from
`..\shared\i18n` and fails without it; the verification and delivery scripts also read `..\Concept` and `..\docs`.

## Requirements
- Windows 10 1809+ / Windows 11 (x64; ARM64 and x86 build too)
- .NET 8 SDK (8.0.4xx). No Visual Studio needed — everything builds with the `dotnet` CLI.
  The `tools\` scripts use the SDK on PATH when it has an 8.0 SDK, otherwise the private VLN toolchain
  `D:\VLN_Project\.tools\dotnet-8` (SDK, CLI home and NuGet caches all under `.tools`). For plain `dotnet`
  commands in a shell, dot-source the same selection first: `. .\tools\dotnet-env.ps1`.
- Python 3.10+ with Pillow, only for the visual comparison tools.

## Build and test
```powershell
.\tools\build.ps1                              # Debug build + unit tests
.\tools\build.ps1 -Configuration Release -Publish   # self-contained publish -> artifacts\publish\PatientVision.exe
.\tools\build-and-run.ps1                      # Debug build and launch
.\run.bat                                      # launch the last publish (or the Debug build)
.\tools\build-production.ps1                   # clean Release build + tests -> <My Drive>\PatientVision\WinVersion\Full
```

`build-production.ps1` is the release path: clean self-contained x64 Release build, unit tests, then a mirror
of the publish output into the delivery folder (`-OutputPath` to change it, `-SkipTests` to skip the tests).
The default delivery folder is on Google Drive. Its My Drive folder is named in the Windows display language
(`G:\Мой диск` on a Russian system), so the script looks it up: the drive labelled "Google Drive", and on it
the top-level folder that already holds `PatientVision\`, else `My Drive`.
The delivery folder is only touched after build and tests pass; a non-empty folder that does not already hold
`PatientVision.exe` is refused unless `-Force` is given.

## Command line
| Option | Meaning |
|---|---|
| `--fullscreen` | start full screen (F11 toggles, Esc leaves) |
| `--kiosk` | full screen, always on top, Esc disabled |
| `--port N` | listening port, repeatable (default 5001, 5002, 8080) |
| `--bind ADDRESS` | listening address (default 0.0.0.0; `127.0.0.1` = this PC only) |
| `--lang TAG` | UI language (`en`, `ru`, …) |
| `--snapshot PATH` | render one frame headless (1080×1840 PNG) and exit |
| `--snapshot-seconds S` | simulated seconds before the snapshot (default 30) |
| `--snapshot-scale K` | snapshot pixel scale (default 1) |

Keys: **F11** full screen, **Esc** leave full screen, **F** freeze waves. Click/tap a SmartKey to use it,
a numeric to open its setup.

## Driving the monitor
PatientVision is the monitor server of the VLN environment (protocol: `..\docs\protocol\tcp-protocol.md`).
- CardioSimulator: Settings → server IP = this PC, port 5001 (or 8080).
- NeoCryBaby: `%LOCALAPPDATA%\NeoCryBaby\prefs.json` → `tcp_host` = this PC, `tcp_port` 5002 (or 8080), or
  use relay mode to keep the robot connected.
- Scripts / quick tests: `python tools\pv_send.py --help` (presets, vitals, ECG emulation, raw JSON).

The first launch that listens on 0.0.0.0 shows the Windows Firewall prompt; allow private networks.

## Verify against the concept
```powershell
.\tools\snapshot.ps1     # headless render + comparison with ..\Concept\concept_rectified.png
```
Writes `artifacts\snapshot\{snapshot,side_by_side,blend,diff}.png`, per-region crops in `regions\`, and a
per-region difference table.

## Data
`%LOCALAPPDATA%\PatientVision\`: `prefs.json` (settings), `crash.log`, `snapshot-error.log`.
