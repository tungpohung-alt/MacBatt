# MacBootCampBattery — Boot Camp Windows 電池充電上限與保養工具

**[繁體中文](README.md) ｜ [English](README_EN.md) ｜ [詳細手冊 (MANUAL.md)](MANUAL.md)**

專為 **Intel MacBook（Boot Camp Windows 10 / 11）** 打造的**開源、免安裝、零額外執行階段**系統匣小工具，外觀採用 AlDente / macOS Sonoma 深色風格，可直接讀寫 Apple SMC 硬體鍵值，解決「從 macOS 切進 Windows 後電池卡在低電量不充」與「MagSafe 燈號永遠亮綠燈」的痛點。

> **致謝**：本專案的 Apple SMC 通訊協定（Legacy Port `0x300/0x304` 與 T2 MMIO）改寫並擴充自開源 MIT 專案 [Ryfferty/BootCampCharge](https://github.com/Ryfferty/BootCampCharge) 與 [john7rho/fancamp](https://github.com/john7rho/fancamp)，底層驅動使用 MIT 授權的 [InpOut32/x64](https://www.highrez.co.uk/downloads/inpout32/)，功能設計參考了 [js4jiang5/BattOpt](https://github.com/js4jiang5/BattOpt) 與 AlDente。

---

## 📸 介面預覽

| 總覽（充電上限、即時電流與保護狀態） | 保養與排程（航行、高溫保護、保養、圖示切換） |
| :---: | :---: |
| ![Overview](assets/screenshot-overview.png) | ![Care](assets/screenshot-care.png) |

### 3 種可即時切換的右下角系統匣圖示風格
![Tray Icons](assets/tray-icons.png)

---

## ✨ 功能特色
- **免裝 `.NET 8` / 免裝 Visual Studio**：直接使用 Windows 內建的 `.NET Framework 4.8` 編譯，執行檔僅約 55 KB，解壓即用。
- **雙模 Apple SMC 通訊**：同時支援 **Legacy I/O Port（`0x300/0x304`）** 與 **T2 MMIO（`LDKN >= 2`）**，自動偵測最佳通道。
- **充電上限（`BCLM`）＋ MagSafe 燈號同步（`BFCL`）**：
  - 安全範圍限制 **20%–100%**（絕不寫入 `BCLM=0`），滑桿與快捷鍵 `50% / 60% / 80% / 100%` 一鍵套用。
  - 自動同步 `BFCL`（上限 − 2%，100% 時設 95%），充電中亮**橘紅燈**、達上限停充轉**綠燈**。
- **航行模式（Sailing Mode）**：充至上限（例 `60%`）停止，自然掉至下限（例 `50%`）才重新補電，避免微幅反覆充電。
- **高溫保護（Heat Protection）**：透過 `TB0T / TB1T / TB2T` 監測電池溫度，超過門檻（`38 / 40 / 42 / 45°C`）自動暫停充電，降溫 `4°C` 後恢復。
- **安全強制放電（`CH0I` / `ACEN`）**：插著變壓器也能放電至目標上限；具備多重防呆——**電量 ≤ 20%、電池 ≥ 45°C、進入睡眠或關閉程式時，皆會自動恢復 AC 供電**。
- **定期電池保養 / 校正**：可設定 14 天 / 30 天提醒，一鍵充至 100% 靜置 1 小時後自動切回原設定上限。
- **系統匣右鍵選單與開機自啟**：不開視窗也能快速切換上限、暫停／恢復充電與圖示風格。

---

## 💻 適用機型評估（Intel MacBook 2012–2020）

| 年份與架構 | 介面模式 | `BCLM` 充電上限 | `BFCL` 燈號同步 | 強制放電 | 驗證狀態 |
| :--- | :--- | :---: | :---: | :---: | :---: |
| **2013–2015 Retina**（例 `MacBookPro11,2`） | MMIO / Port | ✅ | ✅ | ✅（`ACEN`） | **已實機完整驗證** |
| **2016–2017 Intel**（例 `MacBookPro13,x` / `14,x`） | Port `0x300` | ✅ | ✅ | ⚠️ 依機型（`CH0I` / `ACEN`） | 架構相容，歡迎回報 |
| **2018–2020 T2 晶片**（例 `MacBookPro15,x` / `16,x`） | MMIO | ✅ | ✅ | ⚠️ 依機型（`CH0I`） | 已實作 MMIO 支援，歡迎實測 |
| **Apple Silicon (M1–M4)** | — | ❌ | ❌ | ❌ | **不支援**（無 Boot Camp Windows） |

> 💡 不同年份 Intel MacBook 的 SMC 鍵值略有差異；本程式會在啟動時自動偵測可用通道與支援鍵值，不存在的鍵值會安全略過，不會寫壞硬體。詳細測試清單見 [MANUAL.md](MANUAL.md)。

---

## 🚀 安裝與使用

1. 下載 Releases 中的 **`MacBootCampBattery-v2.0-Portable.zip`** 並解壓縮到任意固定資料夾（確認 `MacBootCampBattery.exe` 與 `inpoutx64.dll` 在同一層）。
2. 雙擊 **`MacBootCampBattery.exe`**：
   - **首次執行**會提示需要一次「系統管理員權限」（UAC 選「是」），用來載入 InpOut 核心驅動。
   - 初始化完成後，之後直接雙擊即可運作，常駐於 Windows 右下角系統匣。
3. 左鍵點系統匣圖示展開／收合面板；右鍵點圖示叫出快速選單。

---

## 🛠 自行編譯（免裝 Visual Studio）

雙擊專案根目錄的 **`build.bat`**，即會使用 Windows 內建的 `.NET Framework 4.8` 編譯器（`csc.exe`）產出 `dist\MacBootCampBattery\MacBootCampBattery.exe`。

> **注意**：內建 `csc.exe` 使用 **C# 5.0** 語法（請勿使用 `$""` 字串插值、`?.`、`=>` 屬性簡寫、`nameof()` 或 `using var`）。

---

## 🤖 給 AI 機器人 / 開發者的小修改指南

想自訂功能？直接把對應檔案貼給 AI 即可快速修改：

| 想修改的內容 | 對應檔案 | 說明 |
| :--- | :--- | :--- |
| 配色、圓角、字體、預設按鈕、輪詢秒數 | `src/Theme.cs` | 所有 hex 色碼與預設陣列集中在此 |
| SMC 通道偵測（MMIO / Port）與讀寫協定 | `src/SmcClient.cs` | 自動偵測 `ACPI\APP0001`、溫度感測鍵值備援 |
| 充電上限、航行模式、高溫保護、放電、保養邏輯 | `src/BatteryService.cs` | 所有安全防呆與 `BFCL` 計算公式 |
| 3 種系統匣電池圖示樣式 | `src/TrayIconRenderer.cs` | `Ring`、`MinimalBar`、`Capsule` GDI+ 繪製 |
| 雙分頁介面排版與監測卡片 | `src/MainWindow.cs` | WPF 深色玻璃面板（`總覽`｜`保養與排程`） |
| 系統匣右鍵選單、睡眠防呆與啟動參數 | `src/Program.cs` | 單一執行個體、`--show`、`--tab=care`、`--export-icons`、`--export-screenshots` |

---

## ⚠️ 注意事項與免責聲明
- `inpoutx64.dll` 屬低階硬體存取驅動，部分防毒軟體或線上遊戲防作弊系統可能會發出警示。
- 若使用後想恢復蘋果原廠行為，將上限設回 `100%` 或關機進行一次 Intel Mac SMC 重置（左側 `Shift + Control + Option + 電源鍵` 按住 10 秒）即可。
- 本軟體採 **MIT License** 開源，使用風險自負。
