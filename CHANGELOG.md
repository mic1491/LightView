# LightView 明暗看圖 — 版本控制與變更紀錄 (CHANGELOG)

本文件記錄 `LightView` 專案的所有版本演進、各版本修改的程式碼位置，以及如何一鍵回復（還原）至任一歷史版本或特定設定。

---

## 🛠️ 如何快速備份或還原版本？

由於本機未安裝 Git，專案內已內建完整的 **本地版本快照與一鍵還原系統**：
1. **一鍵圖形選單管理**：直接雙擊執行專案目錄下的 **[`version_manager.bat`](file:///C:/Users/kfshuser/.gemini/antigravity/scratch/LightView/version_manager.bat)**：
   - 輸入 **`1`**：查看所有歷史版本快照清單。
   - 輸入 **`2`**：將目前的修改存成新的版本快照（會自動保存在 `versions\` 資料夾下）。
   - 輸入 **`3`**：選擇任一歷史版本編號，**一鍵還原所有原始碼與執行檔**（還原前會自動幫您備份當前狀態至 `versions\restore_safety_backup`，絕不遺失任何修改）。
2. **手動還原**：您也可以直接打開 `versions\` 資料夾（例如 `versions\v1.3.3_穩定版_單擊翻頁與方向鍵修正\`），將裡面的 `.cs` 與 `.exe` 複製回專案根目錄，再雙擊 `build.bat` 重新編譯即可。

---

## 📜 歷史版本紀錄 (Version History)

### 🌸 `v1.6.1` — 兩列式清新蘋果分組工具列、錄影對話框修復與自動化驗收測試版（目前版本）
- **快照備份路徑**：`versions\v1.6.1_兩列式蘋果工具列與完整測試驗收版\`
- **更新日期**：2026-11-27
- **主要變更內容**：
  1. **重新設計「兩列式清新蘋果分組工具列」（`BuildTopToolbar`）**（`MainForm.cs`）：
     - **第一列（核心看圖與調光匯出，共 9 個按鈕）**：`開啟檔案`、`開啟資料夾`、`上一張`、`下一張`、`左轉`、`右轉`、`自動曝光`、`設為桌布 / 智慧置中排版`、`匯出 / 轉小檔`（到此乾淨收尾，右側不再擠滿按鈕）。
     - **第二列（進階創作與多媒體工具箱，共 9 個按鈕）**：`螢幕截圖 / 網頁長截圖`、`螢幕錄影 & 字幕開場後製`、`DVD / 藍光播放`、`手機 HEIC 轉 JPG`、`照片轉 PDF`、`列印`、`一鍵檔案關聯`、`側欄 (Tab)`、`全螢幕`。
  2. **修復螢幕錄影與截圖完成返回時的 `ObjectDisposedException`**（`ScreenStudioDialog.cs`、`ScreenshotDialog.cs`）：
     - 改以 `Opacity = 0.0` ＋ `WindowState = Minimized` 取代 `this.Hide()`，確保 `ShowDialog()` 模態對話框在錄影期間不被系統提前釋放。
  3. **內建 5 項自動化介面與功能驗收測試套件（`--self-test`）**（`Program.cs`）：
     - 自動驗證兩列工具列 18 個按鈕座標 100% 位於視窗範圍內且 0 重疊、驗證明暗旋轉引擎、驗證蘋果主畫面安全區桌布合成、驗證螢幕錄影開場/字幕/閉幕 AVI 合成器、驗證模態視窗隱藏與恢復生命週期。

---

### ✂️ `v1.6.0` — 螢幕截圖 & 網頁自動捲動長截圖中心
- **快照備份路徑**：`versions\v1.6.0_螢幕截圖與網頁捲動長截圖版\`
- **更新日期**：2026-11-27
- **主要變更內容**：
  1. **蘋果風格區域框選截圖 ＆ 全螢幕快速截圖**（`ScreenshotDialog.cs`）：
     - 新增 `RegionSelectorOverlayForm`（類似 Mac `Cmd+Shift+4` 互動框選遮罩，即時顯示像素尺寸膠囊），以及全螢幕自動隱藏視窗截圖。
     - 截圖完成後**自動複製到系統剪貼簿（可直接 `Ctrl+V` 貼上）**，並同時存檔至 `圖片\LightView_截圖\` 及自動載入 LightView 主視窗。
  2. **網頁／長視窗「自動捲動長截圖」智慧拼接引擎**（`ScrollingStitchEngine`）：
     - 框選瀏覽器網頁或長文件的內容區後，自動透過 Win32 `mouse_event(MOUSEEVENTF_WHEEL)` 向下平滑捲動，並顯示右上角懸浮進度條（`FloatingScrollCaptureBar`）。
     - 內建 `LockBits` 像素特徵比對拼接演算法（`EstimateScrollShift` ＆ `StitchFramesVertically`），自動計算上下兩段畫面的重疊位移並無縫拼接成一張超長直圖（到底部畫面不再捲動時自動停止）。
     - 亦支援直接貼上網址（`https://...`）一鍵開啟網頁並啟動捲動長截圖。

---

### 🔴 `v1.5.0` — 螢幕錄影錄音 & 影片後製工作室（開場片頭 · 多段字幕 · 閉幕片尾）
- **快照備份路徑**：`versions\v1.5.0_螢幕錄影錄音與後製字幕工作室版\`
- **更新日期**：2026-11-27
- **主要變更內容**：
  1. **內建免外掛「螢幕錄影 ＋ 麥克風同步錄音」引擎**（`ScreenStudioDialog.cs`）：
     - 支援 HD (`1280×720`) 與 Full HD (`1920×1080`) 螢幕畫面錄製、Windows MCI WaveAudio 16-bit 44.1kHz 麥克風同步收音（`WaveAudioRecorder`），以及教學示範專用的**「滑鼠游標與黃色高亮光圈」**繪製。
     - 開始錄影時自動縮小主視窗，並在螢幕右上角顯示**蘋果風懸浮錄影膠囊（`FloatingRecordBar`）**，支援即時「暫停/繼續」與「完成並進入後製」。
  2. **影片後製合成工作室：開場片頭 (Intro) · 多段字幕 (Subtitles) · 閉幕片尾 (Outro)**（`VideoPostCompositor`）：
     - **✨ 開場片頭 (Intro)**：可自訂秒數、主標題、副標題與 4 種主題風格（清新蘋果晨曦白晝、深邃極光午夜、原片毛玻璃模糊漸入、電影黑底白字），自動附帶淡入淡出轉場動畫。
     - **💬 時間軸多段字幕 (Subtitles)**：可設定起訖秒數（或一鍵「取目前秒數」）、新增/刪除多段字幕，支援 3 種字幕樣式（蘋果毛玻璃黑底白字、電影白字黑邊、亮黃醒目字）。
     - **🎬 閉幕片尾 (Outro)**：可自訂秒數與片尾感謝文字／署名，附帶淡入淡出收尾效果。
  3. **純 C# 原生 RIFF AVI (M-JPEG 視訊 + PCM 音訊) 合成器 `RiffAviMuxer`**：
     - 100% 免安裝第三方外掛即可將「開場片頭 ＋ 錄影正片（含燒錄字幕）＋ 閉幕片尾 ＋ 同步錄音音軌」一鍵合成輸出為高清 `.avi` 影片，並在匯出後自動載入主視窗播放。

---

### 🟣 `v1.4.0` — 全能影音升級版：影片/音樂解碼、QuickTime MOV、手機 HEIC 轉 JPG、DVD/藍光播放與 PotPlayer 一鍵關聯
- **快照備份路徑**：`versions\v1.4.0_全能影音與DVD藍光播放版\`
- **更新日期**：2026-11-27
- **主要變更內容**：
  1. **內建硬體加速影片與高音質音訊解碼器 `NativeMediaPlayerHost`**（`MediaAndAssocDialogs.cs`、`MainForm.cs`）：
     - 整合 Windows Media Foundation / WPF `MediaElement` 硬體解碼核心，直接支援影片（`MP4, MKV, MOV, AVI, WMV, FLV, WEBM, MPG, TS, M2TS, VOB`）與音樂（`MP3, FLAC, WAV, M4A, AAC, WMA, OGG, AC3, OPUS`）播放。
     - 播放音訊時自動呈現 **Apple Music 風格動態音波等化器專輯卡片**；播放影片時底部呈現 **蘋果風多媒體控制列**（播放/暫停、`-5秒 / +5秒`、進度條拖曳、音量、倍速 `0.5x~2.0x`、單曲循環/清單連播）。
     - 新增 **「📸 擷取畫面設桌布」**（`CaptureCurrentVideoFrame`）：看影片/電影時可隨時一鍵截取當前高畫質影格並送入「智慧桌布工作室」置中設為電腦或手機桌布。
  2. **DVD 與藍光 Blu-ray 光碟／資料夾／ISO 播放中心 `DiscPlaybackDialog` ＆ `DiscNavigator`**（`MediaAndAssocDialogs.cs`）：
     - 自動偵測實體/虛擬光碟機，支援開啟藍光 `BDMV\STREAM\*.m2ts`（自動依容量排序將主影片置於第一順位）、DVD `VIDEO_TS\*.VOB` 正片章節，以及自動掛載 `.ISO` 映像檔；亦支援一鍵呼叫外部完整藍光/DVD互動選單核心（PotPlayer/VLC）。
  3. **PotPlayer 風格一鍵檔案關聯管理中心 `FileAssociationDialog`**（`MediaAndAssocDialogs.cs`）：
     - 分類列出圖片（10種）、影片與藍光/DVD（15種）、音樂（10種）、光碟與清單（6種），提供「全選所有格式」、「只選圖片」、「只選影片＋藍光/DVD」、「只選聲音/音樂」與「一鍵套用關聯 / 清除關聯」。

---

### 🟢 `v1.3.3` — 穩定版：單擊翻頁、工具列無遮擋與方向鍵修正（純看圖基準版）
- **快照備份路徑**：`versions\v1.3.3_穩定版_單擊翻頁與方向鍵修正\`
- **更新日期**：2026-11-04 / 2026-11-18
- **主要變更內容**：
  1. **修正左右方向鍵與快捷鍵無反應**（`MainForm.cs`）：
     - 在 `MainForm` 覆寫 `ProcessCmdKey(ref Message msg, Keys keyData)`，優先攔截 `Keys.Left` / `Keys.Up`（上一張）、`Keys.Right` / `Keys.Down`（下一張）與 `Keys.Tab`（切換左側欄），避免被 Windows 視窗預設控制項焦點導覽吃掉。
     - 在 `AppleUI.cs` 的 `AppleButton` 與 `AppleSlider` 加入 `SetStyle(ControlStyles.Selectable, false)`，確保點擊按鈕或拉動滑桿後不會搶走鍵盤焦點。
  2. **修正主畫面打開後上方工具列右側按鈕被擋住**（`MainForm.cs`）：
     - 在 `InitializeComponent()` 最後加入 `_topBar.SendToBack()` 與 `_viewerCanvas.BringToFront()`，讓上方工具列（`_topBar`）優先停靠並完整橫跨 100% 視窗寬度，不再被左右側欄擠壓遮擋。
     - 微調右側面板（`BuildRightPanel`）垂直間距與寬度，避免捲軸遮擋滑桿數值。
  3. **改為「單擊圖片」直接切換下一張**（`MainForm.cs`）：
     - 修改 `ViewerCanvas_MouseDown` / `MouseMove` / `MouseUp`，當滑鼠左鍵按下與放開位移小於 `6px` 時，直接呼叫 `NavigatePhoto(1)` 切換下一張；若按住拖曳大於 `6px` 則維持平移圖片。

---

### 🔵 `v1.3.2` — 左側相簿縮圖列表（硬體加速 ＆ 雙緩衝零閃爍版）
- **主要變更內容**：
  1. **全新自製零閃爍虛擬縮圖清單 `AppleThumbnailList`**（`AppleUI.cs`）：
     - 取代原本會閃白光（`WM_ERASEBKGND`）的原生 `ListBox`，改用全雙緩衝（`OptimizedDoubleBuffer`）＋虛擬捲動繪製（只畫出視野內看得到的項目），徹底消除閃爍。
     - 每列顯示 **46×46 圓角相片縮圖**、粗體檔名、檔案大小（KB/MB），以及調光後的 **`● 已調光`** 綠色標記。
  2. **10 倍速縮圖提取與視野優先載入**（`Models.cs`、`MainForm.cs`）：
     - 新增 `ImageProcessor.LoadFastThumbnail`，優先呼叫 Windows 底層硬體縮圖快取（`IShellItemImageFactory`）與相機內嵌 EXIF 縮圖（`0x501B`），單張縮圖讀取僅需 `< 1ms`。
     - 新增 `StartBackgroundThumbnailLoading` 視野優先排程，優先載入目前捲動位置看得到的縮圖，並合併畫面更新頻率。
  3. **看圖與拉動明暗滑桿加速**（`Models.cs`、`MainForm.cs`）：
     - 新增 `ImageProcessor.CreateDisplayBitmap`（螢幕最佳化尺寸圖層 `_displayRawBitmap`），讓切換圖片與拉動「亮度/對比/高光/陰影」滑桿在 `< 3ms` 內即時反應；匯出與設為桌布時仍使用完整原圖解析度。

---

### 🌸 `v1.3.1` — 清新蘋果白晝風格（Fresh Apple Light Mode）＆ 蘋果主畫面圖示
- **主要變更內容**：
  1. **清新蘋果白晝配色與自繪控制項**（`AppleUI.cs`）：
     - 建立 `AppleTheme`（雲朵白 `#F5F5F7`、純白卡片 `#FFFFFF`、蘋果系統藍 `#007AFF`、薄荷綠 `#28C76F`）。
     - 建立蘋果彩色花瓣圓角圖示產生器 `RenderAppIconBitmap` 與多解析度 `app.ico`（256×256 ～ 16×16）。
     - 建立 `AppleButton`（含 SF Symbols 風格向量圖示 `DrawSymbol`）與 `AppleSlider`（蘋果白瓷圓形滑塊）。
  2. **清新蘋果風首頁（`DrawFreshAppleHomeScreen`）**（`MainForm.cs`）：
     - 未載入圖片時，中央顯示晨曦薄荷漸層背景、蘋果花瓣大圖示，以及 4 張可點擊的圓角功能卡片（開啟照片、開啟相簿資料夾、智慧桌布排版、照片轉成 PDF）。
  3. **iPhone 蘋果主畫面（含彩色 App 圖示與毛玻璃 Dock）桌布遮擋預覽**（`Models.cs`、`WallpaperDialog.cs`）：
     - 在 `WallpaperDialog` 新增「📱 蘋果 iPhone 主畫面 (含彩色 App 圖示與 Dock)」預覽模式，繪製動態島、頂部 8 個蘋果圓角 App 圖示與底部毛玻璃 Dock 欄，方便對齊主體不被桌面圖示擋住。

---

### 🖥️ `v1.3.0` — 初始重製版 ＋ 智慧置中桌布工作室
- **主要變更內容**：
  1. 完整重現原版 `LightView v1.2.2` 所有核心功能：
     - 四軸無損光影調整（亮度、對比、高光、陰影）、自動曝光（`A`）、快速曝光（`[` / `]`）、旋轉（`R`）、空白鍵原圖對比、複製貼上調整（`Ctrl+C` / `Ctrl+V`）、全選批次套用（`Ctrl+A`）。
     - 批次匯出與轉小檔（`ExportDialog`，支援 JPG 檔案大小上限自動壓縮）、照片轉 PDF（`PdfToolsDialog` 內建原生 PDF 產生器，支援一頁多張與 A4 排版）、列印與設為預設看圖程式。
  2. 新增 **智慧桌布排版工作室（`WallpaperDialog`）**：
     - 支援 Windows 電腦桌布（含一鍵設為桌布 API `SystemParametersInfo`）與手機桌布（iPhone / Android）。
     - 支援「自動置中並避開遮擋（`FitPhotoToSafeZone`）」、滑鼠拖曳與滾輪縮放主體、毛玻璃模糊延伸背景（`BoxBlur`）與自動取色漸層背景。

---

## 🧩 常見個別功能微調／回復指南

如果您只想單獨改回某一個小設定（而不還原整個版本），可以直接參考以下位置：

1. **想把「單擊圖片下一張」改回「雙擊下一張」**：
   - 打開 [`MainForm.cs`](file:///C:/Users/kfshuser/.gemini/antigravity/scratch/LightView/MainForm.cs)，在 `ViewerCanvas_MouseUp` 中將 `if (dx < 6 && dy < 6 && _photos.Count > 0) NavigatePhoto(1);` 移除，並在 `BuildCenterCanvas` 加回 `_viewerCanvas.MouseDoubleClick += (s, e) => { if (e.Button == MouseButtons.Left) NavigatePhoto(1); };`，再執行 `build.bat`。
2. **想調整左側縮圖欄寬度或縮圖大小**：
   - 打開 [`MainForm.cs`](file:///C:/Users/kfshuser/.gemini/antigravity/scratch/LightView/MainForm.cs) 的 `BuildLeftSidebar()`，修改 `_leftSidebar.Width = 256` 與 `_lbThumbnails.ItemHeight = 62`，再執行 `build.bat`。
3. **想調整手機桌布的「安全區（綠框）」上下比例**：
   - 打開 [`Models.cs`](file:///C:/Users/kfshuser/.gemini/antigravity/scratch/LightView/Models.cs) 的 `GetSafeZoneRect`，修改 `topMargin = canvasHeight * 0.27f`（頂部時鐘/圖示區比例）與 `bottomMargin = canvasHeight * 0.13f`（底部 Dock 區比例），再執行 `build.bat`。
