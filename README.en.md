<p align="center">
  <img src="assets/logo-lockup.png" width="420" alt="SetupPack">
</p>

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
  <img alt="Tests" src="https://img.shields.io/badge/tests-135%20passing-brightgreen">
</p>

---

SetupPack is a DriverPack-style "install everything at once" tool, but broader in scope, and **every change it makes can be undone**. It finds and installs missing runtimes, installs game launchers and everyday apps, turns off Windows clutter, and tunes CPU, GPU and network settings. While you play, it monitors FPS in the background and shows, with evidence, what is lowering it.

![Dashboard](docs/screenshots/en-dashboard.png)

## ✨ Features

| | |
|---|---|
| 🔍 **System detection** | Windows 10/11 version and edition (Home/Pro/LTSC…), build, CPU, GPU and driver age, RAM (**is XMP off?**), disks and health, displays (**is the right refresh rate selected?**) |
| 🧩 **Missing components** | Visual C++ 2005–2022 (x86/x64), .NET Desktop Runtime 8/10, DirectX, XNA, OpenAL and Java 8/17/21 are detected and installed automatically |
| 📦 **68 apps with their logos** | Steam, Epic Games, Riot (VALORANT), League of Legends, Discord, EA, Ubisoft, Battle.net, GOG, Xbox, Minecraft, Chrome, Firefox, **Brave, Opera GX**, Edge, Opera, Vivaldi, Tor, Spotify, OBS… **Select all / Clear** in every section. 6 bundles |
| 💾 **Storage estimate** | Download size, disk space needed and free space on the target drive. Warns when space is short |
| 📁 **Install location** | Install apps to any drive/folder (e.g. `D:\Games\Steam`). Runtimes and Store apps stay on the system drive |
| ⬇️ **Downloads page** | Steam-style: now downloading (big progress + speed graph), up next, completed, failed. Open it anywhere from the **Downloads** button in the middle of the bottom bar. History kept 3 days by default |
| 🖥️ **Drivers** | Detects the GPU (NVIDIA / AMD / Intel) and **pre-selects the vendor's official driver tool**. Lists devices without working drivers and **scans/installs Microsoft-signed drivers from Windows Update** |
| 🪄 **I just reinstalled Windows** | Fresh-PC wizard: essentials + GPU driver tool + Windows Update drivers + recommended tweaks are pre-selected, then a "You might also want" step lets you pick Steam, Discord, browsers and more from logo tiles |
| 🎮 **Game / app profiles** | Add a program from running apps or by choosing an EXE; per-app **high-performance GPU**, **fullscreen optimizations off**, **persistent high CPU/I-O priority**, **network priority (QoS DSCP 46)**, Defender exclusion, run as admin, DPI override. All revertible |
| ⏯️ **Download control** | Pause / resume, cancel one or all, **Move up**, **Start now**; realistic, smoothed ETA |
| 🔄 **App updates and uninstall** | Newer versions of installed programs (winget upgrade) are listed and updated in one click; uninstall from the app tile |
| 🚀 **Startup apps** | Turn programs that start with Windows on/off (same mechanism as Task Manager, revertible) |
| 🛠️ **One-click fixes** | Set a display left at low Hz to its maximum, fix Game DVR, clean disk, … straight from the warning |
| 📊 **Before / after comparison** | Compare two FPS sessions: average FPS, 1% / 0.1% low, frame time, stutters per minute (%) |
| 📦 **Profile transfer (.sppack)** | Selected apps, tweaks, game profiles and install location move to another PC |
| 🔄 **Auto-update** | Checks GitHub Releases, verifies SHA256, installs silently with your consent and restarts |
| ⚡ **Instant start** | Opens from the last scan and rescans in the background; single instance |
| 🧰 **Tools** | **Disk cleanup** (13 categories, real sizes), **DNS benchmark** (apply fastest), **ping / jitter / packet loss**, **internet speed test**, **large files**, **battery health**, **weekly automatic maintenance**, **HTML system report** |
| 🚀 **Game Booster** | Closes the background programs you pick and switches to High Performance; End restores the previous plan |
| ⚙️ **Settings** | Start with Windows, minimize to tray, notifications, default profile, install location, confirm before start, scan drivers at start-up, history length, auto FPS monitoring |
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

| Apps: popular tiles, select all, storage and install location | Downloads (Steam-style): now, up next, completed |
|---|---|
| ![Apps](docs/screenshots/en-apps.png) | ![Downloads](docs/screenshots/en-progress.png) |

| Drivers: GPU-vendor driver + Windows Update | Optimization profiles and preview |
|---|---|
| ![Drivers](docs/screenshots/en-drivers.png) | ![Optimization](docs/screenshots/en-optimize.png) |

| Result report | Performance and FPS analysis |
|---|---|
| ![Results](docs/screenshots/en-results.png) | ![Performance](docs/screenshots/en-performance.png) |

| Reinstalled-Windows wizard | Game / app profiles |
|---|---|
| ![Wizard](docs/screenshots/en-wizard2.png) | ![Games](docs/screenshots/en-games.png) |

| Tools | System info |
|---|---|
| ![Tools](docs/screenshots/en-tools.png) | ![System](docs/screenshots/en-system.png) |

| Settings | Game Booster and profiles |
|---|---|
| ![Settings](docs/screenshots/en-settings.png) | ![Games](docs/screenshots/en-games.png) |

> The "Demo Game" session on the performance screen is sample data generated for the screenshot. The progress screen was captured with a simulated install; in real use the values come from the winget download.

## 📥 Installation

1. Download **`SetupPack-Setup-2.76.0.exe`** from [Releases](https://github.com/X1NPAR1/SetupPack/releases/latest).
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
catalog/                 apps.json (68 apps), tweaks.json (38 tweaks), icons.json + appicons/ (logos)
installer/               Inno Setup script
```

Details: [ARCHITECTURE](docs/ARCHITECTURE.md) · [ADR](docs/ADR) · [TWEAKS](docs/TWEAKS.md) · [APPS](docs/APPS.md) · [SECURITY](docs/SECURITY.md) · [TEST_REPORT](docs/TEST_REPORT.md)

## 🔨 Build from source

```powershell
git clone https://github.com/X1NPAR1/SetupPack
cd SetupPack
dotnet test                 # 135 tests
./build.ps1                 # artifacts\SetupPack-Setup-1.0.0.exe
```

Requires the .NET 8 SDK (or newer) and Inno Setup 6 (`winget install JRSoftware.InnoSetup`).

## 🤝 Contributing

Adding an app or a tweak needs no code: add an entry to `catalog/apps.json` or `catalog/tweaks.json` and open a pull request. Include a description, a risk level and a source for every tweak.

## 📄 License

[MIT](LICENSE) © X1NPAR1. Logo designed in Figma. PresentMon © Intel (MIT), winget © Microsoft. App logos come from [Simple Icons](https://simpleicons.org) (CC0) and each project's own icon; trademarks belong to their owners.
