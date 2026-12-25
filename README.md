<div align="center">

<img src="Assets/logo.png" alt="antigravity-quota-tracker logo" width="112" height="112" />

# antigravity-quota-tracker

**A minimalist, native Windows system-tray & taskbar quota tracker for Google Antigravity's 7-day (`7D`) and 5-hour (`5H`) usage limits.**

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D6?style=flat-square&logo=windows)](https://microsoft.com/windows)
[![.NET](https://img.shields.io/badge/.NET-8.0%20WPF-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![Output](https://img.shields.io/badge/Single--File%20Exe-~300%20KB-38BDF8?style=flat-square)](https://github.com/angro-raja/antigravity-quota-tracker/releases)
[![License: MIT](https://img.shields.io/badge/License-MIT-8B5CF6?style=flat-square)](LICENSE)

</div>

---

## Overview

`antigravity-quota-tracker` runs quietly in the Windows system tray and renders **two standalone, circular progress-ring icon widgets** pinned at the top of your vertical taskbar (or top-left corner of the screen on horizontal taskbars):

- **Top ring (`7D`)** — Weekly rolling quota remaining
- **Bottom ring (`5H`)** — 5-hour rolling quota remaining

They are designed to look and feel like **two native minimalist apps pinned directly to the top of your taskbar** — no heavy card frame, no Alt+Tab clutter, zero focus stealing, and dynamic color + percentage updates powered by the official `agy usage --output-format json` CLI command.

---

## Preview

<p align="center">
  <img src="Assets/screenshot-taskbar.png" alt="AQT 7D and 5H circular ring widgets on vertical Windows taskbar" width="620" />
</p>

---

## Key Features

- **Dual Standalone Taskbar Rings** — Two independent frameless circular badges (`7D` on top, `5H` below) centered automatically on vertical Windows taskbars (`Shell_TrayWnd`), with full DPI awareness (100% / 125% / 150% / 200%).
- **Consistent App & Tray Icon** — System tray icon matches the `AQT.exe` Double Orbit Antigravity rainbow logo cleanly, while the `7D` and `5H` taskbar rings show live color-coded percentages.
- **Health-Aware Color Gradients**
  - Dark Green (`> 60%` remaining): `#16A34A → #15803D`
  - Dark Yellow (`41–60%` remaining): `#CA8A04 → #A16207`
  - Dark Orange (`21–40%` remaining): `#EA580C → #C2410C`
  - Dark Red (`≤ 20%` remaining): `#DC2626 → #991B1B`
- **Rich Hover Tooltip Cards** — Displays model group, remaining & used percentages, slim visual progress bar, exact reset countdown (`4d 16h`, `2h 36m`), and last refresh timestamp.
- **Official Data Source Only** — Polls `agy.exe usage --output-format json` in a hidden background process (`CreateNoWindow = true`, 15 s timeout). No scraping, no undocumented endpoints, no credential handling.
- **Instant Click-to-Refresh** — Left-click either ring icon to trigger an immediate refresh with a subtle pulse animation.
- **Shift+Drag Repositioning** — Hold `Shift` and drag either icon independently anywhere on screen (or disable *Dokitud taskbarile* in the tray menu). Positions persist automatically.
- **Click-Through Mode** — Optional Win32 `WS_EX_TRANSPARENT` pass-through so mouse clicks go straight through the icons to windows underneath.
- **Single-File Portable Executable** — Published as `AQT.exe` with `PublishSingleFile=true` so you can copy it anywhere (e.g., Desktop or Startup folder) without missing `.dll` errors.
- **Auto-Start with Windows** — One-click toggle in the tray menu backed by `HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run`.

---

## Architecture

```mermaid
flowchart TD
    CLI["agy.exe usage --output-format json"] -->|"stdout JSON (hidden)"| QS["QuotaService"]
    QS -->|"QuotaSnapshot"| APP["App Orchestrator"]
    CFG["AppSettings (%APPDATA%)"] <--> APP
    TB["TaskbarHelper (Shell_TrayWnd + DPI)"] -->|"Exact DIP coords"| W1
    TB -->|"Exact DIP coords"| W2

    subgraph UI["Desktop & System Tray"]
        W1["RingWidgetWindow (7D)"]
        W2["RingWidgetWindow (5H)"]
        TM["TrayManager (NotifyIcon)"]
    end

    APP -->|"7D Bucket"| W1
    APP -->|"5H Bucket"| W2
    APP -->|"Menu + Tooltip"| TM
```

---

## Requirements

- **Windows 10 or 11** (64-bit)
- **.NET 8 Desktop Runtime** (installed by default if you have the .NET 8 SDK; or build with `--self-contained true` to bundle it)
- **Google Antigravity CLI (`agy.exe`)** installed and signed in (`agy login`), accessible via `PATH` or `%LOCALAPPDATA%\Microsoft\WinGet\Links\agy.exe`

---

## Quick Start

### Option 1 — Direct Download (Easiest)

1. Download **[AQT.exe (Latest Release)](https://github.com/angro-raja/antigravity-quota-tracker/releases/latest/download/AQT.exe)**.
2. Double-click `AQT.exe` to start (it works from any folder — Desktop, Documents, etc.).

### Option 2 — One-Line PowerShell Install

Downloads the latest `AQT.exe` to `%LOCALAPPDATA%\Programs\AQT\`, unblocks it, and launches it:

```powershell
$dir = "$env:LOCALAPPDATA\Programs\AQT"; New-Item -ItemType Directory -Force $dir | Out-Null; Invoke-WebRequest "https://github.com/angro-raja/antigravity-quota-tracker/releases/latest/download/AQT.exe" -OutFile "$dir\AQT.exe"; Unblock-File "$dir\AQT.exe"; Start-Process "$dir\AQT.exe"
```

<details>
<summary><b>Build from Source (Developers)</b></summary>

```powershell
git clone https://github.com/angro-raja/antigravity-quota-tracker.git
cd antigravity-quota-tracker

dotnet publish src/antigravity-quota-tracker.csproj `
  -c Release `
  -r win-x64 `
  --self-contained false `
  -p:PublishSingleFile=true `
  -o dist
```

Output binary: `dist/AQT.exe`. Add `--self-contained true` to bundle the .NET 8 runtime.

</details>

---

## Controls & Tray Menu

| Action | Result |
| --- | --- |
| **Hover** over `7D` or `5H` ring | Shows detailed tooltip card with progress bar & reset time |
| **Left-click** either ring | Triggers an immediate quota refresh (with subtle pulse) |
| **Right-click** either ring or tray icon | Opens the context menu |
| **Shift + Drag** either ring | Unlocks & moves that ring anywhere on screen |
| **Left-click** tray icon | Toggles visibility of both ring widgets |

### Context Menu Items (Estonian UI)

| Menu Item | Description |
| --- | --- |
| `Uuenda kohe` | Force immediate refresh from `agy usage` |
| `Mudeligrupp` | Switch active group (e.g., `Gemini Models`, `Claude and GPT models`) |
| `Näita kasutatud % (mitte alles %)` | Toggle between **Remaining %** (default) and **Used %** |
| `Näita taskbar-vidinaid (7D + 5H)` | Show or hide both floating circular rings |
| `Dokitud taskbarile (automaatne asukoht)` | Auto-center on the vertical taskbar (or top-left fallback) |
| `Kompaktne suurus` | Switch between standard (`38 DIP`) and compact (`32 DIP`) ring icons |
| `Läbiklikitav režiim (Click-through)` | Pass mouse clicks through the widgets (`WS_EX_TRANSPARENT`) |
| `Käivita Windowsiga` | Add/remove auto-start entry in Windows registry |
| `Välju` | Cleanly dispose tray icon, close widgets, and exit |

---

## Configuration

Settings are persisted automatically to:

```text
%APPDATA%\antigravity-quota-tracker\settings.json
```

| Key | Type | Default | Description |
| --- | --- | --- | --- |
| `SelectedGroupName` | `string` | `"Gemini Models"` | Active model quota group |
| `ShowUsedPercent` | `bool` | `false` | `false` = remaining %, `true` = used % |
| `DockToTaskbar` | `bool` | `true` | Auto-dock icons to the top of vertical taskbar |
| `ShowWidgets` | `bool` | `true` | Show floating `7D` & `5H` icons on launch |
| `ClickThrough` | `bool` | `false` | Enable mouse click-through mode |
| `CompactMode` | `bool` | `false` | `true` = `32 DIP` rings, `false` = `38 DIP` rings |
| `PollIntervalSeconds` | `int` | `60` | Background polling interval (minimum `15`) |
| `TopOffset` | `double` | `10` | Top margin in DIPs when docked to taskbar |
| `IconGap` | `double` | `8` | Vertical gap in DIPs between `7D` and `5H` icons |
| `Opacity` | `double` | `1.0` | Window opacity (`0.1`–`1.0`) |

---

## Project Structure

```text
antigravity-quota-tracker/
├── Assets/
│   ├── app.ico                          # Multi-resolution (16–256px) round logo icon
│   └── logo.png                         # README preview image
├── src/
│   ├── antigravity-quota-tracker.csproj # .NET 8 WPF + WinForms project (single-file ready)
│   ├── App.xaml / App.xaml.cs           # Lifecycle, polling loop, dual widgets, error logger
│   ├── RingWidgetWindow.xaml / .cs      # Standalone circular ring icon window & tooltip card
│   ├── TrayManager.cs                   # System tray NotifyIcon, dynamic icon & menu
│   ├── IconRenderer.cs                  # GDI+ vector renderer for round logo & tray icons
│   ├── TaskbarHelper.cs                 # Shell_TrayWnd detection & DPI-aware positioning
│   ├── QuotaService.cs                  # Hidden agy.exe usage --output-format json client
│   ├── AutoStartHelper.cs               # HKCU Run registry helper
│   └── Models.cs                        # Data models & JSON settings persistence
├── .gitignore
├── LICENSE
└── README.md
```

---

## Troubleshooting

- **"Windows protected your PC" (SmartScreen warning)**
  - Because `AQT.exe` is an unsigned open-source executable downloaded from GitHub, Windows Defender SmartScreen displays *Unknown publisher* on first run. GitHub cannot be added as a Windows Trusted Publisher directly — SmartScreen requires an **Authenticode code-signing certificate** (e.g., [SignPath.io](https://signpath.io) free for open-source projects, or Azure Trusted Signing) or accumulated download reputation.
  - **Verify integrity** using the `AQT.exe.sha256` checksum attached to each release:
    ```powershell
    Get-FileHash .\AQT.exe -Algorithm SHA256
    ```
  - **Safe ways to run it:**
    - Click **More info → Run anyway** on the SmartScreen prompt after verifying the hash.
    - Or run `Unblock-File .\AQT.exe` in PowerShell to remove the browser download marker.
    - Or build it locally from source (`dotnet publish` below), which never triggers SmartScreen.
- **App doesn't start when copied to Desktop**
  - Always use the single-file published executable (`dist/AQT.exe`), **not** the raw multi-file build output from `bin/Release/net8.0-windows/`. Copying only the raw `.exe` without its `.dll` will fail with *"The application to execute does not exist"*.
- **Icons show `--`**
  - Verify `agy usage --output-format json` works in your terminal and that you are logged in (`agy login`).
  - Check `%APPDATA%\antigravity-quota-tracker\error.log` for any runtime diagnostics.
- **Icons aren't visible on the taskbar**
  - Right-click the tray icon and ensure `Näita taskbar-vidinaid (7D + 5H)` and `Dokitud taskbarile` are both checked.
  - Note: on Windows, some full-screen exclusive apps may temporarily draw over topmost overlay windows.

---

## License

Released under the [MIT License](LICENSE).
