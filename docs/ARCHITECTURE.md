# Architecture

| Project | Responsibility |
|---|---|
| XNPForge.Core | Models, `ITweak`, system abstractions (`IRegistry`, `IServiceController`, `IProcessRunner`), JSON catalog loading |
| XNPForge.Detection | OS edition/build (RtlGetVersion + registry + WMI, build ≥ 22000 ⇒ Windows 11), CPU/GPU/RAM/disk/display/battery, missing runtime detection |
| XNPForge.Backup | System restore points, SQLite change journal, `.reg` export, driver export (pnputil), winget export |
| XNPForge.Installer | winget wrapper, dependency ordering (topological sort), queue with progress/speed/ETA |
| XNPForge.Tweaks | Generic tweak engine (registry/service/powercfg/command), profiles, apply → verify → revert |
| XNPForge.Performance | PresentMon (ETW, no injection) sessions, FPS statistics (avg, 1% / 0.1% low), rule-based bottleneck analysis |
| XNPForge.Reporting | HTML result/session reports |
| XNPForge.App | WPF MVVM UI, wizard, bottom progress bar, results screen, tray icon |

Flow: Detect → Backup (restore point + journal) → Missing runtimes / apps → Profile → Preview → Apply (+verify) → Results report. "Revert all" replays the journal in reverse order.
