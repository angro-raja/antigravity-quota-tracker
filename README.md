<div align="center">

<img src="Assets/logo.png" alt="AQT logo" width="112" height="112" />

# antigravity-quota-tracker (AQT)

**Zero-settings, minimalist Windows taskbar & system tray quota tracker for Google Antigravity's 7-day (`7D`) and 5-hour (`5H`) limits.**

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D6?style=flat-square&logo=windows)](https://microsoft.com/windows)
[![.NET](https://img.shields.io/badge/.NET-8.0%20WPF-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)
[![Single-File](https://img.shields.io/badge/Single--File%20Exe-~330%20KB-16A34A?style=flat-square)](https://github.com/angro-raja/antigravity-quota-tracker/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-6366F1?style=flat-square)](LICENSE)

</div>

---

## Preview

<p align="center">
  <img src="Assets/screenshot-taskbar.png" alt="AQT 7D and 5H circular ring widgets on vertical Windows taskbar" width="620" />
</p>

---

## Install & Run (One Command)

Paste this into **PowerShell** — it downloads `AQT.exe`, unblocks it, creates a **Desktop shortcut (`AQT.lnk`)**, and launches it immediately:

```powershell
$d="$env:LOCALAPPDATA\Programs\AQT"; New-Item -ItemType Directory -Force $d | Out-Null; $e="$d\AQT.exe"; Invoke-WebRequest "https://github.com/angro-raja/antigravity-quota-tracker/releases/latest/download/AQT.exe" -OutFile $e; Unblock-File $e; $s=(New-Object -ComObject WScript.Shell).CreateShortcut("$([Environment]::GetFolderPath('Desktop'))\AQT.lnk"); $s.TargetPath=$e; $s.IconLocation=$e; $s.Save(); Start-Process $e
```

Or simply download **[AQT.exe (Latest Release)](https://github.com/angro-raja/antigravity-quota-tracker/releases/latest/download/AQT.exe)** and double-click it.

### Uninstall (One Command)

```powershell
Stop-Process -Name AQT -ErrorAction SilentlyContinue; Remove-Item "$env:LOCALAPPDATA\Programs\AQT","$env:APPDATA\antigravity-quota-tracker","$([Environment]::GetFolderPath('Desktop'))\AQT.lnk" -Recurse -Force -ErrorAction SilentlyContinue
```

---

## How It Works

**No settings. No configuration. Just run it.**

- **Top ring (`7D`)** — Weekly Gemini quota remaining
- **Bottom ring (`5H`)** — 5-hour Gemini quota remaining
- Auto-docks at the top of a **vertical taskbar** (or top-left corner on horizontal taskbars) with full DPI awareness
- Updates automatically every **60 seconds** using the official `agy usage --output-format json` CLI command
- Color changes automatically by remaining quota:
  - **Dark Green** (`> 60%`): `#16A34A → #15803D`
  - **Dark Yellow** (`41–60%`): `#CA8A04 → #A16207`
  - **Dark Orange** (`21–40%`): `#EA580C → #C2410C`
  - **Dark Red** (`≤ 20%`): `#DC2626 → #991B1B`
- System tray icon is a minimal, text-free Double Orbit emblem (teal/sky + emerald/amber + center dot) — never shows usage and stays sharp at 16px

---

## Controls

| Action | Result |
| --- | --- |
| **Hover** over `7D` or `5H` ring | Shows detailed tooltip with progress bar & reset time |
| **Left-click** either ring | Instant refresh (with subtle pulse) |
| **Alt + Drag** either ring | Move with snappy `8 px` grid snapping + magnetic taskbar center-snap |
| **Right-click** ring or tray icon | Opens menu: `Refresh now` / `Reset position` / `Exit` |
| **`Reset position`** | Snaps both rings back to the top-left of the screen / taskbar |

---

## Architecture

```mermaid
flowchart TD
    CLI["agy.exe usage --output-format json"] -->|"stdout JSON (hidden)"| QS["QuotaService"]
    QS -->|"QuotaSnapshot"| APP["App"]
    TB["TaskbarHelper (Shell_TrayWnd + DPI)"] -->|"Exact DIP coords"| W1
    TB -->|"Exact DIP coords"| W2

    subgraph UI["Desktop & System Tray"]
        W1["RingWidgetWindow (7D)"]
        W2["RingWidgetWindow (5H)"]
        TM["TrayManager (NotifyIcon)"]
    end

    APP -->|"7D Remaining %"| W1
    APP -->|"5H Remaining %"| W2
    APP -->|"Status + Menu"| TM
```

---

## Requirements

- **Windows 10 or 11** (64-bit)
- **.NET 8 Desktop Runtime**
- **Google Antigravity CLI (`agy.exe`)** signed in via `agy login`

---

## Troubleshooting

- **"Windows protected your PC" (SmartScreen)**
  - `AQT.exe` is an unsigned open-source executable. Use the one-line PowerShell install above (which runs `Unblock-File`), click **More info → Run anyway**, or verify the `AQT.exe.sha256` file on the release page:
    ```powershell
    Get-FileHash .\AQT.exe -Algorithm SHA256
    ```
- **Icons show `--`**
  - Make sure `agy usage --output-format json` works in your terminal (`agy login`).

---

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

</details>

## License & Disclaimer

Released under the [MIT License](LICENSE).

> **Disclaimer:** `antigravity-quota-tracker` (`AQT`) is an independent, unofficial community tool and is not affiliated with, endorsed by, or sponsored by Google. Its logo and color palette are original designs created for this project.
