# Security / Güvenlik

## Threat model

| Threat | Mitigation |
|---|---|
| Elevation abuse | The app relaunches itself elevated only on user consent (UAC). There is no IPC endpoint and no "run arbitrary command" feature; only commands defined in the shipped catalog run. |
| Supply chain (downloads) | Apps are installed only through winget, which downloads from the manifest's official URL and checks the installer SHA256 before running it. PresentMon is downloaded from Intel's GitHub release and its Authenticode signer must contain "Intel". |
| Irreversible system damage | A restore point is required before any tweak; if it fails, tweaks are cancelled. Every change stores its previous value in a SQLite journal (`%ProgramData%\SetupPack\journal.db`) and a `.reg` export is taken. "Revert all" replays the journal newest-first. |
| Security downgrades | Windows Update and Defender are never disabled. VBS/HVCI and MPO tweaks are expert-only, red-labelled, and off by default. |
| Anti-cheat | FPS is measured with PresentMon (ETW). Nothing is injected into games; no overlay hooks. |
| Privacy | SetupPack sends no telemetry. Session data and reports stay on the PC. |

## Code signing

Release builds are **not code-signed** yet, so Windows SmartScreen may show "Windows protected your PC". Choose *More info → Run anyway*, or build from source with `build.ps1`.

## Reporting a vulnerability

Open a private security advisory on GitHub: https://github.com/X1NPAR1/SetupPack/security/advisories
