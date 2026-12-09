<p align="center">
  <img src="assets/icon.png" width="96" alt="SetupPack logo">
</p>

<h1 align="center">SetupPack</h1>

<p align="center">
  <b>Install · Prepare · Boost</b><br>
  Open-source setup and optimization tool that gets a new or freshly formatted Windows PC ready in one click.
</p>

<p align="center">
  <a href="README.md">🇹🇷 Türkçe</a> · 🇬🇧 English
</p>

<p align="center">
  <img alt="Windows 10/11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6?logo=windows">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8-512BD4?logo=dotnet">
  <img alt="License MIT" src="https://img.shields.io/badge/license-MIT-green">
  <img alt="Tests" src="https://img.shields.io/badge/tests-68%20passing-brightgreen">
</p>

---

SetupPack is a DriverPack-style "install everything at once" tool, but broader in scope, and **every change it makes can be undone**. It finds and installs missing runtimes, installs game launchers and everyday apps, turns off Windows clutter, and tunes CPU, GPU and network settings. While you play, it monitors FPS in the background and shows, with evidence, what is lowering it.

![Dashboard](docs/screenshots/en-dashboard.png)

## ✨ Features

| | |
|---|---|
| 🔍 **System detection** | Windows 10/11 version and edition (Home/Pro/LTSC…), build, CPU, GPU and driver age, RAM (**is XMP off?**), disks and health, displays (**is the right refresh rate selected?**) |
| 🧩 **Missing components** | Visual C++ 2005–2022 (x86/x64), .NET Desktop Runtime 8/10, DirectX, XNA, OpenAL and Java 8/17/21 are detected and installed automatically |
| 📦 **59 apps, 6 bundles** | Steam, Epic, EA, Ubisoft, Battle.net, GOG, Discord, browsers, OBS, 7-Zip, VS Code… Bundles: Gamer, Minecraft, Streamer, Office, Developer, Minimal |
| 📊 **Bottom progress bar** | A full-width bar at the bottom of the window that fills left to right: **%**, downloaded/total MB, **speed (MB/s)**, **estimated time remaining**, current step and item |
| 🚀 **CPU boost** | Ultimate/High Performance power plan, core parking off, minimum processor state, foreground priority, MMCSS game priority |
| 🎮 **GPU boost** | HAGS, windowed-game optimizations, Game Mode, Game DVR off, PCIe power management off |
| 🌐 **Network boost** | Fast DNS (Cloudflare), NIC power saving off, Delivery Optimization P2P off, NetworkThrottlingIndex |
| 🧹 **Windows clutter** | Minimum telemetry; advertising ID, suggestions and sponsored apps, Bing search, Widgets, Copilot, background apps and unneeded services turned off |
| 📈 **FPS monitoring** | Built on PresentMon (Intel, ETW): **no injection, anti-cheat safe**. Shows average FPS, 1% / 0.1% lows and stutter count. Detects CPU/GPU bottlenecks, thermal throttling, VRAM, background processes, disk and refresh-rate problems |
| 🛟 **Safety net** | A system restore point and a `.reg` backup are taken before any change, and every change is written to a SQLite journal. **Revert everything in one click** |
| 🧾 **Result report** | Everything installed, every setting changed (before → after), skipped items, errors and backups. Also saved as HTML |
| 🌍 **Turkish / English** | The UI is bilingual |

## 📸 Screenshots

| Installing missing components (bottom progress bar) | Optimization profiles and preview |
|---|---|
| ![Progress](docs/screenshots/en-progress.png) | ![Optimization](docs/screenshots/en-optimize.png) |

| Result report | Performance and FPS analysis |
|---|---|
| ![Results](docs/screenshots/en-results.png) | ![Performance](docs/screenshots/en-performance.png) |

| System info | Missing components and apps |
|---|---|
| ![System](docs/screenshots/en-system.png) | ![Apps](docs/screenshots/en-apps.png) |

| Backups and undo | Settings |
|---|---|
| ![Backups](docs/screenshots/en-backup.png) | ![Settings](docs/screenshots/en-settings.png) |

> The "Demo Game" session on the performance screen is sample data generated for the screenshot. The progress screen was captured with a simulated install; in real use the values come from the winget download.

## 📥 Installation

1. Download **`SetupPack-Setup-x.y.z.exe`** from [Releases](https://github.com/X1NPAR1/SetupPack/releases/latest).
2. Run the installer. SetupPack only runs when installed this way; there is no portable build.
3. Start SetupPack. It asks for administrator permission (UAC) to change the system.

> The installer is not code-signed yet, so Windows SmartScreen may warn you: **More info → Run anyway**.

**Requirements:** Windows 10 1809+ or Windows 11 (x64) and winget (App Installer). No .NET install is needed; the app ships its own runtime.

## 🧭 Usage

1. **Dashboard → One-Click Setup:** pick a profile (Maximum Performance / Balanced / Quality / Laptop) and start.
2. SetupPack runs **restore point → registry backup → missing runtimes and apps → optimizations → report**, in that order.
3. The **Results** screen shows what was installed, which settings changed from what to what, and what was skipped.
4. If you don't like something, **Backups → Revert all** puts everything back.

## 🛡️ Principles

- **Windows Update and Defender are never disabled.** Updates are only set not to auto-restart while you are signed in.
- **No license or activation bypass, cracks or KMS.**
- Security-lowering tweaks (VBS/HVCI, MPO) are **expert-only**, red-labelled and off by default.
- No unproven claims like "magic FPS boost". Every tweak documents what it does and its risk level ([docs/TWEAKS.md](docs/TWEAKS.md)).
- **No data leaves your PC.**

## 🏗️ Architecture

```
src/
  SetupPack.Core         models, abstractions (IRegistry, IServiceController, IProcessRunner)
  SetupPack.Detection    OS and hardware detection, health warnings
  SetupPack.Backup       restore points, SQLite change journal, .reg / driver / app-list backups
  SetupPack.Installer    winget, dependency ordering, progress / speed / ETA
  SetupPack.Tweaks       apply → verify → revert engine
  SetupPack.Performance  PresentMon, FPS statistics, bottleneck analysis
  SetupPack.Reporting    HTML report
  SetupPack.App          WPF UI (MVVM)
catalog/                 apps.json (59 apps), tweaks.json (38 tweaks)
installer/               Inno Setup script
```

Details: [ARCHITECTURE](docs/ARCHITECTURE.md) · [ADR](docs/ADR) · [TWEAKS](docs/TWEAKS.md) · [APPS](docs/APPS.md) · [SECURITY](docs/SECURITY.md) · [TEST_REPORT](docs/TEST_REPORT.md)

## 🔨 Build from source

```powershell
git clone https://github.com/X1NPAR1/SetupPack
cd SetupPack
dotnet test                 # 68 tests
./build.ps1                 # artifacts\SetupPack-Setup-1.0.0.exe
```

Requires the .NET 8 SDK (or newer) and Inno Setup 6 (`winget install JRSoftware.InnoSetup`).

## 🤝 Contributing

Adding an app or a tweak needs no code: add an entry to `catalog/apps.json` or `catalog/tweaks.json` and open a pull request. Include a description, a risk level and a source for every tweak.

## 📄 License

[MIT](LICENSE) © X1NPAR1. PresentMon © Intel (MIT), winget © Microsoft.
