# 🌸 LightView 明暗看圖 & 全能影音文件瀏覽套件 (v3.5.0 終極旗艦版)

> **版本號**：`v3.5.0` ｜ **開發及設計者**：**Matt**

**LightView v3.5.0** 是一款採用 **Apple Photos / macOS Finder 經典雙欄架構（左側純粹資料夾樹 ＋ 右側自動展開大格縮圖牆）**、**內嵌 PDF / Word / Excel / PowerPoint 原生多頁真實內容閱讀器**、**一鍵萬用圖片轉檔中心（WebP / AVIF / HEIC / JFIF / 相機 RAW ➔ JPG / PNG / BMP / TIFF / ICO / PDF）**、**純淨基本轉場投影片輪播**、**白晝／暗夜雙主題**、**單一綠色 `.exe`（免安裝、零外部依賴）** 的 Windows 終極全能看圖、文件預覽、影片自動轉正播放、修圖標註馬賽克、桌布排版、多格列印、螢幕保護程式、螢幕錄影 H.264 MP4/GIF 後製與防廣告網頁長截圖旗艦軟體！

---

## 📥 直接下載執行檔 (Direct Download)

無須安裝，直接點擊下方連結即可下載單一獨立執行檔在 Windows 10 / 11 執行：
* 👉 **[🚀 點此直接下載 `LightView_Apple清新版.exe` (v3.5.0 終極旗艦版)](https://github.com/mic1491/LightView/raw/main/LightView_Apple%E6%B8%85%E6%96%B0%E7%89%88.exe)**
* 👉 **[📥 點此直接下載 `LightView.exe` (v3.5.0 標準檔名)](https://github.com/mic1491/LightView/raw/main/LightView.exe)**
* 👉 **[📦 前往 GitHub Releases 正式發行頁下載](https://github.com/mic1491/LightView/releases/latest)**

---

## ✨ 八大核心功能特色

1. **🌸 清新蘋果雙列式分組主畫面 & 極速防閃爍縮圖欄**
   * **第一列（核心看圖與調光匯出）**：開啟檔案、開啟資料夾、上一張／下一張（或**單擊畫面直接跳下一張**）、左右旋轉、自動曝光、**設為桌布／智慧置中排版**、**匯出／轉小檔**。
   * **第二列（進階創作與多媒體工具箱）**：**螢幕截圖／網頁長截圖**、**螢幕錄影 & 字幕開場後製**、**DVD / 藍光播放**、**手機 HEIC 轉 JPG**、**照片轉 PDF**、**列印**、**PotPlayer 風格一鍵檔案關聯**、側欄與全螢幕切換。
   * **硬體雙緩衝虛擬縮圖列表**：結合 Windows `IShellItemImageFactory` 硬體縮圖快取與 EXIF 內嵌縮圖，單張縮圖讀取 `< 1ms`，捲動 **100% 零閃爍**，且拉動右側亮度／對比／高光／陰影時左側縮圖即時同步更新。

2. **🖼️ 智慧桌布排版工作室（置中且不擋主體）**
   * **📱 蘋果 iPhone 主畫面預覽**：直接繪製動態島、兩排 iOS 彩色圓角 App 圖示與底部毛玻璃 Dock 欄，並標示出綠色**主體安全區**。
   * **🔒 蘋果 iPhone 鎖定畫面預覽**：標示頂部 `09:41` 大時鐘與底部手電筒／相機按鈕遮擋區。
   * **🖥️ 電腦桌布模式**：標示左側桌面圖示與底部工作列遮擋區，支援**一鍵直接設為目前 Windows 電腦桌布**。
   * 支援 **「自動置中並避開遮擋」**、滑鼠自由拖曳與滾輪縮放、以及**清新毛玻璃模糊延伸／自動取色漸層／純色背景**。

3. **🎬 內建硬體加速影片、Apple QuickTime `.MOV` 與高音質音樂播放**
   * 支援影片（`MP4, MKV, MOV, QT, AVI, WMV, FLV, WEBM, MPG, TS, M2TS, VOB`）與音樂（`MP3, FLAC, WAV, M4A, AAC, WMA, OGG, AC3, APE, OPUS`）。
   * 播放音樂時呈現 **Apple Music 動態音波等化器專輯卡片**；播放影片時可隨時一鍵 **「📸 擷取畫面設桌布」**。
   * 內建 **自動檢測並靜默安裝解碼器（`CodecAutoInstaller`）**，遇到缺少的解碼器自動下載安裝並無縫接續播放。

4. **💿 DVD 與藍光 Blu-ray 光碟／資料夾／ISO 播放中心**
   * 自動解析藍光 `BDMV\STREAM\*.m2ts`（自動將容量最大的主影片排在第一順位）、DVD `VIDEO_TS\*.VOB` 正片段落，並支援自動掛載 `.ISO` 映像檔。

5. **📱 手機 iPhone `HEIC / HEIF` 原生看圖 & 一鍵批次轉 `JPG`**
   * 四重 WIC / Shell / `pillow-heif` 解碼管道，支援直接打開 `.heic` 調光，或點上方 **「手機 HEIC 轉 JPG」** 一鍵批次轉出 95% 高畫質 `.jpg`。

6. **🎥 螢幕錄影錄音 & 影片後製工作室（開場片頭 · 多段字幕 · 閉幕片尾 · 原生 H.264 MP4 直出）**
   * 支援 HD / Full HD 螢幕錄影、麥克風同步錄音、教學用滑鼠游標黃色高亮光圈、右上角懸浮錄影膠囊。
   * 錄完後直接進入後製工作室：自由設定 **4 種蘋果風格開場片頭（Intro）**、**多段時間軸字幕（Subtitles）**、**閉幕片尾（Outro）**，並透過 Windows 原生 Media Foundation (`IMFSinkWriter`) 硬體加速直出 **全平台通用 `.MP4 (H.264 + AAC)`**（手機 iPhone/Android、LINE、網頁皆可直接播放），亦支援無損 `.AVI` 匯出。

7. **✂️ 螢幕截圖 & 網頁自動捲動長截圖中心**
   * 支援 **Mac 風格區域框選截圖**、**全螢幕快速截圖**，以及 **網頁／視窗自動捲動長截圖**（內建 `LockBits` 像素特徵重疊比對演算法，自動向下滾輪捲動並無縫拼接為一張超長高清直圖），截圖後自動複製到剪貼簿並載入主視窗。

8. **🔗 PotPlayer 風格一鍵檔案關聯管理中心**
   * 分類列出 41 種圖片、影片、藍光/DVD、音樂格式，支援一鍵全選或分類關聯。

---

## 🛠️ 本地編譯與自動化測試

本專案使用 Windows 內建 `.NET Framework 4.x` (`csc.exe`) 編譯，無須安裝 Visual Studio：
* **一鍵編譯**：雙擊 [`build.bat`](./build.bat)
* **執行 5 項自動化介面與核心功能驗收測試**：
  ```cmd
  LightView.exe --self-test
  ```
* **本地版本快照備份與還原**：雙擊 [`version_manager.bat`](./version_manager.bat)
