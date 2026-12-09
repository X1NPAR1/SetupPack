# Architecture

| Project | Responsibility |
|---|---|
| SetupPack.Core | Models, `ITweak`, system abstractions (`IRegistry`, `IServiceController`, `IProcessRunner`), JSON catalog loading |
| SetupPack.Detection | OS edition/build (RtlGetVersion + registry + WMI, build ≥ 22000 ⇒ Windows 11), CPU/GPU/RAM/disk/display/battery, missing runtime detection |
| SetupPack.Backup | System restore points, SQLite change journal, `.reg` export, driver export (pnputil), winget export |
| SetupPack.Installer | winget wrapper, dependency ordering (topological sort), queue with progress/speed/ETA |
| SetupPack.Tweaks | Generic tweak engine (registry/service/powercfg/command), profiles, apply → verify → revert |
| SetupPack.Performance | PresentMon (ETW, no injection) sessions, FPS statistics (avg, 1% / 0.1% low), rule-based bottleneck analysis |
| SetupPack.Reporting | HTML result/session reports |
| SetupPack.App | WPF MVVM UI, wizard, bottom progress bar, results screen, tray icon |

Flow: Detect → Backup (restore point + journal) → Missing runtimes / apps → Profile → Preview → Apply (+verify) → Results report. "Revert all" replays the journal in reverse order.
