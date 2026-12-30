# MacBootCampBattery 使用與疑難排解手冊 (Manual)

## 1. 初次安裝與啟動
1. 解壓縮 `MacBootCampBattery-v2.0-Portable.zip` 到固定位置（例如 `C:\Tools\MacBootCampBattery\`，請勿直接放在壓縮檔內執行）。
2. 確認 **`MacBootCampBattery.exe`** 與 **`inpoutx64.dll`** 在同一層資料夾。
3. 雙擊 `MacBootCampBattery.exe`：
   - 第一次執行會提示需要「系統管理員權限」來載入 `InpOut` 核心驅動。點「確定」並在 UAC 視窗選「是」。
   - 驅動初始化完成後，系統匣（右下角箭頭內或工作列）就會出現電池圖示。可將其拖曳到工作列常駐顯示。

## 2. 功能說明
### 總覽（Overview）
- **充電上限（`BCLM`）**：拖曳滑桿或點 `50% / 60% / 80% / 100%` 立即寫入 Apple SMC 硬體。即使關閉程式或重新開機仍會生效。
- **MagSafe 燈號同步（`BFCL`）**：每次修改上限會自動寫入 `BFCL = 上限 - 2%`（設為 `100%` 時寫入 `95%`）。電量低於門檻亮橘紅燈，達到門檻轉綠燈。
- **充滿 100%**：將 `BCLM` 設回 `100%`（無限制）。
- **暫停充電 / 恢復充電**：暫時切為變壓器直供（不對電池充電），不會影響原本記住的目標上限。
- **放電至上限**：當插著電且電量高於設定上限時，會控制 SMC（`CH0I` 或 `ACEN`）讓筆電暫時改吃電池電量直到降至上限為止。
  - **自動安全保護**：降到目標上限、電量 ≤ `20%`、電池溫度 ≥ `45°C`、拔除變壓器、電腦進入睡眠或關閉程式時，**皆會無條件自動恢復 AC 供電**。

### 保養與排程（Care & Schedule）
- **航行模式（Sailing Mode）**：充到上限停止後，會等電池自然消耗到下限以下才重新補回上限，避免電量在 `59% ↔ 60%` 之間頻繁微充電。
- **高溫保護**：電池溫度（`TB0T`）達到設定門檻即暫停充電，降溫 `4°C` 後自動恢復。
- **定期電池保養 / 校正**：設定 14 天或 30 天提醒，或按「開始保養」將電池充至 `100%` 靜置 1 小時後，自動切回原上限並更新保養日期。
- **系統匣圖示風格**：即時切換 `圓環數字`、`大字光條`、`電池膠囊` 三種樣式。

## 3. 常見問題 (FAQ)
- **Q1：從 macOS（使用 BattOpt / AlDente）切進 Windows 後卡在 40% 不充電？**
  - 部分 macOS 工具會把 `BCLM` 改寫成 `10`（或開啟 `CH0B`）來暫停充電；開啟 MacBootCampBattery 點一下想要的上限（如 `60%` 或 `80%`）就會自動解鎖 `CH0B/CH0C` 並恢復充電。
- **Q2：設定完 60% 之後，MagSafe 燈號還是綠燈？**
  - 確認電量是否已 ≥ `58%`（`BFCL` 門檻）。若電量低於門檻仍顯示綠燈，可點一下面板上的 `60%` 按鈕重新寫入 `BFCL` 或重新插拔 MagSafe 一次。
- **Q3：支援哪些 MacBook 型號？回報實測資料要提供什麼？**
  - 支援具備 `ACPI\APP0001` 的 Intel MacBook（2012–2020）。
  - 若你在其他年份機型測試，歡迎到 GitHub Issue 回報面板右下角顯示的 **型號** 與 **通訊模式**（例：`MacBookPro15,1 · MMIO 0x...` 或 `MacBookPro14,3 · Port 0x300`），以及強制放電／溫度是否正常。
- **Q4：防毒軟體警示 `inpoutx64.dll` 怎麼辦？**
  - `inpoutx64.dll` 是開源 MIT 驅動（`www.highrez.co.uk`），因提供底層 I/O 埠存取而可能被誤判或被部分遊戲防作弊系統擋下。若要玩啟用核心層防作弊的遊戲，建議先關閉 MacBootCampBattery 或確認不衝突。
- **Q5：如何完全移除或恢復原廠設定？**
  1. 先在面板內點 **`充滿 100%`**，並取消勾選 **`開機自動啟動`**。
  2. 結束 MacBootCampBattery 並刪除程式資料夾與 `%LOCALAPPDATA%\MacBootCampBattery\`。
  3. 如有需要，關機後長按左側 `Shift + Control + Option + 電源鍵` 10 秒重置 Intel SMC。

## 4. 命令列啟動參數
- `MacBootCampBattery.exe`：靜默啟動並收納在系統匣。
- `MacBootCampBattery.exe --show`：啟動並立刻展開控制面板。
- `MacBootCampBattery.exe --show --tab=care`：啟動並直接開啟「保養與排程」分頁。
- `MacBootCampBattery.exe --export-icons=路徑.png`：輸出三種系統匣圖示的對照預覽圖。
- `MacBootCampBattery.exe --export-screenshots=資料夾`：使用 WPF `RenderTargetBitmap` 輸出乾淨無背景雜訊的雙分頁高解析截圖。

## 5. 設定檔位置
`%LOCALAPPDATA%\MacBootCampBattery\settings.json`（JSON 格式，隨時可檢視或刪除重置）。
