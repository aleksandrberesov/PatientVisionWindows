# PatientVision (Win) — Workspace Rules

## Cross-Platform Parity & General Plan (Mandatory)

1. **Mirror changes to Android (`..\Android`).**
   Every task or session that changes behavior, features, protocol handling, waveforms, alarms, settings, rendering, or UI in `Win/` must also apply the equivalent change to the Android implementation in `..\Android` (and keep `..\shared\i18n\`, `..\docs\protocol\`, and `..\docs\spec\` in sync). Only strictly Windows-specific build/packaging plumbing is exempt.
2. **Save a platform-independent plan in `..\docs\plans\`.**
   Every such task/session must save a general, platform-independent implementation plan directly in `D:\VLN_Project\PatientVision\docs\plans\` as `..\docs\plans\YYYY-MM-DD_<snake_case>.md` (describing the design, behavior, and verification in platform-agnostic terms, plus a brief Win/Android checklist). Use `..\docs\plans\win\` strictly for Windows-specific implementation plans only.
