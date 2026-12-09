# Test report

Date: 2026-12-09 · Machine: Windows 10 Pro 22H2 (19045), Ryzen / ASUS PRIME B450M-K II, 2 displays (165 Hz, 320 Hz)

## Automated (`dotnet test`) — 82 / 82 passed (v2.73.2)

| Area | What is covered |
|---|---|
| Detection | Windows 11 shown as "Windows 10" in the registry (build ≥ 22000), editions (Home/Pro/LTSC/Education), version names from build, XMP heuristic, health warnings, GPU vendor |
| Journal | Record, reverse-order replay, mark reverted |
| Installer | Dependency topological sort, cycle rejection, progress %/speed/ETA (EMA), winget progress parsing (KB/MB/GB/%), exit-code classification, queue skip/retry/fail, catalog consistency, real-world display-name detection (VC++ v14, Temurin JDK/JRE, .NET Desktop Runtime), no version/arch confusion |
| Process runner | `\r`-separated progress lines |
| Tweaks | Catalog validity (unique IDs, TR/EN text, high risk ⇒ expert, never touches Defender/Update), **every registry/service/power tweak applied then reverted to the exact original state** (fake registry/SCM/powercfg), idempotency, incompatibility filtering, Ultimate plan duplication + revert, preview, locale-independent powercfg parsing |
| Performance | FPS avg / 1% low / 0.1% low / stutters vs hand calculation, CPU/GPU bottleneck, thermal, VRAM, background-process correlation, disk, refresh, power, old driver, healthy session ⇒ no findings, PresentMon CSV parsing |
| Reporting | Self-contained HTML, escaping |
| Drivers | Windows Update JSON parsing, GPU vendor → official tool mapping, problem-device codes, **real Windows Update driver search + device scan on this PC** |
| App profiles | GPU preference / compat flags / IFEO priority / QoS / Defender definitions, quoting, persistence, apply+revert round trip |
| Install location | `--location` passed per app, never for runtimes / Store apps / apps with fixed location |

## Real-system tests (this PC)

| Test | Result |
|---|---|
| Hardware/OS detection (`RealMachine`) | ✅ correct OS, CPU, RAM, 2 SSDs, displays at 165/320 Hz, power plan |
| Real winget install → detect → uninstall of 7-Zip (`SP_REAL=1`, elevated) | ✅ installed, detected, removed; progress 0 → 90 → 100 % from real download bytes |
| Real tweak round-trip, per-user tweaks (`SP_REAL=1`) | ✅ 10 tweaks applied/verified, all reverted, **21 values checked, diff = 0** |
| Real per-app profile (GPU preference + compatibility flags) on this PC | ✅ applied, reverted, snapshot identical |
| Real tweak round-trip including HKLM / services / power (`SP_REAL_ADMIN=1`) | ⏳ needs one UAC approval (user was away) |
| Setup install → run → uninstall | ⏳ needs one UAC approval |

## Bug found by testing

Runtime detection reported .NET Desktop Runtime 8/10 and VC++ 2015+ as missing on this PC. Cause: .NET registers its Uninstall entry as `SystemComponent=1` (was filtered out) and new VC++ builds are named "v14 Redistributable". Fixed and covered by tests.
