# MacBatt — Open-Source Battery Limiter & Care Tool for Intel MacBook Boot Camp

**[繁體中文](README.md) ｜ [English](README_EN.md) ｜ [Manual (MANUAL.md)](MANUAL.md)**

An **open-source, portable, bilingual (English / Traditional Chinese)** Windows System Tray utility for **Intel MacBooks running Boot Camp (Windows 10 / 11)**. Inspired by AlDente and macOS Sonoma Dark Mode, it talks directly to the Apple SMC to manage charge limits, sync the MagSafe LED, prevent micro-charging, and protect battery health — with **no .NET 8 runtime required**.

> **Credits**: Built upon the MIT-licensed Apple SMC protocol implementations from [Ryfferty/BootCampCharge](https://github.com/Ryfferty/BootCampCharge) and [john7rho/fancamp](https://github.com/john7rho/fancamp), using [InpOut32/x64](https://www.highrez.co.uk/downloads/inpout32/) (MIT). Feature concepts inspired by [js4jiang5/BattOpt](https://github.com/js4jiang5/BattOpt) and AlDente.

---

## 📸 Screenshots

| Overview (Limit, Live Current, Care Status) | Care & Settings (Sailing, Heat, Icons) |
| :---: | :---: |
| ![Overview](assets/macbatt-overview-en.png) | ![Care](assets/macbatt-care-en.png) |

### 3 Switchable System Tray Icon Styles
![Tray Icons](assets/macbatt-tray-icons.png)

---

## ✨ Features
- **Bilingual UI (English / 繁體中文)**: Auto-detects your Windows language on launch, with an instant **`EN` / `繁`** toggle in the panel header and tray context menu.
- **Zero extra runtime**: Compiles with Windows' built-in `.NET Framework 4.8` (`csc.exe`). Portable single-folder executable.
- **Dual SMC Transport**: Supports both **Legacy I/O Port (`0x300/0x304`)** and **T2 MMIO (`LDKN >= 2`)**, auto-detected from `ACPI\APP0001`.
- **Charge Limit (`BCLM`) + MagSafe LED Sync (`BFCL`)**: Safe 20–100% clamp (never writes `0%`), preset buttons (`50/60/80/100%`), and automatic `BFCL = limit - 2` (`95` at 100%).
- **Sailing Mode**: Stop charging at the upper limit and wait until battery naturally drops to the lower limit before topping up again.
- **Heat Protection**: Monitors `TB0T / TB1T / TB2T`; pauses charging above `38/40/42/45°C` and resumes after cooling down by `4°C`.
- **Safe Force Discharge (`CH0I` / `ACEN`)**: Discharge down to your target limit while plugged in, with strict auto-restore guards at `<=20%`, `>=45°C`, sleep, and app exit.
- **Periodic Calibration**: 14-day / 30-day reminder & one-click top-up to 100%, 60-minute hold, then automatic return to your limit.
- **3 Crisp Tray Icon Styles**: `Ring`, `Minimal Bar`, and `Capsule`.

---

## 💻 Compatibility Matrix (Intel MacBooks 2012–2020)

| Generation | Transport | `BCLM` Limit | `BFCL` LED | Force Discharge | Status |
| :--- | :--- | :---: | :---: | :---: | :---: |
| **2013–2015 Retina** (e.g., `MacBookPro11,2`) | MMIO / Port | ✅ | ✅ | ✅ (`ACEN`) | **Verified on real hardware** |
| **2016–2017 Intel** (e.g., `MacBookPro13,x`/`14,x`) | Port `0x300` | ✅ | ✅ | ⚠️ Varies (`CH0I`/`ACEN`) | Compatible — feedback welcome |
| **2018–2020 T2 Macs** (e.g., `MacBookPro15,x`/`16,x`) | MMIO | ✅ | ✅ | ⚠️ Varies (`CH0I`) | MMIO implemented — testing welcome |
| **Apple Silicon (M1–M4)** | — | ❌ | ❌ | ❌ | Not supported (no Boot Camp) |

---

## 🚀 Quick Start
1. Extract **`MacBatt-v2.1-Portable.zip`** to a permanent folder (keep `MacBatt.exe` and `inpoutx64.dll` together).
2. Run **`MacBatt.exe`**. On the **first run**, approve the one-time UAC prompt so `inpoutx64.dll` can load its kernel driver.
3. Left-click the tray icon to toggle the panel; click **`繁` / `EN`** to switch language; right-click for quick limits and settings.

## 🛠 Build from Source
Run `build.bat` (uses Windows' built-in `.NET Framework 4.8` `csc.exe`, **C# 5.0 syntax**). No Visual Studio or .NET SDK required.

## 📜 License & Disclaimer
Released under the **MIT License** (see `LICENSE` and `drivers/inpout-license.txt`). `inpoutx64.dll` is a low-level hardware I/O driver and may trigger antivirus or anti-cheat warnings. Use at your own risk.
