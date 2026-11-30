using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace LightView
{
    public class MainForm : Form
    {
        private List<PhotoItem> _photos = new List<PhotoItem>();
        private int _currentIndex = -1;
        private int _thumbLoadGeneration = 0;
        private Bitmap _currentRawBitmap;
        private Bitmap _displayRawBitmap;
        private Bitmap _currentAdjustedBitmap;
        private Bitmap _heroAppIconBmp;
        private PhotoAdjustment _clipboardAdjustment;

        // Viewport state
        private float _zoom = 1.0f;
        private PointF _panOffset = PointF.Empty;
        private bool _isPanning = false;
        private Point _panStartMouse;
        private PointF _panStartOffset;
        private bool _holdingSpaceForOriginal = false;
        private bool _isFullScreen = false;
        private FormWindowState _prevWindowState;
        private FormBorderStyle _prevBorderStyle;

        // Home screen interactive cards (6 clean Apple squircle cards)
        private RectangleF[] _homeCardRects = new RectangleF[6];
        private int _hoveredHomeCard = -1;

        // UI Controls
        private Panel _topBar;
        private Panel _leftSidebar;
        private FolderBrowserPanel _folderBrowser;
        private Label _lblBatchStatus;
        private Panel _centerHost;
        private Panel _viewModeSubBar;
        private Label _lblCurrentPathBreadcrumb;
        private AppleButton _btnModeGrid;
        private AppleButton _btnModeSingle;
        private AppleSlider _tbGridThumbSize;
        private AppleThumbnailGrid _thumbGrid;
        private DocumentPreviewHost _docPreviewHost;
        private Panel _contentStage;
        private bool _isGridMode = false;
        private int _inlinePlayingIndex = -1;
        private long _lastGridMediaClickTick = 0;
        private int _lastGridMediaClickIndex = -1;
        private string _currentFolderPathLoaded = "";
        private Panel _rightPanel;
        private AppleButton _btnToggleRightPanel;
        private AppleButton _btnToggleLeftSidebar;
        private AppleButton _btnToolsMenu;
        private AppleButton _btnExportMain;
        private AppleButton _btnFullMain;
        private ContextMenuStrip _openMenu;
        private ContextMenuStrip _toolsMenu;
        private Dictionary<string, ToolbarToolDef> _allToolDefs = new Dictionary<string, ToolbarToolDef>();
        private List<string> _orderedAllToolIds = new List<string>();
        private List<string> _pinnedToolIds = new List<string>();
        private List<AppleButton> _dynamicPinnedButtons = new List<AppleButton>();
        private AppleButton _draggingToolbarBtn;
        private Point _toolbarDragStartPt;
        private bool _isDraggingToolbarBtn = false;
        private bool _userOpenedRightPanel = false;
        private bool _prevLeftVisibleBeforeFs = false;
        private bool _prevRightVisibleBeforeFs = false;
        private DoubleBufferedPanel _viewerCanvas;

        // Media Playback Controls (Audio / Video / DVD / Blu-ray)
        private NativeMediaPlayerHost _mediaPlayer;
        private Panel _mediaControlBar;
        private AppleButton _btnMediaPlayPause;
        private AppleButton _btnMediaStop;
        private AppleSlider _tbMediaSeek;
        private Label _lblMediaTime;
        private AppleSlider _tbMediaVolume;
        private AppleButton _btnMediaSpeed;
        private AppleButton _btnMediaLoop;
        private AppleButton _btnSnapToWallpaper;
        private bool _updatingMediaUi = false;

        // Apple Sliders
        private AppleSlider _tbBrightness;
        private AppleSlider _tbContrast;
        private AppleSlider _tbHighlights;
        private AppleSlider _tbShadows;
        private Label _lblBrightVal;
        private Label _lblContrastVal;
        private Label _lblHighVal;
        private Label _lblShadowVal;
        private Label _lblPhotoInfo;
        private bool _suppressSliderEvents = false;

        // Toast notification
        private string _toastText = "";
        private System.Windows.Forms.Timer _toastTimer;
        private ScreenRecordAndStudioDialog _activeStudioDialog;
        private ScreenshotCenterDialog _activeScreenshotDialog;

        public MainForm(string initialPath)
        {
            _heroAppIconBmp = AppleTheme.RenderAppIconBitmap(112);
            InitializeComponent();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }

            if (!string.IsNullOrEmpty(initialPath))
            {
                LoadPath(initialPath);
            }
        }

        public const string AppVersion = "v3.6.0";
        public const string AppAuthor = "Matt";

        private void InitializeComponent()
        {
            AppleTheme.LoadSavedDarkModePreference();
            this.Text = "LightView " + AppVersion + "  —  開發及設計者：" + AppAuthor;
            this.Size = new Size(1360, 840);
            this.MinimumSize = new Size(980, 640);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.25f);
            this.KeyPreview = true;
            this.AllowDrop = true;

            this.DragEnter += MainForm_DragEnter;
            this.DragDrop += MainForm_DragDrop;
            this.KeyDown += MainForm_KeyDown;
            this.KeyUp += MainForm_KeyUp;
            this.FormClosing += MainForm_FormClosing;

            _toastTimer = new System.Windows.Forms.Timer { Interval = 2600 };
            _toastTimer.Tick += (s, e) =>
            {
                _toastText = "";
                _toastTimer.Stop();
                if (_thumbGrid != null) _thumbGrid.ToastText = "";
                _viewerCanvas.Invalidate();
            };

            BuildTopToolbar();
            BuildLeftSidebar();
            BuildRightPanel();
            BuildCenterCanvas();

            // Critical WinForms Dock Z-Order:
            // Controls at the back (highest index) are docked FIRST; index 0 is docked LAST.
            // _topBar must be at the very back so it spans the full 100% width of the window without being blocked by _leftSidebar or _rightPanel!
            _topBar.SendToBack();
            _centerHost.BringToFront();
        }

        private void InitCustomizableToolRegistry()
        {
            _allToolDefs.Clear();
            _orderedAllToolIds.Clear();

            Action<ToolbarToolDef> reg = (d) =>
            {
                _allToolDefs[d.Id] = d;
                _orderedAllToolIds.Add(d.Id);
            };

            reg(new ToolbarToolDef { Id = "tone", ShortLabel = "調光", MenuLabel = "✨  光影與色調調整面板   (I)", Tooltip = "展開或收合右側「光影與色調調整」面板 (快速鍵 I)", IconType = AppleIconType.MagicWand, IconColor = AppleTheme.AccentOrange, ButtonWidth = 74, ExecuteAction = () => ToggleRightPanel() });
            reg(new ToolbarToolDef { Id = "annotate", ShortLabel = "標註/裁切", MenuLabel = "✏️  截圖標註 · 個資馬賽克 · 自由裁切   (B)", Tooltip = "紅框、箭頭、文字、個資打碼馬賽克與比例裁切工作室 (快速鍵 B)", IconType = AppleIconType.Sparkles, IconColor = Color.FromArgb(239, 68, 68), ButtonWidth = 100, ExecuteAction = () => OpenAnnotateAndCropDialog() });
            reg(new ToolbarToolDef { Id = "wallpaper", ShortLabel = "設為桌布", MenuLabel = "🖼️  智慧桌布排版 (不擋主體)   (W)", Tooltip = "智慧桌布排版（蘋果主畫面/鎖屏/電腦置中不擋主體，快速鍵 W）", IconType = AppleIconType.Wallpaper, IconColor = AppleTheme.AccentGreen, ButtonWidth = 96, ExecuteAction = () => OpenWallpaperStudio() });
            reg(new ToolbarToolDef { Id = "slideshow_now", ShortLabel = "從此張輪播", MenuLabel = "▶  從目前照片開始純淨輪播 (基本轉場·右鍵可勾選時間/氣象)   (Shift+F5)", Tooltip = "從目前照片開始純淨輪播（預設無時間/氣象、基本柔和淡入淡出，播放中右鍵或按 S 可隨時勾選，Shift+F5）", IconType = AppleIconType.Play, IconColor = AppleTheme.AccentBlue, ButtonWidth = 104, ExecuteAction = () => StartSlideshowFromCurrentPhoto() });
            reg(new ToolbarToolDef { Id = "slideshow", ShortLabel = "投影片/保護", MenuLabel = "🎞️  蘋果動態投影片 & iOS 時間天氣螢幕保護設定   (F5)", Tooltip = "設定轉場特效、iOS 時間天氣並將此資料夾設為 Windows 螢幕保護程式 (F5)", IconType = AppleIconType.Play, IconColor = Color.FromArgb(168, 85, 247), ButtonWidth = 108, ExecuteAction = () => OpenSlideshowAndScreensaverDialog() });
            reg(new ToolbarToolDef { Id = "screenshot", ShortLabel = "長截圖", MenuLabel = "✂️  螢幕截圖 & 網頁捲動長截圖   (Ctrl+Shift+S)", Tooltip = "螢幕截圖 & 網頁捲動長截圖中心 (Ctrl+Shift+S)", IconType = AppleIconType.Fullscreen, IconColor = Color.FromArgb(14, 165, 233), ButtonWidth = 82, ExecuteAction = () => OpenScreenshotCenterDialog() });
            reg(new ToolbarToolDef { Id = "record", ShortLabel = "錄影後製", MenuLabel = "🎬  螢幕錄影 & MP4/GIF 字幕開場後製   (Ctrl+R)", Tooltip = "螢幕錄影錄音 & MP4 / 動態 GIF 字幕開場後製工作室 (Ctrl+R)", IconType = AppleIconType.Video, IconColor = Color.FromArgb(225, 29, 72), ButtonWidth = 96, ExecuteAction = () => OpenScreenStudioDialog() });
            reg(new ToolbarToolDef { Id = "gifmaker", ShortLabel = "製作GIF", MenuLabel = "🎞️  多張照片合成動態 GIF 動圖", Tooltip = "將多張照片一鍵合成循環播放的動態 GIF 圖片（LINE / 簡報免按播放）", IconType = AppleIconType.Video, IconColor = Color.FromArgb(236, 72, 153), ButtonWidth = 88, ExecuteAction = () => OpenGifMakerDialog() });
            reg(new ToolbarToolDef { Id = "exif", ShortLabel = "EXIF/去個資", MenuLabel = "📷  EXIF 相機資訊 & 一鍵清除 GPS 隱私", Tooltip = "檢視相機拍攝參數與 GPS 位置，一鍵清除個資保護隱私", IconType = AppleIconType.Photo, IconColor = Color.FromArgb(16, 185, 129), ButtonWidth = 112, ExecuteAction = () => OpenExifAndPrivacyDialog() });
            reg(new ToolbarToolDef { Id = "watermark", ShortLabel = "浮水印/改名", MenuLabel = "💧  批次加浮水印 & 批次重新命名工具", Tooltip = "為整批照片加上半透明/斜紋浮水印，或一鍵批次序號重新命名", IconType = AppleIconType.Copy, IconColor = Color.FromArgb(59, 130, 246), ButtonWidth = 110, ExecuteAction = () => OpenWatermarkAndRenameDialog() });
            reg(new ToolbarToolDef { Id = "disc", ShortLabel = "DVD/藍光", MenuLabel = "💿  DVD / 藍光光碟播放中心   (Ctrl+D)", Tooltip = "開啟 DVD (VIDEO_TS)、藍光 (BDMV) 或 ISO 光碟 (Ctrl+D)", IconType = AppleIconType.Disc, IconColor = Color.FromArgb(79, 70, 229), ButtonWidth = 100, ExecuteAction = () => OpenDiscDialog() });
            reg(new ToolbarToolDef { Id = "heic", ShortLabel = "萬用轉檔", MenuLabel = "🔄  一鍵萬用轉檔 (WebP / AVIF / HEIC / RAW ➔ JPG / PNG / ICO / PDF)   (Ctrl+H)", Tooltip = "一鍵將網頁 WebP、AVIF、JFIF、手機 HEIC 與相機 RAW 批次轉成 JPG / PNG / BMP / TIFF / ICO / PDF (Ctrl+H)", IconType = AppleIconType.iPhone, IconColor = AppleTheme.AccentOrange, ButtonWidth = 96, ExecuteAction = () => ConvertHeicToJpgAction() });
            reg(new ToolbarToolDef { Id = "pdf", ShortLabel = "轉PDF", MenuLabel = "📄  照片批次轉 PDF 檔案   (Ctrl+Shift+P)", Tooltip = "將照片批次轉成 PDF (Ctrl+Shift+P)", IconType = AppleIconType.PdfDoc, IconColor = AppleTheme.AccentPink, ButtonWidth = 82, ExecuteAction = () => OpenPdfDialog() });
            reg(new ToolbarToolDef { Id = "autoexp", ShortLabel = "自動曝光", MenuLabel = "🪄  自動最佳化曝光   (A)", Tooltip = "一鍵自動最佳化曝光與陰影 (A)", IconType = AppleIconType.Sparkles, IconColor = AppleTheme.AccentOrange, ButtonWidth = 96, ExecuteAction = () => RunAutoExposure() });
            reg(new ToolbarToolDef { Id = "print", ShortLabel = "列印", MenuLabel = "🖨️  列印相片多版面 / PDF・Word・Excel 文件多頁預覽列印   (Ctrl+P)", Tooltip = "相片多版面列印，或對選取的 PDF / Word / Excel / PPT 開啟文件多頁預覽與列印 (Ctrl+P)", IconType = AppleIconType.Printer, IconColor = AppleTheme.TextPrimary, ButtonWidth = 76, ExecuteAction = () => PrintCurrentPhoto() });
            reg(new ToolbarToolDef { Id = "theme", ShortLabel = "日夜模式", MenuLabel = "🌗  切換蘋果白晝 / 暗夜深邃模式   (D)", Tooltip = "一鍵切換清爽蘋果白晝模式與 macOS 暗夜深邃護眼模式 (快速鍵 D)", IconType = AppleIconType.Sparkles, IconColor = Color.FromArgb(245, 158, 11), ButtonWidth = 94, ExecuteAction = () => ToggleLightDarkTheme() });
            reg(new ToolbarToolDef { Id = "assoc", ShortLabel = "檔案關聯", MenuLabel = "🔗  PotPlayer 風格一鍵檔案關聯設定…", Tooltip = "PotPlayer 風格一鍵設定圖片、影片、音樂、DVD/藍光檔案關聯", IconType = AppleIconType.LinkAssoc, IconColor = AppleTheme.AccentBlue, ButtonWidth = 96, ExecuteAction = () => RegisterAsDefaultViewer() });

            _pinnedToolIds = ToolbarConfigManager.LoadPinnedToolIds(_allToolDefs);
        }

        private void BuildTopToolbar()
        {
            InitCustomizableToolRegistry();

            // v2.1 Ultra-Clean Single-Row macOS Preview Style Customizable Toolbar (54px height, drag-to-reorder & pin!)
            _topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 54,
                BackColor = Color.FromArgb(252, 253, 255),
                Padding = new Padding(12, 8, 12, 8)
            };

            // Right-clicking anywhere on the toolbar opens the macOS-style "Customize Toolbar..." dialog
            ContextMenuStrip barCtx = new ContextMenuStrip { Renderer = new AppleMenuRenderer(), ShowImageMargin = false, BackColor = Color.White };
            AddAppleMenuItem(barCtx, "⚙️  自訂頂部工具列 (自由拖曳釘選與排序)…", (s, e) => OpenCustomizeToolbarDialog());
            AddAppleMenuItem(barCtx, "↺  恢復預設精簡工具列", (s, e) =>
            {
                ApplyPinnedTools(new List<string>(ToolbarConfigManager.DefaultPinnedIds), true);
                ShowToast("已恢復預設精簡單列工具列");
            });
            _topBar.ContextMenuStrip = barCtx;

            BuildOpenDropdownMenu();

            // Fixed Left Group (File & Navigation + Rotate)
            int xL = 56;
            int y = 10;

            AddCleanToolbarBtn("開啟 ▾", AppleIconType.Photo, "開啟照片/影片/音樂、資料夾或 DVD/藍光光碟 (Ctrl+O)", ref xL, y, 86, false, false, AppleTheme.AccentBlue, (s, e) =>
            {
                AppleButton b = (AppleButton)s;
                _openMenu.Show(b, new Point(0, b.Height + 4));
            });

            _btnToggleLeftSidebar = AddCleanToolbarBtn("", AppleIconType.Sidebar, "展開或收合左側「資料夾檔案瀏覽器」側欄 (Tab)", ref xL, y, 36, false, true, AppleTheme.TextPrimary, (s, e) => ToggleSidebar());
            xL += 6;
            AddCleanToolbarBtn("", AppleIconType.ChevronLeft, "上一張 / 上一部 (←)", ref xL, y, 34, false, true, AppleTheme.TextPrimary, (s, e) => NavigatePhoto(-1));
            AddCleanToolbarBtn("", AppleIconType.ChevronRight, "下一張 / 下一部 (→)", ref xL, y, 34, false, true, AppleTheme.TextPrimary, (s, e) => NavigatePhoto(1));
            xL += 10;
            AddCleanToolbarBtn("", AppleIconType.RotateLeft, "向左旋轉 90°", ref xL, y, 34, false, true, AppleTheme.TextPrimary, (s, e) => RotateCurrent(-90));
            AddCleanToolbarBtn("", AppleIconType.RotateRight, "向右旋轉 90° (R)", ref xL, y, 34, false, true, AppleTheme.TextPrimary, (s, e) => RotateCurrent(90));

            // Right-Aligned Fixed Group (Toolbox Popover + Single Accent Blue Export Button + Fullscreen)
            _btnToolsMenu = new AppleButton
            {
                Text = "更多工具 ▾",
                IconType = AppleIconType.Sparkles,
                IconColor = Color.FromArgb(99, 102, 241),
                IsPrimary = false,
                IsBorderless = false,
                BaseColor = AppleTheme.BgPill,
                HoverColor = AppleTheme.BgPillHover,
                Size = new Size(104, 34),
                CornerRadius = 9f,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _btnToolsMenu.Click += (s, e) =>
            {
                RebuildToolsDropdownMenu();
                _toolsMenu.Show(_btnToolsMenu, new Point(_btnToolsMenu.Width - _toolsMenu.Width, _btnToolsMenu.Height + 4));
            };
            new ToolTip().SetToolTip(_btnToolsMenu, "檢視未釘選工具、釘選/拖移工具到頂部選單列");

            _btnExportMain = new AppleButton
            {
                Text = "匯出",
                IconType = AppleIconType.ExportShare,
                IconColor = Color.White,
                IsPrimary = true,
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                Size = new Size(80, 34),
                CornerRadius = 9f,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _btnExportMain.Click += (s, e) => OpenExportDialog(false);
            new ToolTip().SetToolTip(_btnExportMain, "批次匯出或壓縮轉小檔 (Ctrl+E)");

            _btnFullMain = new AppleButton
            {
                Text = "",
                IconType = AppleIconType.Fullscreen,
                IconColor = AppleTheme.TextPrimary,
                IsPrimary = false,
                IsBorderless = true,
                BaseColor = Color.Transparent,
                HoverColor = AppleTheme.BgPill,
                Size = new Size(34, 34),
                CornerRadius = 9f,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _btnFullMain.Click += (s, e) => ToggleFullScreen();
            new ToolTip().SetToolTip(_btnFullMain, "切換全螢幕檢視 (F11)");

            _topBar.Controls.Add(_btnToolsMenu);
            _topBar.Controls.Add(_btnExportMain);
            _topBar.Controls.Add(_btnFullMain);
            _topBar.Resize += (s, e) => LayoutRightAndDynamicToolbarButtons();

            _topBar.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                if (_heroAppIconBmp != null)
                {
                    e.Graphics.DrawImage(_heroAppIconBmp, new Rectangle(14, 10, 34, 34));
                }
                using (Pen vDiv = new Pen(Color.FromArgb(228, 234, 242), 1f))
                using (Pen bottomDiv = new Pen(AppleTheme.BorderSubtle, 1f))
                {
                    e.Graphics.DrawLine(vDiv, 345, 15, 345, _topBar.Height - 15);
                    e.Graphics.DrawLine(bottomDiv, 0, _topBar.Height - 1, _topBar.Width, _topBar.Height - 1);
                }
            };
            _topBar.MouseUp += (s, e) =>
            {
                if (e.Button == MouseButtons.Left && e.X >= 10 && e.X <= 52 && e.Y >= 6 && e.Y <= 48)
                {
                    OpenAboutDialog();
                }
            };

            this.Controls.Add(_topBar);
            RebuildDynamicPinnedToolbarButtons();
            RebuildToolsDropdownMenu();
        }

        private void BuildOpenDropdownMenu()
        {
            Font menuFont = new Font("Microsoft JhengHei UI", 9.5f);
            _openMenu = new ContextMenuStrip
            {
                Renderer = new AppleMenuRenderer(),
                ShowImageMargin = false,
                Font = menuFont,
                Padding = new Padding(4, 6, 4, 6),
                BackColor = Color.White
            };
            AddAppleMenuItem(_openMenu, "🖼️  開啟照片 / 影片 / 音樂檔…   (Ctrl+O)", (s, e) => OpenFilesDialog());
            AddAppleMenuItem(_openMenu, "📂  開啟整個相簿 / 媒體資料夾…   (Ctrl+Shift+O)", (s, e) => OpenFolderDialog());
            _openMenu.Items.Add(new ToolStripSeparator());
            AddAppleMenuItem(_openMenu, "💿  開啟 DVD / 藍光光碟 / ISO…   (Ctrl+D)", (s, e) => OpenDiscDialog());
        }

        // Rebuilds the "更多工具 ▾" Popover dynamically: shows unpinned tools first, plus a one-click "⚙️ 自訂工具列 (拖曳釘選與排序)…" entry!
        private void RebuildToolsDropdownMenu()
        {
            if (_toolsMenu != null) _toolsMenu.Dispose();

            Font menuFont = new Font("Microsoft JhengHei UI", 9.5f);
            _toolsMenu = new ContextMenuStrip
            {
                Renderer = new AppleMenuRenderer(),
                ShowImageMargin = false,
                Font = menuFont,
                Padding = new Padding(4, 6, 4, 6),
                BackColor = Color.White
            };

            // 1. Unpinned tools (not currently on top bar)
            int unpinnedCount = 0;
            foreach (string id in _orderedAllToolIds)
            {
                if (!_pinnedToolIds.Contains(id) && _allToolDefs.ContainsKey(id))
                {
                    ToolbarToolDef def = _allToolDefs[id];
                    ToolStripMenuItem mi = new ToolStripMenuItem(def.MenuLabel)
                    {
                        Padding = new Padding(10, 6, 14, 6),
                        ForeColor = AppleTheme.TextPrimary
                    };
                    mi.Click += (s, e) => def.ExecuteAction();
                    _toolsMenu.Items.Add(mi);
                    unpinnedCount++;
                }
            }

            if (unpinnedCount == 0)
            {
                ToolStripMenuItem emptyTip = new ToolStripMenuItem("（所有工具皆已釘選在頂部工具列）")
                {
                    Enabled = false,
                    Padding = new Padding(10, 5, 14, 5)
                };
                _toolsMenu.Items.Add(emptyTip);
            }

            // 2. Quick Submenu: "📌 快速釘選 / 移出工具列"
            _toolsMenu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem pinSub = new ToolStripMenuItem("📌  快速釘選 / 移出頂部工具列")
            {
                Padding = new Padding(10, 6, 14, 6),
                ForeColor = AppleTheme.AccentBlue
            };
            foreach (string id in _orderedAllToolIds)
            {
                ToolbarToolDef def = _allToolDefs[id];
                bool isPinned = _pinnedToolIds.Contains(id);
                ToolStripMenuItem toggleItem = new ToolStripMenuItem((isPinned ? "✓  " : "     ") + def.ShortLabel + " — " + def.Tooltip.Split('（', '(')[0].Trim())
                {
                    Padding = new Padding(8, 5, 12, 5),
                    ForeColor = isPinned ? AppleTheme.AccentBlue : AppleTheme.TextPrimary
                };
                string capturedId = id;
                toggleItem.Click += (s, e) =>
                {
                    List<string> next = new List<string>(_pinnedToolIds);
                    if (next.Contains(capturedId)) next.Remove(capturedId);
                    else next.Add(capturedId);
                    ApplyPinnedTools(next, true);
                };
                pinSub.DropDownItems.Add(toggleItem);
            }
            _toolsMenu.Items.Add(pinSub);

            // 3. Full macOS Drag-and-Drop Customize Toolbar Dialog & About Dialog
            AddAppleMenuItem(_toolsMenu, "⚙️  自訂工具列（拖曳釘選與排序）…", (s, e) => OpenCustomizeToolbarDialog());
            _toolsMenu.Items.Add(new ToolStripSeparator());
            AddAppleMenuItem(_toolsMenu, "ℹ️  關於 LightView (" + AppVersion + " · 開發及設計者：" + AppAuthor + ")", (s, e) => OpenAboutDialog());
        }

        // Rebuilds dynamic pinned buttons in the center zone of _topBar, supporting live left/right mouse drag reordering!
        private void RebuildDynamicPinnedToolbarButtons()
        {
            foreach (AppleButton oldBtn in _dynamicPinnedButtons)
            {
                _topBar.Controls.Remove(oldBtn);
                oldBtn.Dispose();
            }
            _dynamicPinnedButtons.Clear();
            _btnToggleRightPanel = null;

            foreach (string id in _pinnedToolIds)
            {
                if (!_allToolDefs.ContainsKey(id)) continue;
                ToolbarToolDef def = _allToolDefs[id];

                AppleButton btn = new AppleButton
                {
                    Text = def.ShortLabel,
                    IconType = def.IconType,
                    IconColor = def.IconColor,
                    IsPrimary = false,
                    IsBorderless = true,
                    BaseColor = Color.Transparent,
                    HoverColor = AppleTheme.BgPill,
                    Size = new Size(def.ButtonWidth, 34),
                    CornerRadius = 9f,
                    Tag = def.Id
                };

                // Direct toolbar drag-to-reorder (hold left mouse and drag horizontally > 14px to swap order, or drag downward > 44px to unpin!)
                // Right-click on any pinned button lets you unpin it in 1 click!
                ContextMenuStrip btnMenu = new ContextMenuStrip { Renderer = new AppleMenuRenderer(), ShowImageMargin = false, BackColor = Color.White };
                string capturedId = def.Id;
                AddAppleMenuItem(btnMenu, "📤  從頂部工具列移出「" + def.ShortLabel + "」回更多工具", (s, e) =>
                {
                    List<string> next = new List<string>(_pinnedToolIds);
                    next.Remove(capturedId);
                    ApplyPinnedTools(next, true);
                    ShowToast("已將「" + def.ShortLabel + "」移回「更多工具 ▾」");
                });
                btnMenu.Items.Add(new ToolStripSeparator());
                AddAppleMenuItem(btnMenu, "⚙️  自訂頂部工具列 (拖曳排序)…", (s, e) => OpenCustomizeToolbarDialog());
                btn.ContextMenuStrip = btnMenu;

                btn.MouseDown += DynamicToolbarBtn_MouseDown;
                btn.MouseMove += DynamicToolbarBtn_MouseMove;
                btn.MouseUp += DynamicToolbarBtn_MouseUp;

                ToolTip tt = new ToolTip();
                tt.SetToolTip(btn, def.Tooltip + "\n（提示：左右拖曳可調整順序，右鍵可移回「更多工具」）");

                if (def.Id == "tone")
                {
                    _btnToggleRightPanel = btn;
                    if (_rightPanel != null && _rightPanel.Visible)
                    {
                        btn.IsPrimary = true;
                        btn.IsBorderless = false;
                        btn.BaseColor = AppleTheme.AccentBlue;
                        btn.HoverColor = AppleTheme.AccentBlueHover;
                        btn.IconColor = Color.White;
                    }
                }

                _topBar.Controls.Add(btn);
                _dynamicPinnedButtons.Add(btn);
            }

            LayoutRightAndDynamicToolbarButtons();
        }

        private void LayoutRightAndDynamicToolbarButtons()
        {
            if (_topBar == null || _btnFullMain == null) return;
            int y = 10;
            int rightEdge = _topBar.ClientSize.Width - 14;
            _btnFullMain.Location = new Point(rightEdge - _btnFullMain.Width, y);
            _btnExportMain.Location = new Point(_btnFullMain.Left - 8 - _btnExportMain.Width, y);
            _btnToolsMenu.Location = new Point(_btnExportMain.Left - 8 - _btnToolsMenu.Width, y);

            // Layout dynamic pinned buttons starting at x = 356 up to (_btnToolsMenu.Left - 10)
            int x = 356;
            int maxRight = _btnToolsMenu.Left - 10;
            foreach (AppleButton btn in _dynamicPinnedButtons)
            {
                if (x + btn.Width <= maxRight)
                {
                    btn.Visible = true;
                    btn.Location = new Point(x, y);
                    x += btn.Width + 4;
                }
                else
                {
                    // Gracefully hide overflow buttons if user shrinks window very narrow (still reachable in 更多工具!)
                    btn.Visible = false;
                }
            }
        }

        private void DynamicToolbarBtn_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _draggingToolbarBtn = (AppleButton)sender;
                _toolbarDragStartPt = _topBar.PointToClient(Cursor.Position);
                _isDraggingToolbarBtn = false;
            }
        }

        private void DynamicToolbarBtn_MouseMove(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || _draggingToolbarBtn == null) return;
            Point curPt = _topBar.PointToClient(Cursor.Position);

            if (!_isDraggingToolbarBtn && (Math.Abs(curPt.X - _toolbarDragStartPt.X) > 12 || Math.Abs(curPt.Y - _toolbarDragStartPt.Y) > 12))
            {
                _isDraggingToolbarBtn = true;
                _draggingToolbarBtn.Cursor = Cursors.SizeAll;
                _draggingToolbarBtn.BringToFront();
            }

            if (_isDraggingToolbarBtn)
            {
                // Visual drag preview along X axis
                int newX = Math.Max(356, Math.Min(_btnToolsMenu.Left - _draggingToolbarBtn.Width - 6, curPt.X - _draggingToolbarBtn.Width / 2));
                _draggingToolbarBtn.Location = new Point(newX, 10);

                // Check if dragged past a neighbor's center -> swap in _pinnedToolIds live!
                int myIdx = _dynamicPinnedButtons.IndexOf(_draggingToolbarBtn);
                for (int i = 0; i < _dynamicPinnedButtons.Count; i++)
                {
                    if (i == myIdx) continue;
                    AppleButton other = _dynamicPinnedButtons[i];
                    if (!other.Visible) continue;
                    int otherMid = other.Left + other.Width / 2;
                    if ((myIdx < i && curPt.X > otherMid) || (myIdx > i && curPt.X < otherMid))
                    {
                        string myId = (string)_draggingToolbarBtn.Tag;
                        _pinnedToolIds.Remove(myId);
                        _pinnedToolIds.Insert(i, myId);

                        _dynamicPinnedButtons.RemoveAt(myIdx);
                        _dynamicPinnedButtons.Insert(i, _draggingToolbarBtn);

                        // Reposition non-dragged siblings immediately for smooth macOS fluid shuffle!
                        int rx = 356;
                        for (int k = 0; k < _dynamicPinnedButtons.Count; k++)
                        {
                            AppleButton b = _dynamicPinnedButtons[k];
                            if (b != _draggingToolbarBtn)
                                b.Location = new Point(rx, 10);
                            rx += b.Width + 4;
                        }
                        break;
                    }
                }
            }
        }

        private void DynamicToolbarBtn_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || _draggingToolbarBtn == null) return;
            AppleButton btn = _draggingToolbarBtn;
            bool wasDragged = _isDraggingToolbarBtn;
            _draggingToolbarBtn = null;
            _isDraggingToolbarBtn = false;
            btn.Cursor = Cursors.Hand;

            Point curPt = _topBar.PointToClient(Cursor.Position);
            string toolId = btn.Tag as string;

            if (wasDragged)
            {
                // If user dragged the button downward off the top bar (Y > 64), unpin it cleanly like macOS Finder!
                if (curPt.Y > _topBar.Height + 14 && !string.IsNullOrEmpty(toolId))
                {
                    string lbl = _allToolDefs.ContainsKey(toolId) ? _allToolDefs[toolId].ShortLabel : toolId;
                    List<string> next = new List<string>(_pinnedToolIds);
                    next.Remove(toolId);
                    ApplyPinnedTools(next, true);
                    ShowToast("已將「" + lbl + "」拖離頂部並收回「更多工具 ▾」");
                }
                else
                {
                    ToolbarConfigManager.SavePinnedToolIds(_pinnedToolIds);
                    LayoutRightAndDynamicToolbarButtons();
                    ShowToast("✨ 已更新頂部工具列順序");
                }
            }
            else
            {
                // Normal click! Execute the tool action
                if (!string.IsNullOrEmpty(toolId) && _allToolDefs.ContainsKey(toolId))
                {
                    _allToolDefs[toolId].ExecuteAction();
                }
            }
        }

        public void ApplyPinnedTools(List<string> newPinnedIds, bool saveToDisk)
        {
            _pinnedToolIds = new List<string>();
            foreach (string id in newPinnedIds)
            {
                if (_allToolDefs.ContainsKey(id) && !_pinnedToolIds.Contains(id))
                    _pinnedToolIds.Add(id);
            }
            if (saveToDisk)
                ToolbarConfigManager.SavePinnedToolIds(_pinnedToolIds);

            RebuildDynamicPinnedToolbarButtons();
            RebuildToolsDropdownMenu();
        }

        public void OpenAboutDialog()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "關於 LightView";
                dlg.Size = new Size(440, 390);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.BackColor = Color.White;
                dlg.ForeColor = AppleTheme.TextPrimary;
                dlg.Font = new Font("Microsoft JhengHei UI", 9.5f);
                try { dlg.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }

                PictureBox picIcon = new PictureBox
                {
                    Image = AppleTheme.RenderAppIconBitmap(84),
                    SizeMode = PictureBoxSizeMode.CenterImage,
                    Location = new Point(170, 22),
                    Size = new Size(88, 88),
                    BackColor = Color.Transparent
                };

                Label lblName = new Label
                {
                    Text = "LightView 全能影音工作室",
                    Font = new Font("Microsoft JhengHei UI", 12.5f, FontStyle.Bold),
                    ForeColor = AppleTheme.TextPrimary,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(20, 118),
                    Size = new Size(384, 28)
                };

                Label lblVer = new Label
                {
                    Text = "版本號：" + AppVersion + " (Apple 極致清爽旗艦版)",
                    Font = new Font("Microsoft JhengHei UI", 9.75f, FontStyle.Bold),
                    ForeColor = AppleTheme.AccentBlue,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(20, 150),
                    Size = new Size(384, 24)
                };

                Label lblAuthor = new Label
                {
                    Text = "開發及設計者：" + AppAuthor,
                    Font = new Font("Microsoft JhengHei UI", 11.0f, FontStyle.Bold),
                    ForeColor = Color.FromArgb(30, 41, 59),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(20, 180),
                    Size = new Size(384, 26)
                };

                Label lblDesc = new Label
                {
                    Text = "看圖調光 · 智慧桌布 · 經典多格相片列印\nmacOS 動態投影片 & iOS 時間天氣螢幕保護程式\n影音 / DVD / 藍光播放 · H.264 MP4 後製 · 防廣告長截圖",
                    Font = new Font("Microsoft JhengHei UI", 8.5f),
                    ForeColor = AppleTheme.TextSecondary,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(20, 214),
                    Size = new Size(384, 62)
                };

                AppleButton btnGitHub = new AppleButton
                {
                    Text = "🌐 前往 GitHub 專案與下載頁",
                    Location = new Point(44, 290),
                    Size = new Size(216, 36),
                    CornerRadius = 9f,
                    Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold)
                };
                btnGitHub.Click += (s, e) => { try { Process.Start("https://github.com/mic1491/LightView"); } catch { } };

                AppleButton btnOk = new AppleButton
                {
                    Text = "確定",
                    Location = new Point(272, 290),
                    Size = new Size(108, 36),
                    IsPrimary = true,
                    BaseColor = AppleTheme.AccentBlue,
                    HoverColor = AppleTheme.AccentBlueHover,
                    CornerRadius = 9f,
                    Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold)
                };
                btnOk.Click += (s, e) => dlg.Close();

                dlg.Controls.AddRange(new Control[] { picIcon, lblName, lblVer, lblAuthor, lblDesc, btnGitHub, btnOk });
                dlg.ShowDialog(this);
            }
        }

        public void OpenCustomizeToolbarDialog()
        {
            using (CustomizeToolbarDialog dlg = new CustomizeToolbarDialog(
                _allToolDefs,
                _orderedAllToolIds,
                _pinnedToolIds,
                (liveIds) => ApplyPinnedTools(liveIds, true)))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    ShowToast("✨ 已儲存您的自訂頂部工具列配置！");
                }
            }
        }

        private void AddAppleMenuItem(ContextMenuStrip menu, string text, EventHandler onClick)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text)
            {
                Padding = new Padding(10, 6, 14, 6),
                ForeColor = AppleTheme.TextPrimary
            };
            item.Click += onClick;
            menu.Items.Add(item);
        }

        private AppleButton AddCleanToolbarBtn(string text, AppleIconType icon, string tooltip, ref int x, int y, int width, bool isPrimary, bool isBorderless, Color iconColor, EventHandler onClick)
        {
            AppleButton btn = new AppleButton
            {
                Text = text,
                IconType = icon,
                IconColor = iconColor,
                IsPrimary = isPrimary,
                IsBorderless = isBorderless,
                BaseColor = isBorderless ? Color.Transparent : AppleTheme.BgPill,
                HoverColor = isBorderless ? AppleTheme.BgPill : AppleTheme.BgPillHover,
                Location = new Point(x, y),
                Size = new Size(width, 34),
                CornerRadius = 9f
            };
            btn.Click += onClick;
            ToolTip tt = new ToolTip();
            tt.SetToolTip(btn, tooltip);
            _topBar.Controls.Add(btn);
            x += width + 4;
            return btn;
        }

        private void BuildLeftSidebar()
        {
            // v3.3.0: Left sidebar is dedicated purely to the macOS Finder Folder Tree Browser!
            // Clicking any folder immediately displays its Thumbnails Grid Wall in the spacious right workspace!
            _leftSidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 256,
                BackColor = AppleTheme.BgSidebar,
                Padding = new Padding(10, 10, 10, 10),
                Visible = true // Visible by default so users can browse Desktop / Pictures / Drives right away (toggle anytime via Tab)!
            };
            _leftSidebar.Paint += (s, e) =>
            {
                using (Pen divPen = new Pen(AppleTheme.BorderSubtle, 1f))
                {
                    e.Graphics.DrawLine(divPen, _leftSidebar.Width - 1, 0, _leftSidebar.Width - 1, _leftSidebar.Height);
                }
            };

            _lblBatchStatus = new Label
            {
                Text = "點選上方資料夾瀏覽縮圖",
                Dock = DockStyle.Bottom,
                Height = 26,
                ForeColor = AppleTheme.AccentBlue,
                Font = new Font("Microsoft JhengHei UI", 8.25f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };

            _folderBrowser = new FolderBrowserPanel();
            _folderBrowser.FolderSelected += (s, dirPath) =>
            {
                bool usedSubfolders;
                LoadFolder(dirPath, null, true, out usedSubfolders);
                string folderName = Path.GetFileName(dirPath.TrimEnd('\\'));
                if (string.IsNullOrEmpty(folderName)) folderName = dirPath;
                if (usedSubfolders)
                    ShowToast(string.Format("📂 已自動載入「{0}」子資料夾內的 {1} 個項目（雙擊縮圖放大檢視）", folderName, _photos.Count));
                else
                    ShowToast(string.Format("📂 「{0}」共 {1} 個項目（雙擊任意縮圖進入大圖/播放）", folderName, _photos.Count));
            };
            _folderBrowser.FolderDoubleClicked += (s, dirPath) =>
            {
                bool usedSub;
                LoadFolder(dirPath, null, true, out usedSub);
            };
            _folderBrowser.SetAsScreensaverFolderRequested += (s, dirPath) =>
            {
                using (SlideshowAndScreensaverDialog dlg = new SlideshowAndScreensaverDialog(dirPath, null, null))
                {
                    dlg.ShowDialog(this);
                }
            };

            _leftSidebar.Controls.Add(_folderBrowser);
            _leftSidebar.Controls.Add(_lblBatchStatus);
            this.Controls.Add(_leftSidebar);
        }

        private void ThumbGrid_SelectionChanged(object sender, EventArgs e)
        {
            if (_suppressSliderEvents) return;
            int selCount = 0;
            for (int i = 0; i < _photos.Count; i++)
            {
                if (_photos[i].Selected) selCount++;
            }

            if (selCount > 1)
                _lblBatchStatus.Text = string.Format("已選取 {0} 項 (可批次列印/匯出/調光)", selCount);
            else
                _lblBatchStatus.Text = string.Format("共 {0} 個檔案", _photos.Count);
        }

        private void BuildRightPanel()
        {
            _rightPanel = new Panel
            {
                Dock = DockStyle.Right,
                Width = 294,
                BackColor = AppleTheme.BgHeader,
                Padding = new Padding(16),
                AutoScroll = true,
                Visible = false // Hidden by default so photo/video viewport is spacious; opens on demand via "調光面板 (I)"!
            };
            _rightPanel.Paint += (s, e) =>
            {
                using (Pen divPen = new Pen(AppleTheme.BorderSubtle, 1f))
                {
                    e.Graphics.DrawLine(divPen, 0, 0, 0, _rightPanel.Height);
                }
            };

            int y = 10;

            Label lblToneHeader = new Label
            {
                Text = "光影與色調調整",
                Font = new Font("Microsoft JhengHei UI", 10.5f, FontStyle.Bold),
                ForeColor = AppleTheme.TextPrimary,
                Location = new Point(14, y),
                Size = new Size(184, 24)
            };
            AppleButton btnHideRight = new AppleButton
            {
                Text = "收合 ❯",
                Location = new Point(202, y - 2),
                Size = new Size(64, 26),
                CornerRadius = 7f,
                Font = new Font("Microsoft JhengHei UI", 8.25f, FontStyle.Bold)
            };
            btnHideRight.Click += (s, e) => SetRightPanelVisible(false);
            _rightPanel.Controls.Add(lblToneHeader);
            _rightPanel.Controls.Add(btnHideRight);
            y += 28;

            _tbBrightness = AddAdjustmentSlider("亮度 (Brightness)", out _lblBrightVal, ref y);
            _tbContrast = AddAdjustmentSlider("對比 (Contrast)", out _lblContrastVal, ref y);
            _tbHighlights = AddAdjustmentSlider("高光 (Highlights)", out _lblHighVal, ref y);
            _tbShadows = AddAdjustmentSlider("陰影 (Shadows)", out _lblShadowVal, ref y);

            // Quick adjustment pill buttons
            AppleButton btnDarken = new AppleButton { Text = "調暗 [", Location = new Point(14, y), Size = new Size(78, 28) };
            btnDarken.Click += (s, e) => StepExposure(-12);
            AppleButton btnBrighten = new AppleButton { Text = "調亮 ]", Location = new Point(98, y), Size = new Size(78, 28) };
            btnBrighten.Click += (s, e) => StepExposure(12);
            AppleButton btnReset = new AppleButton { Text = "重設", IconType = AppleIconType.Reset, Location = new Point(182, y), Size = new Size(80, 28) };
            btnReset.Click += (s, e) => ResetAdjustments();
            _rightPanel.Controls.Add(btnDarken);
            _rightPanel.Controls.Add(btnBrighten);
            _rightPanel.Controls.Add(btnReset);
            y += 32;

            AppleButton btnCopyAdj = new AppleButton { Text = "複製設定", IconType = AppleIconType.Copy, Location = new Point(14, y), Size = new Size(121, 28) };
            btnCopyAdj.Click += (s, e) => CopyAdjustments();
            AppleButton btnPasteAdj = new AppleButton { Text = "貼上設定", IconType = AppleIconType.Paste, Location = new Point(141, y), Size = new Size(121, 28) };
            btnPasteAdj.Click += (s, e) => PasteAdjustments();
            _rightPanel.Controls.Add(btnCopyAdj);
            _rightPanel.Controls.Add(btnPasteAdj);
            y += 36;

            // Fresh Apple Style Wallpaper Card
            Panel wpCard = new Panel
            {
                Location = new Point(14, y),
                Size = new Size(248, 136),
                BackColor = Color.FromArgb(240, 249, 255)
            };
            wpCard.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                RectangleF r = new RectangleF(0.5f, 0.5f, wpCard.Width - 1.5f, wpCard.Height - 1.5f);
                using (GraphicsPath gp = AppleTheme.CreateRoundedRect(r, 12f))
                using (Pen borderPen = new Pen(Color.FromArgb(186, 230, 253), 1.2f))
                {
                    e.Graphics.DrawPath(borderPen, gp);
                }
            };

            Label lblWpTitle = new Label
            {
                Text = "✨ 智慧桌布排版（不擋主體）",
                Font = new Font("Microsoft JhengHei UI", 9.25f, FontStyle.Bold),
                ForeColor = Color.FromArgb(3, 105, 161),
                Location = new Point(10, 8),
                Size = new Size(228, 20),
                BackColor = Color.Transparent
            };
            Label lblWpDesc = new Label
            {
                Text = "支援蘋果主畫面圖示預覽、鎖屏時鐘避開與清新毛玻璃背景填補：",
                Font = new Font("Microsoft JhengHei UI", 8.0f),
                ForeColor = Color.FromArgb(71, 85, 105),
                Location = new Point(10, 29),
                Size = new Size(228, 30),
                BackColor = Color.Transparent
            };
            AppleButton btnOpenWpStudio = new AppleButton
            {
                Text = "開啟蘋果桌布預覽與排版 (W)",
                IconType = AppleIconType.iPhone,
                Location = new Point(10, 62),
                Size = new Size(228, 30),
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold)
            };
            btnOpenWpStudio.Click += (s, e) => OpenWallpaperStudio();

            AppleButton btnOneClickWp = new AppleButton
            {
                Text = "一鍵置中設為目前電腦桌布",
                IconType = AppleIconType.DesktopMac,
                Location = new Point(10, 96),
                Size = new Size(228, 30),
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold)
            };
            btnOneClickWp.Click += (s, e) => QuickSetCenteredDesktopWallpaper();

            wpCard.Controls.Add(lblWpTitle);
            wpCard.Controls.Add(lblWpDesc);
            wpCard.Controls.Add(btnOpenWpStudio);
            wpCard.Controls.Add(btnOneClickWp);
            _rightPanel.Controls.Add(wpCard);
            y += 144;

            _lblPhotoInfo = new Label
            {
                Text = "尚未載入圖片",
                Location = new Point(14, y),
                Size = new Size(248, 52),
                ForeColor = AppleTheme.TextSecondary,
                Font = new Font("Microsoft JhengHei UI", 8.25f)
            };
            _rightPanel.Controls.Add(_lblPhotoInfo);
            y += 54;

            Label lblShortcuts = new Label
            {
                Text =
                    "快捷鍵指南：\n" +
                    "• 點擊圖片 或 ← / →：下一張 / 上一張\n" +
                    "• [ / ]：快速調暗 / 調亮\n" +
                    "• A：自動曝光   • R：旋轉\n" +
                    "• W：蘋果桌布預覽與置中排版\n" +
                    "• 按住 空白鍵：對比原圖\n" +
                    "• 滾輪：縮放    • 0：符合視窗\n" +
                    "• Del：移到資源回收筒",
                Location = new Point(14, y),
                Size = new Size(248, 132),
                ForeColor = AppleTheme.TextSecondary,
                Font = new Font("Microsoft JhengHei UI", 8.0f)
            };
            _rightPanel.Controls.Add(lblShortcuts);
            y += 136;

            AppleButton btnScreenshotRight = new AppleButton
            {
                Text = "✂️ 螢幕截圖 & 網頁捲動長截圖…",
                IconType = AppleIconType.Fullscreen,
                Location = new Point(14, y),
                Size = new Size(248, 28),
                BaseColor = Color.FromArgb(224, 242, 254),
                HoverColor = Color.FromArgb(186, 230, 253),
                IconColor = Color.FromArgb(2, 132, 199)
            };
            btnScreenshotRight.Click += (s, e) => OpenScreenshotCenterDialog();
            _rightPanel.Controls.Add(btnScreenshotRight);
            y += 32;

            AppleButton btnRecStudioRight = new AppleButton
            {
                Text = "🎥 螢幕錄影錄音 & 字幕開場後製…",
                IconType = AppleIconType.Video,
                Location = new Point(14, y),
                Size = new Size(248, 28),
                BaseColor = Color.FromArgb(254, 226, 226),
                HoverColor = Color.FromArgb(254, 202, 202),
                IconColor = Color.FromArgb(225, 29, 72)
            };
            btnRecStudioRight.Click += (s, e) => OpenScreenStudioDialog();
            _rightPanel.Controls.Add(btnRecStudioRight);
            y += 32;

            AppleButton btnDefaultApp = new AppleButton
            {
                Text = "🔗 一鍵檔案關聯 (PotPlayer 模式)…",
                IconType = AppleIconType.LinkAssoc,
                Location = new Point(14, y),
                Size = new Size(248, 28),
                BaseColor = Color.FromArgb(224, 236, 252),
                HoverColor = Color.FromArgb(204, 224, 250)
            };
            btnDefaultApp.Click += (s, e) => RegisterAsDefaultViewer();
            _rightPanel.Controls.Add(btnDefaultApp);
            y += 32;

            Label lblAuthor = new Label
            {
                Text = "LightView " + AppVersion + "  ·  開發及設計者：" + AppAuthor,
                Location = new Point(14, y),
                Size = new Size(248, 20),
                ForeColor = AppleTheme.TextSecondary,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Microsoft JhengHei UI", 8.0f)
            };
            _rightPanel.Controls.Add(lblAuthor);

            this.Controls.Add(_rightPanel);
        }

        private AppleSlider AddAdjustmentSlider(string title, out Label valLabel, ref int y)
        {
            Label lbl = new Label
            {
                Text = title,
                Location = new Point(14, y),
                Size = new Size(176, 17),
                ForeColor = AppleTheme.TextPrimary
            };
            valLabel = new Label
            {
                Text = "0",
                Location = new Point(202, y),
                Size = new Size(58, 17),
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = AppleTheme.AccentBlue,
                Font = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold)
            };
            _rightPanel.Controls.Add(lbl);
            _rightPanel.Controls.Add(valLabel);
            y += 17;

            AppleSlider tb = new AppleSlider
            {
                Location = new Point(10, y),
                Size = new Size(254, 24),
                Minimum = -100,
                Maximum = 100,
                Value = 0
            };
            Label capturedLabel = valLabel;
            tb.ValueChanged += (s, e) =>
            {
                if (_suppressSliderEvents) return;
                capturedLabel.Text = (tb.Value > 0 ? "+" : "") + tb.Value.ToString();
                OnSlidersChanged();
            };
            tb.DoubleClick += (s, e) =>
            {
                tb.Value = 0;
                capturedLabel.Text = "0";
                OnSlidersChanged();
            };
            _rightPanel.Controls.Add(tb);
            y += 26;
            return tb;
        }

        private void BuildCenterCanvas()
        {
            _centerHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = AppleTheme.BgCanvas
            };

            // View-Mode Sub-Bar (Path Breadcrumb + [⊞ 縮圖牆 | 🖼️ 大圖檢視] Segmented Switch + Thumbnail Size Slider)
            _viewModeSubBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 40,
                BackColor = AppleTheme.BgHeader,
                Padding = new Padding(12, 5, 12, 5),
                Visible = false
            };
            _viewModeSubBar.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                {
                    e.Graphics.DrawLine(p, 0, _viewModeSubBar.Height - 1, _viewModeSubBar.Width, _viewModeSubBar.Height - 1);
                }
            };

            _lblCurrentPathBreadcrumb = new Label
            {
                Text = "📂 尚未選擇資料夾",
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                ForeColor = AppleTheme.TextPrimary,
                Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };

            Panel subRightControls = new Panel
            {
                Dock = DockStyle.Right,
                Width = 312,
                BackColor = Color.Transparent
            };

            _tbGridThumbSize = new AppleSlider
            {
                Location = new Point(2, 4),
                Size = new Size(106, 22),
                Minimum = 100,
                Maximum = 240,
                Value = 156,
                Visible = true
            };
            _tbGridThumbSize.ValueChanged += (s, e) =>
            {
                if (_thumbGrid != null)
                {
                    _thumbGrid.ThumbSize = _tbGridThumbSize.Value;
                    UpdateInlineGridPlayerLayout();
                }
            };
            new ToolTip().SetToolTip(_tbGridThumbSize, "滑動調整右側縮圖卡片大小");

            _btnModeGrid = new AppleButton
            {
                Text = "⊞ 縮圖牆",
                Location = new Point(116, 1),
                Size = new Size(92, 28),
                CornerRadius = 8f,
                Font = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold)
            };
            _btnModeGrid.Click += (s, e) => SetCenterViewMode(true);
            new ToolTip().SetToolTip(_btnModeGrid, "切換至大格縮圖瀏覽牆 (在檢視大圖時按 Esc 亦可返回)");

            _btnModeSingle = new AppleButton
            {
                Text = "🖼️ 大圖檢視",
                Location = new Point(214, 1),
                Size = new Size(96, 28),
                CornerRadius = 8f,
                Font = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold)
            };
            _btnModeSingle.Click += (s, e) => SetCenterViewMode(false);
            new ToolTip().SetToolTip(_btnModeSingle, "進入單張照片大圖檢視 / 影片播放模式");

            subRightControls.Controls.Add(_tbGridThumbSize);
            subRightControls.Controls.Add(_btnModeGrid);
            subRightControls.Controls.Add(_btnModeSingle);

            _viewModeSubBar.Controls.Add(_lblCurrentPathBreadcrumb);
            _viewModeSubBar.Controls.Add(subRightControls);

            // Large-Card Virtualized Thumbnail Grid Wall (Apple Photos / ACDSee Style)
            _thumbGrid = new AppleThumbnailGrid
            {
                Dock = DockStyle.Fill,
                Visible = false
            };
            _thumbGrid.SelectionChanged += ThumbGrid_SelectionChanged;
            _thumbGrid.ItemSelected += (s, idx) =>
            {
                if (idx >= 0 && idx < _photos.Count)
                {
                    _currentIndex = idx;
                    UpdateWindowTitleAndInfo();

                    if (_isGridMode && (Control.ModifierKeys & (Keys.Control | Keys.Shift)) == 0)
                    {
                        PhotoItem selItem = _photos[idx];
                        if (selItem.IsMedia)
                        {
                            StartInlineGridMedia(idx);
                        }
                        else if (_inlinePlayingIndex >= 0 && _inlinePlayingIndex < _photos.Count && _photos[_inlinePlayingIndex].IsVideo)
                        {
                            // Clicking a non-media card stops an active inline video preview (background audio continues until stopped)
                            StopAllMediaPlayback();
                        }
                    }
                }
            };
            _thumbGrid.ItemDoubleClicked += (s, idx) =>
            {
                if (idx >= 0 && idx < _photos.Count)
                {
                    _currentIndex = idx;
                    if (_isGridMode && _inlinePlayingIndex == idx && _photos[idx].IsMedia)
                        ExpandInlineMediaToFullView();
                    else
                        SetCenterViewMode(false);
                }
            };
            _thumbGrid.ViewportChanged += (s, e) =>
            {
                StartBackgroundThumbnailLoading();
                UpdateInlineGridPlayerLayout();
            };

            ContextMenuStrip gridCms = new ContextMenuStrip { Renderer = new AppleMenuRenderer(), ShowImageMargin = false, BackColor = Color.White };
            AddAppleMenuItem(gridCms, "🖼️ 放大檢視 / 播放此項目 (雙擊或 Enter)", (s, e) =>
            {
                if (_currentIndex >= 0 && _currentIndex < _photos.Count) SetCenterViewMode(false);
            });
            AddAppleMenuItem(gridCms, "▶ 從此張開始播放蘋果動態投影片 (Shift+F5)", (s, e) => StartSlideshowFromCurrentPhoto());
            gridCms.Items.Add(new ToolStripSeparator());
            AddAppleMenuItem(gridCms, "🔄 一鍵萬用轉檔 (WebP / AVIF / HEIC / RAW ➔ JPG / PNG)…", (s, e) => ConvertHeicToJpgAction());
            AddAppleMenuItem(gridCms, "🖨️ 列印選取的照片或文件 (Ctrl+P)…", (s, e) => PrintCurrentPhoto());
            AddAppleMenuItem(gridCms, "💾 批次匯出 / 轉小檔 (Ctrl+E)…", (s, e) => OpenExportDialog(false));
            AddAppleMenuItem(gridCms, "📄 轉成 PDF 檔案 (Ctrl+Shift+P)…", (s, e) => OpenPdfDialog());
            AddAppleMenuItem(gridCms, "🎞️ 多張照片合成動態 GIF…", (s, e) => OpenGifMakerDialog());
            AddAppleMenuItem(gridCms, "💧 批次浮水印 / 批次重新命名…", (s, e) => OpenWatermarkAndRenameDialog());
            gridCms.Items.Add(new ToolStripSeparator());
            AddAppleMenuItem(gridCms, "📂 在檔案總管中顯示", (s, e) => ShowInExplorer());
            AddAppleMenuItem(gridCms, "🗑️ 移到資源回收筒 (Del)", (s, e) => DeleteCurrentPhoto());
            _thumbGrid.ContextMenuStrip = gridCms;

            _viewerCanvas = new DoubleBufferedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = AppleTheme.BgCanvas
            };
            _viewerCanvas.Paint += ViewerCanvas_Paint;
            _viewerCanvas.MouseWheel += ViewerCanvas_MouseWheel;
            _viewerCanvas.MouseDown += ViewerCanvas_MouseDown;
            _viewerCanvas.MouseMove += ViewerCanvas_MouseMove;
            _viewerCanvas.MouseUp += ViewerCanvas_MouseUp;
            _viewerCanvas.MouseDoubleClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left && _currentIndex >= 0 && _currentIndex < _photos.Count && _photos[_currentIndex].IsDocument)
                {
                    try { Process.Start(_photos[_currentIndex].FilePath); } catch { }
                }
            };
            _viewerCanvas.Resize += (s, e) => _viewerCanvas.Invalidate();

            _contentStage = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = AppleTheme.BgCanvas
            };
            _contentStage.Resize += (s, e) => UpdateInlineGridPlayerLayout();

            // Build Media Control Bar (docked at bottom of _centerHost so it works seamlessly in BOTH Grid Inline mode and Full Single Viewer mode!)
            BuildMediaPlayerAndControlBar();

            ContextMenuStrip cms = new ContextMenuStrip();
            cms.Items.Add("⊞ 返回縮圖牆瀏覽 (Esc)", null, (s, e) => SetCenterViewMode(true));
            cms.Items.Add(new ToolStripSeparator());
            cms.Items.Add("🖼️ 設為桌布 / 蘋果主畫面置中排版 (W)…", null, (s, e) => OpenWallpaperStudio());
            cms.Items.Add("⚡ 一鍵置中設為目前電腦桌布", null, (s, e) => QuickSetCenteredDesktopWallpaper());
            cms.Items.Add("✂️ 螢幕截圖 & 網頁自動捲動長截圖 (Ctrl+Shift+S)…", null, (s, e) => OpenScreenshotCenterDialog());
            cms.Items.Add("🎥 螢幕錄影錄音 & 影片後製工作室 (加字幕/開場/閉幕, Ctrl+R)…", null, (s, e) => OpenScreenStudioDialog());
            cms.Items.Add("🔄 一鍵萬用轉檔 (WebP / AVIF / HEIC / RAW ➔ JPG / PNG, Ctrl+H)…", null, (s, e) => ConvertHeicToJpgAction());
            cms.Items.Add(new ToolStripSeparator());
            cms.Items.Add("💿 開啟 DVD / 藍光 Blu-ray 光碟或 ISO (Ctrl+D)…", null, (s, e) => OpenDiscDialog());
            cms.Items.Add("🧩 自動檢測並安裝全能影音 / 藍光解碼器…", null, (s, e) =>
            {
                if (CodecAutoInstaller.EnsureCodecsForFile(this, null, true))
                {
                    ShowToast("✅ 全能影音與藍光/DVD解碼器已安裝就緒！");
                    if (_currentIndex >= 0 && _currentIndex < _photos.Count && _photos[_currentIndex].IsMedia)
                        _mediaPlayer.OpenAndPlay(_photos[_currentIndex]);
                }
            });
            cms.Items.Add("🔗 一鍵檔案關聯設定 (PotPlayer 模式)…", null, (s, e) => RegisterAsDefaultViewer());
            cms.Items.Add(new ToolStripSeparator());
            cms.Items.Add("✨ 自動曝光 (A)", null, (s, e) => RunAutoExposure());
            cms.Items.Add("↻ 向右旋轉 (R)", null, (s, e) => RotateCurrent(90));
            cms.Items.Add("💾 匯出 / 轉小檔 (Ctrl+E)…", null, (s, e) => OpenExportDialog(false));
            cms.Items.Add("📄 照片轉成 PDF (Ctrl+Shift+P)…", null, (s, e) => OpenPdfDialog());
            cms.Items.Add("🖨️ 列印 (Ctrl+P)…", null, (s, e) => PrintCurrentPhoto());
            cms.Items.Add(new ToolStripSeparator());
            cms.Items.Add("📂 在檔案總管中顯示", null, (s, e) => ShowInExplorer());
            cms.Items.Add("🗑️ 移到資源回收筒 (Del)", null, (s, e) => DeleteCurrentPhoto());
            _viewerCanvas.ContextMenuStrip = cms;

            _docPreviewHost = new DocumentPreviewHost
            {
                Visible = false
            };
            _docPreviewHost.ReturnToGridRequested += (s, e) => SetCenterViewMode(true);

            _contentStage.Controls.Add(_thumbGrid);
            _contentStage.Controls.Add(_docPreviewHost);
            _contentStage.Controls.Add(_viewerCanvas);
            _contentStage.Controls.Add(_mediaPlayer);
            _viewerCanvas.BringToFront();

            _centerHost.Controls.Add(_contentStage);
            _centerHost.Controls.Add(_mediaControlBar);
            _centerHost.Controls.Add(_viewModeSubBar);
            _viewModeSubBar.SendToBack();
            _mediaControlBar.SendToBack();
            _contentStage.BringToFront();

            this.Controls.Add(_centerHost);
            _centerHost.BringToFront();
        }

        public void SetCenterViewMode(bool showGrid)
        {
            _isGridMode = showGrid;
            UpdateModeBarButtonVisuals(showGrid);

            if (showGrid)
            {
                StopAllMediaPlayback();
                if (_docPreviewHost != null && _docPreviewHost.Visible)
                {
                    _docPreviewHost.UnloadPreview();
                    _docPreviewHost.Visible = false;
                }
                _viewerCanvas.Visible = false;
                _thumbGrid.Visible = true;
                _thumbGrid.BringToFront();
                UpdateBreadcrumbText();
                _thumbGrid.Invalidate();
                StartBackgroundThumbnailLoading();
            }
            else
            {
                if (_inlinePlayingIndex >= 0 && _inlinePlayingIndex == _currentIndex && _photos[_inlinePlayingIndex].IsMedia)
                {
                    ExpandInlineMediaToFullView();
                    return;
                }

                StopAllMediaPlayback();
                _thumbGrid.Visible = false;
                UpdateBreadcrumbText();
                if (_photos.Count > 0)
                {
                    if (_currentIndex < 0 || _currentIndex >= _photos.Count)
                        _currentIndex = 0;
                    SelectPhoto(_currentIndex, false);
                }
                else
                {
                    if (_docPreviewHost != null) { _docPreviewHost.UnloadPreview(); _docPreviewHost.Visible = false; }
                    _viewerCanvas.Visible = true;
                    _viewerCanvas.BringToFront();
                    _viewerCanvas.Invalidate();
                }
            }
        }

        private void UpdateModeBarButtonVisuals(bool showGrid)
        {
            if (_viewModeSubBar != null)
            {
                _viewModeSubBar.Visible = !_isFullScreen && (_photos.Count > 0 || !string.IsNullOrEmpty(_currentFolderPathLoaded));
            }
            if (_btnModeGrid != null && _btnModeSingle != null)
            {
                _btnModeGrid.IsPrimary = showGrid;
                _btnModeGrid.BaseColor = showGrid ? AppleTheme.AccentBlue : AppleTheme.BgPill;
                _btnModeGrid.HoverColor = showGrid ? AppleTheme.AccentBlueHover : AppleTheme.BgPillHover;
                _btnModeGrid.ForeColor = showGrid ? Color.White : AppleTheme.TextPrimary;
                _btnModeGrid.Invalidate();

                _btnModeSingle.IsPrimary = !showGrid;
                _btnModeSingle.BaseColor = !showGrid ? AppleTheme.AccentBlue : AppleTheme.BgPill;
                _btnModeSingle.HoverColor = !showGrid ? AppleTheme.AccentBlueHover : AppleTheme.BgPillHover;
                _btnModeSingle.ForeColor = !showGrid ? Color.White : AppleTheme.TextPrimary;
                _btnModeSingle.Invalidate();
            }
            if (_tbGridThumbSize != null)
                _tbGridThumbSize.Visible = showGrid;
        }

        public void StartInlineGridMedia(int index)
        {
            if (index < 0 || index >= _photos.Count || !_photos[index].IsMedia) return;
            PhotoItem item = _photos[index];

            _lastGridMediaClickTick = Environment.TickCount;
            _lastGridMediaClickIndex = index;

            if (_inlinePlayingIndex == index)
            {
                // Clicking an already active inline audio card toggles Play/Pause without restarting!
                if (item.IsAudio)
                {
                    _mediaPlayer.TogglePlayPause();
                    UpdateMediaControlBarState();
                }
                return;
            }

            if (CodecAutoInstaller.NeedsAdvancedCodec(item.FilePath) && !CodecAutoInstaller.IsLavFiltersInstalled())
            {
                CodecAutoInstaller.EnsureCodecsForFile(this, item.FilePath, false);
            }

            _inlinePlayingIndex = index;
            if (_thumbGrid != null) _thumbGrid.PlayingIndex = index;

            _mediaControlBar.Visible = true;
            _btnSnapToWallpaper.Enabled = item.IsVideo;
            _mediaPlayer.OpenAndPlay(item);

            if (item.IsVideo)
            {
                _mediaPlayer.Dock = DockStyle.None;
                UpdateInlineGridPlayerLayout();
                _mediaPlayer.Visible = true;
                _mediaPlayer.BringToFront();
            }
            else
            {
                // Keep Thumbnail Grid 100% unobstructed while Audio plays cleanly with bottom Media Bar & pulsing badge!
                _mediaPlayer.Visible = false;
            }

            UpdateWindowTitleAndInfo();
            UpdateBreadcrumbText();
            UpdateMediaControlBarState();
        }

        public void ExpandInlineMediaToFullView()
        {
            int idx = (_inlinePlayingIndex >= 0 && _inlinePlayingIndex < _photos.Count) ? _inlinePlayingIndex : _currentIndex;
            if (idx < 0 || idx >= _photos.Count || !_photos[idx].IsMedia)
            {
                SetCenterViewMode(false);
                return;
            }

            PhotoItem item = _photos[idx];
            _currentIndex = idx;
            _inlinePlayingIndex = -1;
            if (_thumbGrid != null) _thumbGrid.PlayingIndex = -1;
            _isGridMode = false;

            UpdateModeBarButtonVisuals(false);
            if (_docPreviewHost != null && _docPreviewHost.Visible)
            {
                _docPreviewHost.UnloadPreview();
                _docPreviewHost.Visible = false;
            }
            _thumbGrid.Visible = false;
            _viewerCanvas.Visible = true;
            _mediaControlBar.Visible = true;
            _btnSnapToWallpaper.Enabled = item.IsVideo;

            // Seamless scale-up with ZERO reload or timestamp reset!
            _mediaPlayer.Dock = DockStyle.Fill;
            _mediaPlayer.Visible = true;
            _mediaPlayer.BringToFront();

            UpdateWindowTitleAndInfo();
            UpdateBreadcrumbText();
            UpdateMediaControlBarState();
        }

        public void StopAllMediaPlayback()
        {
            _inlinePlayingIndex = -1;
            if (_thumbGrid != null) _thumbGrid.PlayingIndex = -1;
            if (_mediaPlayer != null)
            {
                _mediaPlayer.StopPlayback();
                _mediaPlayer.Visible = false;
                _mediaPlayer.Dock = DockStyle.Fill;
            }
            if (_mediaControlBar != null)
                _mediaControlBar.Visible = false;
        }

        private void UpdateInlineGridPlayerLayout()
        {
            if (!_isGridMode || _inlinePlayingIndex < 0 || _inlinePlayingIndex >= _photos.Count || _mediaPlayer == null || _contentStage == null)
                return;

            PhotoItem item = _photos[_inlinePlayingIndex];
            if (!item.IsVideo) return;

            Rectangle cardImgRect;
            int stageW = _contentStage.ClientSize.Width;
            int stageH = _contentStage.ClientSize.Height;
            if (stageW < 80 || stageH < 80) return;

            if (_thumbGrid.TryGetThumbnailImageRect(_inlinePlayingIndex, out cardImgRect) &&
                cardImgRect.Top >= 0 && cardImgRect.Bottom <= stageH && cardImgRect.Left >= 0 && cardImgRect.Right <= stageW - 20)
            {
                _mediaPlayer.Dock = DockStyle.None;
                _mediaPlayer.Bounds = cardImgRect;
            }
            else
            {
                // Scrolled off-card -> smoothly tuck into bottom-right Apple Picture-in-Picture corner window!
                int pipW = Math.Max(180, Math.Min(260, stageW / 3));
                int pipH = (int)(pipW * 0.62);
                _mediaPlayer.Dock = DockStyle.None;
                _mediaPlayer.Bounds = new Rectangle(Math.Max(8, stageW - pipW - 24), Math.Max(8, stageH - pipH - 12), pipW, pipH);
            }
        }

        private void UpdateBreadcrumbText()
        {
            if (_lblCurrentPathBreadcrumb == null) return;
            string dirLabel = string.IsNullOrEmpty(_currentFolderPathLoaded) ? "目前清單" : _currentFolderPathLoaded;
            if (_isGridMode && _inlinePlayingIndex >= 0 && _inlinePlayingIndex < _photos.Count)
                _lblCurrentPathBreadcrumb.Text = string.Format("▶ 正在縮圖內播放：{0}   ·   雙擊可放大檢視  |  點擊「⏹」停止", _photos[_inlinePlayingIndex].FileName);
            else if (_isGridMode)
                _lblCurrentPathBreadcrumb.Text = string.Format("📂 {0}   ·   共 {1} 個項目（點音樂/影片直接播 · 雙擊縮圖放大）", dirLabel, _photos.Count);
            else if (_currentIndex >= 0 && _currentIndex < _photos.Count)
                _lblCurrentPathBreadcrumb.Text = string.Format("🖼️ {0}   ({1} / {2})   ·   按 Esc 或點「⊞ 縮圖牆」返回瀏覽", _photos[_currentIndex].FileName, _currentIndex + 1, _photos.Count);
            else
                _lblCurrentPathBreadcrumb.Text = "📂 " + dirLabel;
        }

        private void BuildMediaPlayerAndControlBar()
        {
            _mediaControlBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 54,
                BackColor = AppleTheme.BgHeader,
                Visible = false
            };
            _mediaControlBar.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                {
                    e.Graphics.DrawLine(p, 0, 0, _mediaControlBar.Width, 0);
                }
            };

            _btnMediaPlayPause = new AppleButton
            {
                Text = "暫停",
                IconType = AppleIconType.Pause,
                Location = new Point(12, 10),
                Size = new Size(72, 34),
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold)
            };
            _btnMediaPlayPause.Click += (s, e) =>
            {
                _mediaPlayer.TogglePlayPause();
                UpdateMediaControlBarState();
            };

            _btnMediaStop = new AppleButton
            {
                Text = "⏹",
                Location = new Point(88, 10),
                Size = new Size(36, 34),
                Font = new Font("Segoe UI Emoji", 9.0f, FontStyle.Bold)
            };
            _btnMediaStop.Click += (s, e) =>
            {
                StopAllMediaPlayback();
                UpdateBreadcrumbText();
            };
            new ToolTip().SetToolTip(_btnMediaStop, "停止播放音樂 / 影片並關閉預覽");

            AppleButton btnBack5 = new AppleButton
            {
                Text = "-5秒",
                Location = new Point(128, 10),
                Size = new Size(48, 34)
            };
            btnBack5.Click += (s, e) => _mediaPlayer.SeekRelativeSeconds(-5.0);

            AppleButton btnFwd5 = new AppleButton
            {
                Text = "+5秒",
                Location = new Point(180, 10),
                Size = new Size(48, 34)
            };
            btnFwd5.Click += (s, e) => _mediaPlayer.SeekRelativeSeconds(5.0);

            _lblMediaTime = new Label
            {
                Text = "00:00 / 00:00",
                Location = new Point(232, 17),
                Size = new Size(100, 22),
                ForeColor = AppleTheme.TextPrimary,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter
            };

            _tbMediaSeek = new AppleSlider
            {
                Location = new Point(336, 14),
                Size = new Size(180, 26),
                Minimum = 0,
                Maximum = 1000,
                Value = 0
            };
            _tbMediaSeek.ValueChanged += (s, e) =>
            {
                if (_updatingMediaUi) return;
                TimeSpan dur = _mediaPlayer.NaturalDuration;
                if (dur.TotalSeconds > 0)
                {
                    double targetSec = (_tbMediaSeek.Value / 1000.0) * dur.TotalSeconds;
                    _mediaPlayer.Position = TimeSpan.FromSeconds(targetSec);
                }
            };

            // Right-side controls on Media Bar (Video Auto-Orient + Rotate Left/Right 90° + Volume + Speed + Loop + Wallpaper)
            Panel rightMediaGroup = new Panel
            {
                Dock = DockStyle.Right,
                Width = 532,
                BackColor = Color.Transparent
            };

            AppleButton btnVidAutoRot = new AppleButton
            {
                Text = "自動轉正",
                IconType = AppleIconType.MagicWand,
                Location = new Point(2, 10),
                Size = new Size(78, 34),
                Font = new Font("Microsoft JhengHei UI", 8.25f, FontStyle.Bold)
            };
            btnVidAutoRot.Click += (s, e) => AutoOrientCurrentVideoAction();
            new ToolTip().SetToolTip(btnVidAutoRot, "自動讀取手機 MP4/MOV 旋轉方向標記並將影片轉正");

            AppleButton btnVidRotL = new AppleButton
            {
                Text = "",
                IconType = AppleIconType.RotateLeft,
                Location = new Point(84, 10),
                Size = new Size(34, 34)
            };
            btnVidRotL.Click += (s, e) => RotateCurrent(-90);
            new ToolTip().SetToolTip(btnVidRotL, "影片向左旋轉 90°");

            AppleButton btnVidRotR = new AppleButton
            {
                Text = "",
                IconType = AppleIconType.RotateRight,
                Location = new Point(122, 10),
                Size = new Size(34, 34)
            };
            btnVidRotR.Click += (s, e) => RotateCurrent(90);
            new ToolTip().SetToolTip(btnVidRotR, "影片向右旋轉 90° (R)");

            AppleButton btnMute = new AppleButton
            {
                Text = "",
                IconType = AppleIconType.Volume,
                Location = new Point(162, 10),
                Size = new Size(34, 34)
            };
            btnMute.Click += (s, e) => _mediaPlayer.ToggleMute();

            _tbMediaVolume = new AppleSlider
            {
                Location = new Point(198, 14),
                Size = new Size(80, 26),
                Minimum = 0,
                Maximum = 100,
                Value = 85
            };
            _tbMediaVolume.ValueChanged += (s, e) =>
            {
                if (_updatingMediaUi) return;
                _mediaPlayer.SetVolume(_tbMediaVolume.Value / 100.0);
            };

            _btnMediaSpeed = new AppleButton
            {
                Text = "1.0x",
                Location = new Point(282, 10),
                Size = new Size(54, 34)
            };
            _btnMediaSpeed.Click += (s, e) =>
            {
                _mediaPlayer.CycleSpeedRatio();
                _btnMediaSpeed.Text = string.Format("{0:0.##}x", _mediaPlayer.SpeedRatio);
            };

            _btnMediaLoop = new AppleButton
            {
                Text = "連播",
                Location = new Point(340, 10),
                Size = new Size(54, 34)
            };
            _btnMediaLoop.Click += (s, e) =>
            {
                _mediaPlayer.LoopSingle = !_mediaPlayer.LoopSingle;
                _btnMediaLoop.Text = _mediaPlayer.LoopSingle ? "單曲" : "連播";
                ShowToast(_mediaPlayer.LoopSingle ? "🔁 已切換為單曲循環播放" : "▶ 已切換為清單自動連播");
            };

            _btnSnapToWallpaper = new AppleButton
            {
                Text = "擷取畫面設桌布",
                IconType = AppleIconType.Wallpaper,
                Location = new Point(400, 10),
                Size = new Size(124, 34),
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold)
            };
            _btnSnapToWallpaper.Click += (s, e) => OpenWallpaperStudio();

            rightMediaGroup.Controls.Add(btnVidAutoRot);
            rightMediaGroup.Controls.Add(btnVidRotL);
            rightMediaGroup.Controls.Add(btnVidRotR);
            rightMediaGroup.Controls.Add(btnMute);
            rightMediaGroup.Controls.Add(_tbMediaVolume);
            rightMediaGroup.Controls.Add(_btnMediaSpeed);
            rightMediaGroup.Controls.Add(_btnMediaLoop);
            rightMediaGroup.Controls.Add(_btnSnapToWallpaper);

            _mediaControlBar.Controls.Add(_btnMediaPlayPause);
            _mediaControlBar.Controls.Add(_btnMediaStop);
            _mediaControlBar.Controls.Add(btnBack5);
            _mediaControlBar.Controls.Add(btnFwd5);
            _mediaControlBar.Controls.Add(_lblMediaTime);
            _mediaControlBar.Controls.Add(_tbMediaSeek);
            _mediaControlBar.Controls.Add(rightMediaGroup);
            _mediaControlBar.Resize += (s, e) =>
            {
                int avail = _mediaControlBar.ClientSize.Width - rightMediaGroup.Width - 346;
                _tbMediaSeek.Width = Math.Max(70, avail);
            };

            _mediaPlayer = new NativeMediaPlayerHost
            {
                Dock = DockStyle.Fill,
                Visible = false
            };
            _mediaPlayer.PlaybackProgressChanged += (s, e) => UpdateMediaControlBarState();
            _mediaPlayer.MediaSingleClicked += (s, e) =>
            {
                if (_isGridMode && _inlinePlayingIndex >= 0)
                {
                    // Rapid 2nd click after grid card click1 (< DoubleClickTime) enlarges seamlessly to full view!
                    long dt = Math.Abs((long)Environment.TickCount - _lastGridMediaClickTick);
                    if (_lastGridMediaClickIndex == _inlinePlayingIndex && dt <= SystemInformation.DoubleClickTime + 120)
                    {
                        ExpandInlineMediaToFullView();
                        return;
                    }
                }
                _mediaPlayer.TogglePlayPause();
                UpdateMediaControlBarState();
            };
            _mediaPlayer.MediaDoubleClicked += (s, e) =>
            {
                if (_isGridMode)
                    ExpandInlineMediaToFullView();
                else
                    ToggleFullScreen();
            };
            _mediaPlayer.MediaEnded += (s, e) =>
            {
                if (_isGridMode && _photos.Count > 1 && _inlinePlayingIndex >= 0)
                {
                    // Auto-advance to the next Audio/Video item right inside the Thumbnail Grid!
                    for (int offset = 1; offset <= _photos.Count; offset++)
                    {
                        int candidate = (_inlinePlayingIndex + offset) % _photos.Count;
                        if (_photos[candidate].IsMedia)
                        {
                            StartInlineGridMedia(candidate);
                            _currentIndex = candidate;
                            if (_thumbGrid != null) _thumbGrid.CurrentIndex = candidate;
                            return;
                        }
                    }
                    UpdateMediaControlBarState();
                }
                else if (!_isGridMode && _photos.Count > 1)
                    NavigatePhoto(1);
                else
                    UpdateMediaControlBarState();
            };
            _mediaPlayer.MediaFailed += (s, err) =>
            {
                if (_currentIndex >= 0 && _currentIndex < _photos.Count && !CodecAutoInstaller.IsLavFiltersInstalled())
                {
                    PhotoItem cur = _photos[_currentIndex];
                    if (CodecAutoInstaller.EnsureCodecsForFile(this, cur.FilePath, false))
                    {
                        ShowToast("✅ 解碼器自動安裝完成，正在重新載入播放…");
                        _mediaPlayer.OpenAndPlay(cur);
                        return;
                    }
                }
                ShowToast("⚠️ 內建解碼器提示：" + err);
            };
        }

        private void UpdateMediaControlBarState()
        {
            if (_mediaPlayer == null || !_mediaControlBar.Visible) return;
            _updatingMediaUi = true;
            try
            {
                _btnMediaPlayPause.Text = _mediaPlayer.IsPlaying ? "暫停" : "播放";
                _btnMediaPlayPause.IconType = _mediaPlayer.IsPlaying ? AppleIconType.Pause : AppleIconType.Play;

                TimeSpan pos = _mediaPlayer.Position;
                TimeSpan dur = _mediaPlayer.NaturalDuration;
                _lblMediaTime.Text = string.Format("{0} / {1}", FormatTimeSpan(pos), FormatTimeSpan(dur));

                if (dur.TotalSeconds > 0)
                {
                    int v = (int)Math.Round((pos.TotalSeconds / dur.TotalSeconds) * 1000.0);
                    _tbMediaSeek.Value = Math.Max(0, Math.Min(1000, v));
                }
                else
                {
                    _tbMediaSeek.Value = 0;
                }
            }
            finally
            {
                _updatingMediaUi = false;
            }
        }

        private string FormatTimeSpan(TimeSpan ts)
        {
            if (ts.TotalHours >= 1.0)
                return string.Format("{0:D2}:{1:D2}:{2:D2}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
            return string.Format("{0:D2}:{1:D2}", ts.Minutes, ts.Seconds);
        }

        // Loading Photos, Videos, Audio, DVD & Blu-ray
        public void LoadPath(string path)
        {
            if (DiscNavigator.IsDiscFolderOrFile(path))
            {
                LoadDiscPath(path, false);
                return;
            }

            if (File.Exists(path))
            {
                string dir = Path.GetDirectoryName(path);
                LoadFolder(dir, path);
            }
            else if (Directory.Exists(path))
            {
                LoadFolder(path, null);
            }
        }

        private void LoadDiscPath(string discPath, bool useExternalMenuEngine)
        {
            if (useExternalMenuEngine)
            {
                string extPlayer = DiscNavigator.FindExternalMenuPlayer();
                if (!string.IsNullOrEmpty(extPlayer))
                {
                    try
                    {
                        Process.Start(extPlayer, "\"" + discPath + "\"");
                        ShowToast("💿 已啟動完整藍光/DVD互動選單引擎開啟光碟");
                        return;
                    }
                    catch { }
                }
            }

            string desc;
            List<PhotoItem> discItems = DiscNavigator.LoadDiscItems(discPath, out desc);
            if (discItems.Count > 0)
            {
                _currentFolderPathLoaded = discPath;
                _photos.Clear();
                _photos.AddRange(discItems);
                _currentIndex = 0;
                RefreshThumbnailList();
                SetCenterViewMode(false);
                ShowToast("💿 已載入 " + desc);
            }
            else
            {
                MessageBox.Show(this, "在此路徑中找不到可播放的 DVD (.VOB) 或藍光 (.M2TS) 視訊串流：\n" + discPath, "LightView 光碟中心", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void LoadFolder(string folderPath, string targetFile)
        {
            bool dummy;
            LoadFolder(folderPath, targetFile, string.IsNullOrEmpty(targetFile), out dummy);
        }

        private void LoadFolder(string folderPath, string targetFile, bool openInGridMode, out bool loadedFromSubfolders)
        {
            loadedFromSubfolders = false;
            try
            {
                _currentFolderPathLoaded = folderPath;
                string[] files = Directory.GetFiles(folderPath);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);

                _photos.Clear();
                int selectIdx = 0;
                foreach (string f in files)
                {
                    if (ImageProcessor.IsSupportedFile(f))
                    {
                        if (!string.IsNullOrEmpty(targetFile) && string.Equals(f, targetFile, StringComparison.OrdinalIgnoreCase))
                            selectIdx = _photos.Count;
                        _photos.Add(new PhotoItem(f));
                    }
                }

                // If top-level folder (like My Pictures) has 0 direct files, automatically scan subfolders (up to 250 items) so user never gets an empty view!
                if (_photos.Count == 0 && string.IsNullOrEmpty(targetFile))
                {
                    List<string> subFound = new List<string>();
                    CollectSupportedFilesRecursive(folderPath, subFound, 250, 0, 3);
                    if (subFound.Count > 0)
                    {
                        loadedFromSubfolders = true;
                        foreach (string sf in subFound)
                            _photos.Add(new PhotoItem(sf));
                    }
                }

                _currentIndex = (_photos.Count > 0) ? selectIdx : -1;
                if (_currentIndex >= 0 && _currentIndex < _photos.Count)
                    _photos[_currentIndex].Selected = true;

                RefreshThumbnailList();

                if (openInGridMode)
                {
                    // Folder-First Apple Photos / ACDSee Experience: clicking a folder immediately shows the spacious Thumbnail Grid Wall on the right!
                    SetCenterViewMode(true);
                    if (_photos.Count > 0)
                        UpdateWindowTitleAndInfo();
                    else
                        this.Text = Path.GetFileName(folderPath.TrimEnd('\\')) + "  —  LightView " + AppVersion + " · " + AppAuthor;
                }
                else
                {
                    if (_photos.Count > 0)
                    {
                        SetCenterViewMode(false);
                    }
                    else
                    {
                        SetCenterViewMode(true);
                        ClearCurrentPhoto();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "無法讀取資料夾：" + ex.Message, "LightView", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void CollectSupportedFilesRecursive(string dir, List<string> results, int maxCount, int depth, int maxDepth)
        {
            if (results.Count >= maxCount || depth > maxDepth) return;
            try
            {
                if (depth > 0)
                {
                    string[] files = Directory.GetFiles(dir);
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    foreach (string f in files)
                    {
                        if (results.Count >= maxCount) return;
                        if (ImageProcessor.IsSupportedFile(f))
                            results.Add(f);
                    }
                }
                if (depth < maxDepth)
                {
                    string[] subDirs = Directory.GetDirectories(dir);
                    Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);
                    foreach (string sd in subDirs)
                    {
                        if (results.Count >= maxCount) return;
                        try
                        {
                            DirectoryInfo di = new DirectoryInfo(sd);
                            if ((di.Attributes & FileAttributes.Hidden) != 0 || (di.Attributes & FileAttributes.System) != 0)
                                continue;
                            CollectSupportedFilesRecursive(sd, results, maxCount, depth + 1, maxDepth);
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private void RefreshThumbnailList()
        {
            _suppressSliderEvents = true;
            _thumbGrid.SetItems(_photos, _currentIndex);
            _lblBatchStatus.Text = string.Format("共 {0} 個檔案", _photos.Count);
            _suppressSliderEvents = false;

            StartBackgroundThumbnailLoading();
        }

        private void StartBackgroundThumbnailLoading()
        {
            int gen = ++_thumbLoadGeneration;
            List<PhotoItem> snapshot = new List<PhotoItem>(_photos);
            int firstVis = Math.Max(0, _thumbGrid.FirstVisibleIndex);
            int lastVis = Math.Min(snapshot.Count - 1, _thumbGrid.LastVisibleIndex);

            ThreadPool.QueueUserWorkItem(state =>
            {
                long lastUiTick = Environment.TickCount;

                // 1. Priority pass: Load currently visible items in the viewport FIRST!
                bool anyVisibleLoaded = false;
                for (int i = firstVis; i <= lastVis && i < snapshot.Count; i++)
                {
                    if (gen != _thumbLoadGeneration || this.IsDisposed) return;
                    PhotoItem item = snapshot[i];
                    if (item.RawThumbnail == null)
                    {
                        item.EnsureThumbnailLoaded();
                        anyVisibleLoaded = true;
                    }
                }

                if (anyVisibleLoaded && gen == _thumbLoadGeneration && !this.IsDisposed && _thumbGrid.IsHandleCreated)
                {
                    try
                    {
                        _thumbGrid.BeginInvoke((Action)(() =>
                        {
                            if (!this.IsDisposed) _thumbGrid.Invalidate();
                        }));
                    }
                    catch { }
                    lastUiTick = Environment.TickCount;
                }

                // 2. Background pass: Load remaining items with coalesced UI updates (no spamming Invalidate)
                int pendingUpdates = 0;
                for (int i = 0; i < snapshot.Count; i++)
                {
                    if (gen != _thumbLoadGeneration || this.IsDisposed) return;
                    PhotoItem item = snapshot[i];
                    if (item.RawThumbnail == null)
                    {
                        item.EnsureThumbnailLoaded();
                        pendingUpdates++;

                        long now = Environment.TickCount;
                        if (now - lastUiTick >= 140)
                        {
                            lastUiTick = now;
                            pendingUpdates = 0;
                            if (gen == _thumbLoadGeneration && !this.IsDisposed && _thumbGrid.IsHandleCreated)
                            {
                                try
                                {
                                    _thumbGrid.BeginInvoke((Action)(() =>
                                    {
                                        if (!this.IsDisposed) _thumbGrid.Invalidate();
                                    }));
                                }
                                catch { }
                            }
                        }
                    }
                }

                if (pendingUpdates > 0 && gen == _thumbLoadGeneration && !this.IsDisposed && _thumbGrid.IsHandleCreated)
                {
                    try
                    {
                        _thumbGrid.BeginInvoke((Action)(() =>
                        {
                            if (!this.IsDisposed) _thumbGrid.Invalidate();
                        }));
                    }
                    catch { }
                }
            });
        }

        private void SelectPhoto(int index, bool updateListBox)
        {
            if (index < 0 || index >= _photos.Count) return;
            _currentIndex = index;
            PhotoItem item = _photos[_currentIndex];

            if (updateListBox)
            {
                _suppressSliderEvents = true;
                for (int i = 0; i < _photos.Count; i++)
                    _photos[i].Selected = (i == _currentIndex);
                _thumbGrid.CurrentIndex = _currentIndex;
                _suppressSliderEvents = false;
            }
            else
            {
                _thumbGrid.CurrentIndex = _currentIndex;
            }

            if ( item.IsMedia )
            {
                if (_docPreviewHost != null && _docPreviewHost.Visible)
                {
                    _docPreviewHost.UnloadPreview();
                    _docPreviewHost.Visible = false;
                }
                _viewerCanvas.Visible = true;
                _viewerCanvas.BringToFront();

                // Auto-check & install DirectShow LAV codecs if opening MKV / Blu-ray M2TS / DVD VOB / FLAC / MOV / WEBM for the first time
                if (CodecAutoInstaller.NeedsAdvancedCodec(item.FilePath) && !CodecAutoInstaller.IsLavFiltersInstalled())
                {
                    CodecAutoInstaller.EnsureCodecsForFile(this, item.FilePath, false);
                }

                // Video / Audio / DVD VOB / Blu-ray M2TS Playback Mode
                if (_currentRawBitmap != null) { _currentRawBitmap.Dispose(); _currentRawBitmap = null; }
                if (_displayRawBitmap != null) { _displayRawBitmap.Dispose(); _displayRawBitmap = null; }
                if (_currentAdjustedBitmap != null) { _currentAdjustedBitmap.Dispose(); _currentAdjustedBitmap = null; }

                _mediaControlBar.Visible = true;
                _mediaPlayer.Dock = DockStyle.Fill;
                _mediaPlayer.Visible = true;
                _mediaPlayer.BringToFront();
                _btnSnapToWallpaper.Enabled = item.IsVideo;
                _mediaPlayer.OpenAndPlay(item);

                UpdateWindowTitleAndInfo();
                UpdateBreadcrumbText();
                UpdateMediaControlBarState();
                _thumbGrid.Invalidate();
                return;
            }

            // Document Mode (PDF / Word / Excel / PowerPoint / CSV): Open LIVE embedded content preview host!
            if (item.IsDocument)
            {
                if (_mediaPlayer != null && _mediaPlayer.Visible)
                {
                    _mediaPlayer.StopPlayback();
                    _mediaPlayer.Visible = false;
                    _mediaControlBar.Visible = false;
                }

                Bitmap oldRawDoc = _currentRawBitmap;
                Bitmap oldDispDoc = _displayRawBitmap;
                Bitmap oldAdjDoc = _currentAdjustedBitmap;
                _currentRawBitmap = null;
                _displayRawBitmap = null;
                _currentAdjustedBitmap = null;
                if (oldRawDoc != null) oldRawDoc.Dispose();
                if (oldDispDoc != null) oldDispDoc.Dispose();
                if (oldAdjDoc != null) oldAdjDoc.Dispose();

                _viewerCanvas.Visible = false;
                _docPreviewHost.Visible = true;
                _docPreviewHost.BringToFront();
                _docPreviewHost.OpenDocument(item.FilePath);

                UpdateWindowTitleAndInfo();
                UpdateBreadcrumbText();
                _thumbGrid.Invalidate();
                return;
            }

            // Static Image Mode: Stop & Hide Media Player + Unload Document Host
            if (_docPreviewHost != null && _docPreviewHost.Visible)
            {
                _docPreviewHost.UnloadPreview();
                _docPreviewHost.Visible = false;
            }
            _viewerCanvas.Visible = true;
            _viewerCanvas.BringToFront();
            if (_mediaPlayer != null && _mediaPlayer.Visible)
            {
                _mediaPlayer.StopPlayback();
                _mediaPlayer.Visible = false;
                _mediaControlBar.Visible = false;
            }

            try
            {
                Bitmap oldRaw = _currentRawBitmap;
                Bitmap oldDisp = _displayRawBitmap;
                try
                {
                    _currentRawBitmap = ImageProcessor.LoadBitmapUnlocked(item.FilePath);
                }
                catch
                {
                    // Auto-install HEIC / WIC codec if missing and retry immediately!
                    if (CodecAutoInstaller.EnsureCodecsForFile(this, item.FilePath, true))
                    {
                        _currentRawBitmap = ImageProcessor.LoadBitmapUnlocked(item.FilePath);
                    }
                    else
                    {
                        throw;
                    }
                }
                _displayRawBitmap = ImageProcessor.CreateDisplayBitmap(_currentRawBitmap, 1600);
                if (oldRaw != null) oldRaw.Dispose();
                if (oldDisp != null) oldDisp.Dispose();

                if (item.RawThumbnail == null && _displayRawBitmap != null)
                {
                    item.RawThumbnail = ImageProcessor.CreateCenterCropThumbnail(_displayRawBitmap, 180, 180);
                    item.UpdateAdjustedThumbnail();
                }

                _zoom = 1.0f;
                _panOffset = PointF.Empty;

                SyncSlidersFromPhoto(item.Adjustment);
                RebuildAdjustedBitmap();
                UpdateWindowTitleAndInfo();
                UpdateBreadcrumbText();
                _thumbGrid.Invalidate();
            }
            catch (Exception ex)
            {
                ShowToast("載入圖片失敗：" + ex.Message);
            }
        }

        private void ClearCurrentPhoto()
        {
            _currentIndex = -1;
            if (_mediaPlayer != null)
            {
                _mediaPlayer.StopPlayback();
                _mediaPlayer.Visible = false;
                _mediaControlBar.Visible = false;
            }
            if (_docPreviewHost != null)
            {
                _docPreviewHost.UnloadPreview();
                _docPreviewHost.Visible = false;
            }
            if (_currentRawBitmap != null) { _currentRawBitmap.Dispose(); _currentRawBitmap = null; }
            if (_displayRawBitmap != null) { _displayRawBitmap.Dispose(); _displayRawBitmap = null; }
            if (_currentAdjustedBitmap != null) { _currentAdjustedBitmap.Dispose(); _currentAdjustedBitmap = null; }
            this.Text = "LightView " + AppVersion + "  —  開發及設計者：" + AppAuthor;
            _lblPhotoInfo.Text = "尚未載入圖片";
            _viewerCanvas.Invalidate();
        }

        private void SyncSlidersFromPhoto(PhotoAdjustment adj)
        {
            _suppressSliderEvents = true;
            _tbBrightness.Value = adj.Brightness;
            _tbContrast.Value = adj.Contrast;
            _tbHighlights.Value = adj.Highlights;
            _tbShadows.Value = adj.Shadows;

            _lblBrightVal.Text = FormatSigned(adj.Brightness);
            _lblContrastVal.Text = FormatSigned(adj.Contrast);
            _lblHighVal.Text = FormatSigned(adj.Highlights);
            _lblShadowVal.Text = FormatSigned(adj.Shadows);
            _suppressSliderEvents = false;
        }

        private string FormatSigned(int v)
        {
            return (v > 0 ? "+" : "") + v.ToString();
        }

        private void OnSlidersChanged()
        {
            if (_currentIndex < 0 || _currentIndex >= _photos.Count) return;

            List<PhotoItem> targets = GetTargetPhotosForAdjustment();
            foreach (PhotoItem p in targets)
            {
                p.Adjustment.Brightness = _tbBrightness.Value;
                p.Adjustment.Contrast = _tbContrast.Value;
                p.Adjustment.Highlights = _tbHighlights.Value;
                p.Adjustment.Shadows = _tbShadows.Value;
                p.ExportedSinceLastEdit = !p.Adjustment.HasAdjustments;
                p.UpdateAdjustedThumbnail();
            }

            RebuildAdjustedBitmap();
            _thumbGrid.Invalidate();
        }

        private List<PhotoItem> GetTargetPhotosForAdjustment()
        {
            List<PhotoItem> list = new List<PhotoItem>();
            foreach (PhotoItem p in _photos)
                if (p.Selected) list.Add(p);

            if (list.Count == 0 && _currentIndex >= 0 && _currentIndex < _photos.Count)
                list.Add(_photos[_currentIndex]);

            return list;
        }

        private void RebuildAdjustedBitmap()
        {
            Bitmap src = _displayRawBitmap ?? _currentRawBitmap;
            if (src == null || _currentIndex < 0) return;
            Bitmap oldAdj = _currentAdjustedBitmap;
            _currentAdjustedBitmap = ImageProcessor.ApplyAdjustments(src, _photos[_currentIndex].Adjustment);
            if (oldAdj != null) oldAdj.Dispose();
            _viewerCanvas.Invalidate();
        }

        private void UpdateWindowTitleAndInfo()
        {
            if (_currentIndex < 0 || _currentIndex >= _photos.Count) return;
            PhotoItem item = _photos[_currentIndex];
            this.Text = string.Format("{0}  ({1} / {2})  —  LightView {3} · {4}", item.FileName, _currentIndex + 1, _photos.Count, AppVersion, AppAuthor);
            double kb = item.FileSize / 1024.0;
            string sizeStr = kb >= 1024.0 ? string.Format("{0:F2} MB", kb / 1024.0) : string.Format("{0:F0} KB", kb);

            if (item.IsMedia)
            {
                string kindStr = item.IsVideo ? "🎬 視訊影片 / 光碟串流" : "🎵 高音質音訊";
                _lblPhotoInfo.Text = string.Format(
                    "檔名：{0}\n類型：{1}   ({2})\n項目：第 {3} / {4} 個",
                    item.FileName,
                    kindStr,
                    sizeStr,
                    _currentIndex + 1,
                    _photos.Count);
                return;
            }

            if (item.IsDocument)
            {
                _lblPhotoInfo.Text = string.Format(
                    "檔名：{0}\n類型：📄 文件預覽 ({1})\n項目：第 {2} / {3} 個\n（雙擊或按 Enter 原生開啟）",
                    item.FileName,
                    Path.GetExtension(item.FilePath).ToUpperInvariant(),
                    _currentIndex + 1,
                    _photos.Count);
                return;
            }

            if (_currentRawBitmap == null) return;
            int rot = ((item.Adjustment.Rotation % 360) + 360) % 360;
            int w = (rot == 90 || rot == 270) ? _currentRawBitmap.Height : _currentRawBitmap.Width;
            int h = (rot == 90 || rot == 270) ? _currentRawBitmap.Width : _currentRawBitmap.Height;
            _lblPhotoInfo.Text = string.Format(
                "檔名：{0}\n尺寸：{1} × {2} px   ({3})\n張數：第 {4} / {5} 張",
                item.FileName,
                w,
                h,
                sizeStr,
                _currentIndex + 1,
                _photos.Count);
        }

        // Painting Center Canvas & Fresh Apple Home Screen
        private void ViewerCanvas_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            Bitmap bmpToShow = _holdingSpaceForOriginal ? (_displayRawBitmap ?? _currentRawBitmap) : _currentAdjustedBitmap;
            if (bmpToShow == null)
            {
                DrawFreshAppleHomeScreen(g);
                if (!string.IsNullOrEmpty(_toastText))
                {
                    DrawPillBanner(g, _toastText, new Point(_viewerCanvas.ClientSize.Width / 2, _viewerCanvas.ClientSize.Height - 48), AppleTheme.AccentBlue);
                }
                return;
            }

            g.Clear(_viewerCanvas.BackColor);
            g.InterpolationMode = _zoom > 2.0f ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;

            int cw = _viewerCanvas.ClientSize.Width;
            int ch = _viewerCanvas.ClientSize.Height;
            float baseScale = Math.Min((float)(cw - 32) / bmpToShow.Width, (float)(ch - 32) / bmpToShow.Height);
            if (baseScale <= 0) baseScale = 0.1f;

            float finalScale = baseScale * _zoom;
            float drawW = bmpToShow.Width * finalScale;
            float drawH = bmpToShow.Height * finalScale;
            float drawX = (cw - drawW) * 0.5f + _panOffset.X;
            float drawY = (ch - drawH) * 0.5f + _panOffset.Y;

            // Subtle ambient drop shadow under displayed photo on fresh light canvas
            using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(24, 15, 23, 42)))
            {
                g.FillRectangle(shadowBrush, drawX + 3, drawY + 5, drawW + 2, drawH + 2);
            }

            g.DrawImage(bmpToShow, new RectangleF(drawX, drawY, drawW, drawH));

            // Floating frosted-glass bottom status capsule (shows filename, index & zoom neatly without cluttering top bar)
            if (_currentIndex >= 0 && _currentIndex < _photos.Count && string.IsNullOrEmpty(_toastText))
            {
                PhotoItem curItem = _photos[_currentIndex];
                string cap = string.Format("{0}   ·   {1} / {2}   ·   {3}%",
                    curItem.FileName, _currentIndex + 1, _photos.Count, (int)Math.Round(_zoom * 100f));
                DrawFrostedStatusCapsule(g, cap, new Point(cw / 2, ch - 28));
            }

            if (_holdingSpaceForOriginal)
            {
                DrawPillBanner(g, "原圖預覽 (放開空白鍵恢復)", new Point(cw / 2, 36), AppleTheme.AccentOrange);
            }

            if (!string.IsNullOrEmpty(_toastText))
            {
                DrawPillBanner(g, _toastText, new Point(cw / 2, ch - 46), AppleTheme.AccentBlue);
            }
        }

        private void DrawFrostedStatusCapsule(Graphics g, string text, Point centerPos)
        {
            using (Font f = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Regular))
            {
                SizeF sz = g.MeasureString(text, f);
                RectangleF rect = new RectangleF(
                    centerPos.X - sz.Width * 0.5f - 16f,
                    centerPos.Y - sz.Height * 0.5f - 5f,
                    sz.Width + 32f,
                    sz.Height + 10f);

                using (GraphicsPath path = AppleTheme.CreateRoundedRect(rect, rect.Height * 0.5f))
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(215, 255, 255, 255)))
                using (Pen border = new Pen(Color.FromArgb(180, 215, 224, 236), 1f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(71, 85, 105)))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.FillPath(bg, path);
                    g.DrawPath(border, path);
                    g.DrawString(text, f, tb, rect, sf);
                }
            }
        }

        private void DrawFreshAppleHomeScreen(Graphics g)
        {
            int cw = _viewerCanvas.ClientSize.Width;
            int ch = _viewerCanvas.ClientSize.Height;
            if (cw <= 20 || ch <= 20) return;

            // 1. Fresh Airy Apple Morning Sky-Mint Pastel (or Midnight Dark) Gradient Backdrop
            Color gradA = AppleTheme.IsDarkMode ? Color.FromArgb(22, 24, 32) : Color.FromArgb(247, 250, 255);
            Color gradB = AppleTheme.IsDarkMode ? Color.FromArgb(16, 20, 28) : Color.FromArgb(240, 250, 247);
            using (LinearGradientBrush bgGrad = new LinearGradientBrush(
                new Rectangle(0, 0, cw, ch), gradA, gradB, LinearGradientMode.ForwardDiagonal))
            {
                g.FillRectangle(bgGrad, 0, 0, cw, ch);
            }

            using (SolidBrush glowBlue = new SolidBrush(Color.FromArgb(18, 56, 189, 248)))
            using (SolidBrush glowMint = new SolidBrush(Color.FromArgb(18, 52, 211, 153)))
            {
                g.FillEllipse(glowBlue, cw * 0.06f, -ch * 0.12f, cw * 0.42f, cw * 0.42f);
                g.FillEllipse(glowMint, cw * 0.54f, ch * 0.48f, cw * 0.42f, cw * 0.42f);
            }

            float centerX = cw * 0.5f;
            float topY = Math.Max(34f, ch * 0.09f);

            // 2. Center Apple Squircle Rainbow Petal Hero Icon
            if (_heroAppIconBmp != null)
            {
                float iconSz = 82f;
                g.DrawImage(_heroAppIconBmp, new RectangleF(centerX - iconSz * 0.5f, topY, iconSz, iconSz));
                topY += iconSz + 14f;
            }

            // 3. Clean Title, Version/Author Badge & Subtitle
            using (Font titleFont = new Font("Microsoft JhengHei UI", 22f, FontStyle.Bold))
            using (Font verFont = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold))
            using (Font subFont = new Font("Microsoft JhengHei UI", 9.75f, FontStyle.Regular))
            using (SolidBrush titleBrush = new SolidBrush(AppleTheme.TextPrimary))
            using (SolidBrush verBrush = new SolidBrush(AppleTheme.AccentBlue))
            using (SolidBrush subBrush = new SolidBrush(AppleTheme.TextSecondary))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString("LightView", titleFont, titleBrush, new PointF(centerX, topY + 12f), sf);
                topY += 35f;
                g.DrawString("Version " + AppVersion.TrimStart('v') + "   ·   開發及設計者：" + AppAuthor, verFont, verBrush, new PointF(centerX, topY + 8f), sf);
                topY += 24f;
                g.DrawString("極致清爽 · 看圖調光 · 智慧桌布 · 經典多格列印 · 蘋果動態投影片 · 錄影後製 MP4 · 網頁長截圖", subFont, subBrush, new PointF(centerX, topY + 8f), sf);
                topY += 34f;
            }

            // 4. 3x2 Interactive Apple Squircle Launchpad Cards (Cleanly surfaces all 6 top capabilities on welcome screen!)
            float cardW = Math.Min(268f, (cw - 120f) / 3f);
            float cardH = 88f;
            float gapX = 18f;
            float gapY = 16f;
            float gridTotalW = cardW * 3f + gapX * 2f;
            float gridStartX = centerX - gridTotalW * 0.5f;
            float gridStartY = topY + 4f;

            string[] titles = new string[]
            {
                "開啟照片與影音",
                "螢幕長截圖中心",
                "螢幕錄影 & MP4 後製",
                "智慧桌布排版",
                "DVD / 藍光播放",
                "一鍵萬用轉檔"
            };
            string[] descs = new string[]
            {
                "相片、MP4/MOV 影片與高音質音樂",
                "區域截圖 & 防廣告網頁自動捲動長圖",
                "錄影錄音、加片頭字幕直出 H.264 MP4",
                "蘋果主畫面 / 鎖屏預覽與電腦置中",
                "自動解析藍光 .m2ts、DVD 與 ISO",
                "WebP / AVIF / HEIC / RAW 轉 JPG / PNG / ICO"
            };
            Color[,] badgeColors = new Color[,]
            {
                { Color.FromArgb(56, 189, 248), Color.FromArgb(0, 122, 255) },   // Apple Blue
                { Color.FromArgb(14, 165, 233), Color.FromArgb(2, 132, 199) },   // Sky Cyan
                { Color.FromArgb(244, 63, 94), Color.FromArgb(225, 29, 72) },    // Apple Rose Red
                { Color.FromArgb(52, 211, 153), Color.FromArgb(16, 185, 129) },  // Fresh Mint
                { Color.FromArgb(129, 140, 248), Color.FromArgb(79, 70, 229) },  // Indigo Blu-ray
                { Color.FromArgb(251, 191, 36), Color.FromArgb(245, 158, 11) }   // Warm Amber
            };
            AppleIconType[] icons = new AppleIconType[]
            {
                AppleIconType.Photo,
                AppleIconType.Fullscreen,
                AppleIconType.Video,
                AppleIconType.Wallpaper,
                AppleIconType.Disc,
                AppleIconType.iPhone
            };

            using (Font cardTitleFont = new Font("Microsoft JhengHei UI", 10.25f, FontStyle.Bold))
            using (Font cardDescFont = new Font("Microsoft JhengHei UI", 8.25f, FontStyle.Regular))
            using (SolidBrush primaryText = new SolidBrush(AppleTheme.TextPrimary))
            using (SolidBrush secondaryText = new SolidBrush(AppleTheme.TextSecondary))
            {
                for (int i = 0; i < 6; i++)
                {
                    int row = i / 3;
                    int col = i % 3;
                    float cx = gridStartX + col * (cardW + gapX);
                    float cy = gridStartY + row * (cardH + gapY);
                    RectangleF cardRect = new RectangleF(cx, cy, cardW, cardH);
                    _homeCardRects[i] = cardRect;

                    bool hovered = (_hoveredHomeCard == i);

                    RectangleF shRect = new RectangleF(cx + 1, cy + (hovered ? 5 : 2), cardW - 2, cardH);
                    using (GraphicsPath sp = AppleTheme.CreateRoundedRect(shRect, 16f))
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(hovered ? 24 : 11, 15, 23, 42)))
                    {
                        g.FillPath(sb, sp);
                    }

                    using (GraphicsPath cp = AppleTheme.CreateRoundedRect(cardRect, 16f))
                    using (SolidBrush cb = new SolidBrush(AppleTheme.IsDarkMode
                        ? (hovered ? Color.FromArgb(56, 58, 66) : Color.FromArgb(40, 42, 48))
                        : (hovered ? Color.White : Color.FromArgb(245, 255, 255, 255))))
                    using (Pen borderPen = new Pen(hovered ? AppleTheme.AccentBlue : AppleTheme.BorderSubtle, hovered ? 1.7f : 1.0f))
                    {
                        g.FillPath(cb, cp);
                        g.DrawPath(borderPen, cp);
                    }

                    RectangleF badgeRect = new RectangleF(cx + 14f, cy + (cardH - 46f) * 0.5f, 46f, 46f);
                    AppleTheme.DrawSquircleBadge(g, badgeRect, badgeColors[i, 0], badgeColors[i, 1], icons[i]);

                    g.DrawString(titles[i], cardTitleFont, primaryText, new PointF(cx + 72f, cy + 18f));
                    g.DrawString(descs[i], cardDescFont, secondaryText, new RectangleF(cx + 72f, cy + 41f, cardW - 82f, 38f));
                }
            }

            // 5. Minimalist Bottom Hint Pill
            float dockW = Math.Min(540f, cw - 60f);
            float dockH = 38f;
            float dockY = Math.Max(gridStartY + cardH * 2 + gapY + 26f, ch - dockH - 24f);
            if (dockY + dockH < ch - 6)
            {
                RectangleF dockRect = new RectangleF(centerX - dockW * 0.5f, dockY, dockW, dockH);
                using (GraphicsPath dp = AppleTheme.CreateRoundedRect(dockRect, 19f))
                using (SolidBrush db = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
                using (Pen dPen = new Pen(Color.FromArgb(185, 226, 232, 240), 1f))
                using (Font dockFont = new Font("Microsoft JhengHei UI", 8.5f))
                using (SolidBrush dockText = new SolidBrush(AppleTheme.TextSecondary))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.FillPath(db, dp);
                    g.DrawPath(dPen, dp);
                    g.DrawString("直接拖放照片、影片、音樂或光碟資料夾到視窗內即可秒開  ·  按 Tab 展開縮圖  ·  按 I 展開調光", dockFont, dockText, dockRect, sf);
                }
            }
        }

        private void DrawPillBanner(Graphics g, string text, Point centerPos, Color bgColor)
        {
            using (Font f = new Font("Microsoft JhengHei UI", 9.75f, FontStyle.Bold))
            {
                SizeF sz = g.MeasureString(text, f);
                RectangleF rect = new RectangleF(
                    centerPos.X - sz.Width * 0.5f - 20,
                    centerPos.Y - sz.Height * 0.5f - 8,
                    sz.Width + 40,
                    sz.Height + 16);

                using (GraphicsPath path = AppleTheme.CreateRoundedRect(rect, rect.Height * 0.5f))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(235, bgColor)))
                using (SolidBrush tb = new SolidBrush(Color.White))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.FillPath(b, path);
                    g.DrawString(text, f, tb, rect, sf);
                }
            }
        }

        public void ShowToast(string message)
        {
            _toastText = message;
            _toastTimer.Stop();
            _toastTimer.Start();
            if (_thumbGrid != null) _thumbGrid.ToastText = message;
            _viewerCanvas.Invalidate();
        }

        // Actions
        private void OpenWallpaperStudio()
        {
            if (_currentIndex >= 0 && _currentIndex < _photos.Count && _photos[_currentIndex].IsVideo)
            {
                using (Bitmap frameBmp = _mediaPlayer.CaptureCurrentVideoFrame())
                {
                    if (frameBmp == null)
                    {
                        MessageBox.Show(this, "目前無法從影片擷取畫面，請確認影片已在播放或暫停於有效畫面上。", "LightView", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    using (WallpaperDialog dlg = new WallpaperDialog(frameBmp, _photos[_currentIndex].FilePath))
                    {
                        if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.ResultToastMessage))
                        {
                            ShowToast(dlg.ResultToastMessage);
                        }
                    }
                }
                return;
            }

            if (_currentAdjustedBitmap == null && _currentIndex >= 0 && _currentIndex < _photos.Count && _photos[_currentIndex].IsImage)
            {
                SelectPhoto(_currentIndex, false);
            }
            if (_currentAdjustedBitmap == null || _currentIndex < 0)
            {
                OpenFilesDialog();
                if (_currentAdjustedBitmap == null || _currentIndex < 0) return;
            }

            using (Bitmap fullAdj = ImageProcessor.ApplyAdjustments(_currentRawBitmap ?? _currentAdjustedBitmap, _photos[_currentIndex].Adjustment))
            using (WallpaperDialog dlg = new WallpaperDialog(fullAdj, _photos[_currentIndex].FilePath))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.ResultToastMessage))
                {
                    ShowToast(dlg.ResultToastMessage);
                }
            }
        }

        private void QuickSetCenteredDesktopWallpaper()
        {
            if (_currentIndex >= 0 && _currentIndex < _photos.Count && _photos[_currentIndex].IsVideo)
            {
                using (Bitmap frameBmp = _mediaPlayer.CaptureCurrentVideoFrame())
                {
                    if (frameBmp != null)
                    {
                        WallpaperSettings ws = new WallpaperSettings();
                        ImageProcessor.FitPhotoToSafeZone(frameBmp, ws);
                        using (Bitmap wp = ImageProcessor.RenderWallpaper(frameBmp, ws, false))
                        {
                            string savedPath, err;
                            if (ImageProcessor.SetWindowsDesktopWallpaper(wp, out savedPath, out err))
                                ShowToast("📸 已擷取目前影片畫面並置中設為電腦桌布！");
                        }
                        return;
                    }
                }
            }

            if (_currentAdjustedBitmap == null && _currentIndex >= 0 && _currentIndex < _photos.Count && _photos[_currentIndex].IsImage)
            {
                SelectPhoto(_currentIndex, false);
            }
            if (_currentAdjustedBitmap == null || _currentIndex < 0)
            {
                OpenFilesDialog();
                if (_currentAdjustedBitmap == null || _currentIndex < 0) return;
            }

            Cursor old = this.Cursor;
            this.Cursor = Cursors.WaitCursor;
            try
            {
                using (Bitmap fullAdj = ImageProcessor.ApplyAdjustments(_currentRawBitmap ?? _currentAdjustedBitmap, _photos[_currentIndex].Adjustment))
                {
                    WallpaperSettings ws = new WallpaperSettings();
                    ImageProcessor.FitPhotoToSafeZone(fullAdj, ws);
                    using (Bitmap wp = ImageProcessor.RenderWallpaper(fullAdj, ws, false))
                    {
                        string savedPath, err;
                        if (ImageProcessor.SetWindowsDesktopWallpaper(wp, out savedPath, out err))
                        {
                            ShowToast("✅ 已將圖片置中設為電腦桌布（自動避開工作列遮擋）");
                        }
                        else
                        {
                            MessageBox.Show(this, "設定桌布失敗：" + err, "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                    }
                }
            }
            finally
            {
                this.Cursor = old;
            }
        }

        private void NavigatePhoto(int delta)
        {
            if (_photos.Count == 0) return;
            int next = (_currentIndex + delta + _photos.Count) % _photos.Count;
            if (_isGridMode)
            {
                _currentIndex = next;
                _suppressSliderEvents = true;
                for (int i = 0; i < _photos.Count; i++)
                    _photos[i].Selected = (i == _currentIndex);
                _thumbGrid.CurrentIndex = _currentIndex;
                _suppressSliderEvents = false;
                UpdateWindowTitleAndInfo();
                _thumbGrid.Invalidate();
            }
            else
            {
                SelectPhoto(next, true);
            }
        }

        private void AutoOrientCurrentVideoAction()
        {
            if (_currentIndex < 0 || _currentIndex >= _photos.Count) return;
            PhotoItem cur = _photos[_currentIndex];
            if (!cur.IsVideo || _mediaPlayer == null) return;

            int deg = _mediaPlayer.AutoOrientCurrentVideo();
            if (deg != 0)
                ShowToast(string.Format("🧭 已讀取影片方向標記並自動轉正 ({0}°)", deg));
            else
                ShowToast("🧭 此影片本身已為正向 (0°)，若仍需微調可點 ↺ / ↻");
        }

        private void RotateCurrent(int degrees)
        {
            if (_currentIndex < 0 || _currentIndex >= _photos.Count) return;

            PhotoItem cur = _photos[_currentIndex];
            if (cur.IsVideo && _mediaPlayer != null && (_mediaPlayer.Visible || (_isGridMode && _inlinePlayingIndex == _currentIndex)))
            {
                cur.Adjustment.Rotation = (cur.Adjustment.Rotation + degrees + 360) % 360;
                int newAngle = _mediaPlayer.RotateVideoBy(degrees);
                ShowToast(string.Format("🔄 影片已旋轉至 {0}°", newAngle));
                return;
            }
            if (cur.IsDocument) return;

            List<PhotoItem> targets = GetTargetPhotosForAdjustment();
            foreach (PhotoItem p in targets)
            {
                if (p.IsMedia || p.IsDocument) continue;
                p.Adjustment.Rotation = (p.Adjustment.Rotation + degrees + 360) % 360;
                p.ExportedSinceLastEdit = false;
                p.UpdateAdjustedThumbnail();
            }
            RebuildAdjustedBitmap();
            UpdateWindowTitleAndInfo();
            _thumbGrid.Invalidate();
        }

        private void RunAutoExposure()
        {
            if (_currentIndex >= 0 && _currentIndex < _photos.Count && _currentRawBitmap == null && _photos[_currentIndex].IsImage)
            {
                SelectPhoto(_currentIndex, false);
            }
            if (_currentIndex < 0 || _currentRawBitmap == null) return;
            List<PhotoItem> targets = GetTargetPhotosForAdjustment();
            if (targets.Count == 1)
            {
                ImageProcessor.AutoExposure(_currentRawBitmap, targets[0].Adjustment);
                targets[0].ExportedSinceLastEdit = false;
                targets[0].UpdateAdjustedThumbnail();
                SyncSlidersFromPhoto(targets[0].Adjustment);
                RebuildAdjustedBitmap();
                ShowToast("✨ 已自動最佳化曝光");
            }
            else
            {
                foreach (PhotoItem p in targets)
                {
                    if (!p.IsImage) continue;
                    using (Bitmap bmp = ImageProcessor.LoadBitmapUnlocked(p.FilePath))
                    {
                        ImageProcessor.AutoExposure(bmp, p.Adjustment);
                        p.ExportedSinceLastEdit = false;
                        p.UpdateAdjustedThumbnail();
                    }
                }
                SyncSlidersFromPhoto(_photos[_currentIndex].Adjustment);
                RebuildAdjustedBitmap();
                ShowToast(string.Format("✨ 已自動最佳化 {0} 張照片的曝光", targets.Count));
            }
            _thumbGrid.Invalidate();
        }

        private void StepExposure(int step)
        {
            if (_currentIndex < 0) return;
            int newVal = Math.Max(-100, Math.Min(100, _tbBrightness.Value + step));
            _tbBrightness.Value = newVal;
            _lblBrightVal.Text = FormatSigned(newVal);
            OnSlidersChanged();
        }

        private void ResetAdjustments()
        {
            if (_currentIndex < 0) return;
            List<PhotoItem> targets = GetTargetPhotosForAdjustment();
            foreach (PhotoItem p in targets)
            {
                p.Adjustment.Reset();
                p.ExportedSinceLastEdit = true;
                p.UpdateAdjustedThumbnail();
            }
            SyncSlidersFromPhoto(_photos[_currentIndex].Adjustment);
            RebuildAdjustedBitmap();
            _thumbGrid.Invalidate();
            ShowToast("已重設調整");
        }

        private void CopyAdjustments()
        {
            if (_currentIndex < 0) return;
            _clipboardAdjustment = _photos[_currentIndex].Adjustment.Clone();
            ShowToast("已複製調整設定");
        }

        private void PasteAdjustments()
        {
            if (_currentIndex < 0 || _clipboardAdjustment == null) return;
            List<PhotoItem> targets = GetTargetPhotosForAdjustment();
            foreach (PhotoItem p in targets)
            {
                p.Adjustment = _clipboardAdjustment.Clone();
                p.ExportedSinceLastEdit = false;
                p.UpdateAdjustedThumbnail();
            }
            SyncSlidersFromPhoto(_photos[_currentIndex].Adjustment);
            RebuildAdjustedBitmap();
            _thumbGrid.Invalidate();
            ShowToast(targets.Count > 1 ? string.Format("已套用到 {0} 張照片", targets.Count) : "已套用到目前照片");
        }

        private void OpenFilesDialog()
        {
            using (System.Windows.Forms.OpenFileDialog ofd = new System.Windows.Forms.OpenFileDialog())
            {
                ofd.Title = "開啟照片、影片、音樂、PDF/Office 文件或光碟檔";
                ofd.Filter =
                    "所有支援的媒體與文件|*.jpg;*.jpeg;*.jfif;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.avif;*.heic;*.heif;*.jxl;*.ico;*.arw;*.cr2;*.cr3;*.nef;*.dng;*.orf;*.rw2;*.raf;*.mp4;*.mkv;*.mov;*.avi;*.wmv;*.flv;*.webm;*.mpg;*.mpeg;*.m4v;*.3gp;*.ts;*.m2ts;*.mts;*.vob;*.mp3;*.wav;*.flac;*.m4a;*.aac;*.wma;*.ogg;*.ac3;*.ape;*.opus;*.pdf;*.doc;*.docx;*.xls;*.xlsx;*.csv;*.ppt;*.pptx;*.iso;*.ifo;*.bdmv|" +
                    "PDF 與 Office 文件 (*.pdf;*.docx;*.xlsx;*.pptx;*.csv)|*.pdf;*.doc;*.docx;*.xls;*.xlsx;*.csv;*.ppt;*.pptx|" +
                    "圖片檔案 (JPG/PNG/WebP/AVIF/HEIC/RAW)|*.jpg;*.jpeg;*.jfif;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.avif;*.heic;*.heif;*.jxl;*.ico;*.arw;*.cr2;*.cr3;*.nef;*.dng;*.orf;*.rw2;*.raf|" +
                    "影片與藍光/DVD (*.mp4;*.mkv;*.mov;*.avi;*.wmv;*.m2ts;*.vob)|*.mp4;*.mkv;*.mov;*.avi;*.wmv;*.flv;*.webm;*.mpg;*.mpeg;*.m4v;*.3gp;*.ts;*.m2ts;*.mts;*.vob|" +
                    "音樂與聲音檔 (*.mp3;*.flac;*.wav;*.m4a;*.aac;*.ogg)|*.mp3;*.wav;*.flac;*.m4a;*.aac;*.wma;*.ogg;*.ac3;*.ape;*.opus|" +
                    "所有檔案 (*.*)|*.*";
                ofd.Multiselect = true;
                if (ofd.ShowDialog(this) == DialogResult.OK && ofd.FileNames.Length > 0)
                {
                    if (ofd.FileNames.Length == 1)
                    {
                        LoadPath(ofd.FileName);
                    }
                    else
                    {
                        _currentFolderPathLoaded = Path.GetDirectoryName(ofd.FileNames[0]);
                        _photos.Clear();
                        foreach (string f in ofd.FileNames)
                            if (ImageProcessor.IsSupportedFile(f)) _photos.Add(new PhotoItem(f));
                        _currentIndex = (_photos.Count > 0) ? 0 : -1;
                        RefreshThumbnailList();
                        if (_photos.Count > 0) SetCenterViewMode(true);
                    }
                }
            }
        }

        private void OpenDiscDialog()
        {
            using (DiscPlaybackDialog dlg = new DiscPlaybackDialog())
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedDiscPath))
                {
                    LoadDiscPath(dlg.SelectedDiscPath, dlg.UseExternalMenuEngine);
                }
            }
        }

        public void OpenScreenStudioDialog()
        {
            if (_mediaPlayer != null && _mediaPlayer.IsPlaying)
            {
                _mediaPlayer.TogglePlayPause();
                UpdateMediaControlBarState();
            }

            if (_activeStudioDialog != null && !_activeStudioDialog.IsDisposed)
            {
                _activeStudioDialog.Show();
                _activeStudioDialog.WindowState = FormWindowState.Normal;
                _activeStudioDialog.Opacity = 1.0;
                _activeStudioDialog.BringToFront();
                _activeStudioDialog.Activate();
                return;
            }

            // CRITICAL: Open ScreenRecordAndStudioDialog as a modeless window via Show() instead of ShowDialog(this)!
            // A modal ShowDialog() form automatically terminates with DialogResult.Cancel and gets disposed whenever
            // it or its owner is hidden/minimized during screen recording. Using modeless Show() guarantees it NEVER closes early!
            ScreenRecordAndStudioDialog dlg = new ScreenRecordAndStudioDialog(this, _currentAdjustedBitmap);
            _activeStudioDialog = dlg;
            dlg.FormClosed += (s, e) =>
            {
                if (_activeStudioDialog == dlg) _activeStudioDialog = null;
                if (!string.IsNullOrEmpty(dlg.ExportedVideoPath) && File.Exists(dlg.ExportedVideoPath))
                {
                    LoadPath(dlg.ExportedVideoPath);
                    ShowToast("🎬 後製影片已合成完畢並自動載入播放：" + Path.GetFileName(dlg.ExportedVideoPath));
                }
            };
            dlg.Show();
            dlg.BringToFront();
            dlg.Activate();
        }

        public void OpenScreenshotCenterDialog()
        {
            if (_mediaPlayer != null && _mediaPlayer.IsPlaying)
            {
                _mediaPlayer.TogglePlayPause();
                UpdateMediaControlBarState();
            }

            if (_activeScreenshotDialog != null && !_activeScreenshotDialog.IsDisposed)
            {
                _activeScreenshotDialog.Show();
                _activeScreenshotDialog.WindowState = FormWindowState.Normal;
                _activeScreenshotDialog.Opacity = 1.0;
                _activeScreenshotDialog.BringToFront();
                _activeScreenshotDialog.Activate();
                return;
            }

            ScreenshotCenterDialog dlg = new ScreenshotCenterDialog(this);
            _activeScreenshotDialog = dlg;
            dlg.FormClosed += (s, e) =>
            {
                if (_activeScreenshotDialog == dlg) _activeScreenshotDialog = null;
                if (!string.IsNullOrEmpty(dlg.SavedScreenshotPath) && File.Exists(dlg.SavedScreenshotPath))
                {
                    LoadPath(dlg.SavedScreenshotPath);
                    ShowToast("✂️ 截圖已完成！（已自動複製到剪貼簿並載入 LightView）");
                }
            };
            dlg.Show();
            dlg.BringToFront();
            dlg.Activate();
        }

        private void ConvertHeicToJpgAction()
        {
            using (UniversalConverterDialog dlg = new UniversalConverterDialog(_photos))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.ConvertedCount > 0)
                {
                    ShowToast(string.Format("🔄 萬用轉檔完成！共轉換 {0} 張圖片至 \\{1}", dlg.ConvertedCount, Path.GetFileName(dlg.OutputFolder)));
                }
            }
        }

        private void OpenFolderDialog()
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "選擇要開啟的照片資料夾";
                if (fbd.ShowDialog(this) == DialogResult.OK)
                {
                    LoadFolder(fbd.SelectedPath, null);
                }
            }
        }

        private void OpenExportDialog(bool smallFileMode)
        {
            if (_photos.Count == 0)
            {
                OpenFilesDialog();
                if (_photos.Count == 0) return;
            }
            PhotoItem cur = (_currentIndex >= 0 && _currentIndex < _photos.Count) ? _photos[_currentIndex] : null;
            using (ExportDialog dlg = new ExportDialog(_photos, cur, smallFileMode))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    ShowToast(string.Format("已匯出 {0} 張照片至 {1}", dlg.ExportedCount, Path.GetFileName(dlg.OutputFolder)));
                }
            }
        }

        private void OpenPdfDialog()
        {
            if (_photos.Count == 0)
            {
                OpenFilesDialog();
                if (_photos.Count == 0) return;
            }
            List<PhotoItem> list = GetTargetPhotosForAdjustment();
            if (list.Count <= 1 && _photos.Count > 1)
                list = new List<PhotoItem>(_photos);

            using (PdfToolsDialog dlg = new PdfToolsDialog(list))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    ShowToast("已儲存 PDF：" + Path.GetFileName(dlg.SavedPdfPath));
                }
            }
        }

        public void ToggleLightDarkTheme()
        {
            bool nextDark = !AppleTheme.IsDarkMode;
            AppleTheme.SetTheme(nextDark);
            AppleTheme.SaveDarkModePreference(nextDark);
            ApplyThemeColorsToMainForm();
            ShowToast(nextDark ? "🌙 已切換為 macOS 暗夜深邃護眼模式" : "☀️ 已切換為清新蘋果白晝模式");
        }

        private void ApplyThemeColorsToMainForm()
        {
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            _topBar.BackColor = AppleTheme.BgHeader;
            _leftSidebar.BackColor = AppleTheme.BgSidebar;
            if (_folderBrowser != null) _folderBrowser.ApplyTheme();
            if (_centerHost != null) _centerHost.BackColor = AppleTheme.BgCanvas;
            if (_contentStage != null) _contentStage.BackColor = AppleTheme.BgCanvas;
            if (_mediaControlBar != null) _mediaControlBar.BackColor = AppleTheme.BgHeader;
            if (_viewModeSubBar != null) _viewModeSubBar.BackColor = AppleTheme.BgHeader;
            if (_lblCurrentPathBreadcrumb != null) _lblCurrentPathBreadcrumb.ForeColor = AppleTheme.TextPrimary;
            if (_thumbGrid != null) _thumbGrid.BackColor = AppleTheme.BgCanvas;
            if (_docPreviewHost != null) _docPreviewHost.ApplyTheme();
            UpdateModeBarButtonVisuals(_isGridMode);
            _rightPanel.BackColor = AppleTheme.BgHeader;
            _viewerCanvas.BackColor = AppleTheme.BgCanvas;

            foreach (Control c in _topBar.Controls)
            {
                AppleButton ab = c as AppleButton;
                if (ab != null && !ab.IsPrimary)
                {
                    ab.ForeColor = AppleTheme.TextPrimary;
                    ab.BaseColor = ab.IsBorderless ? Color.Transparent : AppleTheme.BgPill;
                    ab.HoverColor = ab.IsBorderless ? AppleTheme.BgPill : AppleTheme.BgPillHover;
                    if (ab.IconColor == Color.FromArgb(29, 29, 31) || ab.IconColor == Color.FromArgb(245, 245, 247))
                        ab.IconColor = AppleTheme.TextPrimary;
                    ab.Invalidate();
                }
            }
            foreach (Control c in _rightPanel.Controls)
            {
                if (c is Label) c.ForeColor = AppleTheme.TextPrimary;
            }
            _topBar.Invalidate();
            _leftSidebar.Invalidate();
            if (_viewModeSubBar != null) _viewModeSubBar.Invalidate();
            if (_thumbGrid != null) _thumbGrid.Invalidate();
            _rightPanel.Invalidate();
            _viewerCanvas.Invalidate();
        }

        private void OpenAnnotateAndCropDialog()
        {
            if (_currentIndex >= 0 && _currentIndex < _photos.Count && _photos[_currentIndex].IsDocument)
            {
                try { Process.Start(_photos[_currentIndex].FilePath); } catch { }
                return;
            }
            if (_currentAdjustedBitmap == null && _currentIndex >= 0 && _currentIndex < _photos.Count && _photos[_currentIndex].IsImage)
            {
                SelectPhoto(_currentIndex, false);
            }
            if (_currentAdjustedBitmap == null || _currentIndex < 0)
            {
                OpenFilesDialog();
                if (_currentAdjustedBitmap == null || _currentIndex < 0) return;
            }
            string srcPath = _photos[_currentIndex].FilePath;
            using (Bitmap fullAdj = ImageProcessor.ApplyAdjustments(_currentRawBitmap ?? _currentAdjustedBitmap, _photos[_currentIndex].Adjustment))
            using (PhotoAnnotateAndCropDialog dlg = new PhotoAnnotateAndCropDialog(fullAdj, srcPath))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.SavedFilePath))
                {
                    LoadPath(dlg.SavedFilePath);
                    ShowToast("✏️ 已儲存標註/裁切圖片並自動載入：" + Path.GetFileName(dlg.SavedFilePath));
                }
            }
        }

        private void OpenExifAndPrivacyDialog()
        {
            if (_photos.Count == 0)
            {
                OpenFilesDialog();
                if (_photos.Count == 0) return;
            }
            PhotoItem cur = (_currentIndex >= 0 && _currentIndex < _photos.Count) ? _photos[_currentIndex] : null;
            using (ExifAndPrivacyDialog dlg = new ExifAndPrivacyDialog(cur, _photos))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.CleanedFilePath))
                {
                    ShowToast("🛡️ 已清除 EXIF/GPS 隱私資訊：" + Path.GetFileName(dlg.CleanedFilePath));
                }
            }
        }

        private void OpenWatermarkAndRenameDialog()
        {
            if (_photos.Count == 0)
            {
                OpenFilesDialog();
                if (_photos.Count == 0) return;
            }
            string curFolder = Path.GetDirectoryName(_photos[0].FilePath);
            using (WatermarkAndRenameDialog dlg = new WatermarkAndRenameDialog(_photos))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.DidRename && Directory.Exists(curFolder))
                {
                    LoadFolder(curFolder, null);
                    ShowToast("🏷️ 批次重新命名完成，已自動重新整理清單！");
                }
            }
        }

        private void OpenGifMakerDialog()
        {
            if (_photos.Count == 0)
            {
                OpenFilesDialog();
                if (_photos.Count == 0) return;
            }
            List<PhotoItem> list = GetTargetPhotosForAdjustment();
            if (list.Count <= 1 && _photos.Count > 1)
                list = new List<PhotoItem>(_photos);

            using (GifMakerDialog dlg = new GifMakerDialog(list))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.SavedGifPath))
                {
                    LoadPath(dlg.SavedGifPath);
                    ShowToast("🎞️ 動態 GIF 製作完成：" + Path.GetFileName(dlg.SavedGifPath));
                }
            }
        }

        private void StartSlideshowFromCurrentPhoto()
        {
            if (_mediaPlayer != null && _mediaPlayer.IsPlaying)
            {
                _mediaPlayer.TogglePlayPause();
                UpdateMediaControlBarState();
            }

            List<string> imgPaths = new List<string>();
            foreach (PhotoItem p in _photos)
            {
                if (p.IsImage && File.Exists(p.FilePath))
                    imgPaths.Add(p.FilePath);
            }

            if (imgPaths.Count == 0)
            {
                OpenFolderDialog();
                foreach (PhotoItem p in _photos)
                    if (p.IsImage && File.Exists(p.FilePath)) imgPaths.Add(p.FilePath);
                if (imgPaths.Count == 0) return;
            }

            string currentPhotoPath = (_currentIndex >= 0 && _currentIndex < _photos.Count && _photos[_currentIndex].IsImage)
                ? _photos[_currentIndex].FilePath
                : imgPaths[0];

            SlideshowConfig cfg = SlideshowConfig.LoadQuickSlideshow();
            using (SlideshowPlayerForm player = new SlideshowPlayerForm(imgPaths, cfg, false, currentPhotoPath))
            {
                player.ShowDialog(this);
            }
        }

        private void OpenSlideshowAndScreensaverDialog()
        {
            if (_mediaPlayer != null && _mediaPlayer.IsPlaying)
            {
                _mediaPlayer.TogglePlayPause();
                UpdateMediaControlBarState();
            }

            string curDir = "";
            List<string> imgPaths = new List<string>();
            foreach (PhotoItem p in _photos)
            {
                if (!p.IsMedia && File.Exists(p.FilePath))
                {
                    imgPaths.Add(p.FilePath);
                    if (string.IsNullOrEmpty(curDir))
                        curDir = Path.GetDirectoryName(p.FilePath);
                }
            }

            string currentPhotoPath = (_currentIndex >= 0 && _currentIndex < _photos.Count && !_photos[_currentIndex].IsMedia)
                ? _photos[_currentIndex].FilePath
                : null;

            using (SlideshowAndScreensaverDialog dlg = new SlideshowAndScreensaverDialog(curDir, imgPaths, currentPhotoPath))
            {
                dlg.ShowDialog(this);
            }
        }

        private void PrintCurrentPhoto()
        {
            if (_photos.Count == 0)
            {
                OpenFilesDialog();
                if (_photos.Count == 0) return;
            }

            // 1. If currently open/focused item is a Document (PDF / Word / Excel / PPT / CSV), open the Document Print & Multi-Page Preview Studio!
            if (_currentIndex >= 0 && _currentIndex < _photos.Count && _photos[_currentIndex].IsDocument)
            {
                PhotoItem docItem = _photos[_currentIndex];
                if (File.Exists(docItem.FilePath))
                {
                    using (DocumentPrintDialog docPrint = new DocumentPrintDialog(docItem.FilePath))
                    {
                        if (docPrint.ShowDialog(this) == DialogResult.OK && docPrint.DidPrint)
                            ShowToast("🖨️ 已送出文件列印工作：" + docItem.FileName);
                    }
                    return;
                }
            }

            // 2. Check if user multi-selected Documents inside the Grid
            List<PhotoItem> selectedDocs = new List<PhotoItem>();
            List<PhotoItem> selectedPhotos = new List<PhotoItem>();
            foreach (PhotoItem p in _photos)
            {
                if (p.Selected && p.IsDocument) selectedDocs.Add(p);
                if (p.Selected && p.IsImage) selectedPhotos.Add(p);
            }
            if (selectedDocs.Count > 0 && selectedPhotos.Count == 0 && File.Exists(selectedDocs[0].FilePath))
            {
                using (DocumentPrintDialog docPrint = new DocumentPrintDialog(selectedDocs[0].FilePath))
                {
                    if (docPrint.ShowDialog(this) == DialogResult.OK && docPrint.DidPrint)
                        ShowToast("🖨️ 已送出文件列印工作：" + selectedDocs[0].FileName);
                }
                return;
            }

            // 3. Collect selected/album Image photos for Classic Multi-Layout Photo Print
            if (selectedPhotos.Count == 0 && _currentIndex >= 0 && _currentIndex < _photos.Count && _photos[_currentIndex].IsImage)
            {
                selectedPhotos.Add(_photos[_currentIndex]);
            }
            if (selectedPhotos.Count == 0)
            {
                foreach (PhotoItem p in _photos)
                    if (p.IsImage) selectedPhotos.Add(p);
            }

            if (selectedPhotos.Count == 0)
            {
                MessageBox.Show(this, "目前沒有可列印的相片或 PDF/Office 文件（請先選取圖片或文件）！", "LightView 列印", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (PhotoPrintDialog dlg = new PhotoPrintDialog(selectedPhotos))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.DidPrint)
                {
                    ShowToast("🖨️ 已送出多版面相片列印工作！");
                }
            }
        }

        private void ShowInExplorer()
        {
            if (_currentIndex < 0 || _currentIndex >= _photos.Count) return;
            string p = _photos[_currentIndex].FilePath;
            if (File.Exists(p))
            {
                Process.Start("explorer.exe", "/select,\"" + p + "\"");
            }
        }

        private void DeleteCurrentPhoto()
        {
            if (_currentIndex < 0 || _currentIndex >= _photos.Count) return;
            PhotoItem item = _photos[_currentIndex];
            try
            {
                FileSystem.DeleteFile(item.FilePath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                _photos.RemoveAt(_currentIndex);
                if (_photos.Count > 0)
                {
                    int next = Math.Min(_currentIndex, _photos.Count - 1);
                    _currentIndex = next;
                    RefreshThumbnailList();
                    if (!_isGridMode)
                        SelectPhoto(next, true);
                    else
                        UpdateBreadcrumbText();
                }
                else
                {
                    _currentIndex = -1;
                    RefreshThumbnailList();
                    ClearCurrentPhoto();
                    UpdateBreadcrumbText();
                }
                ShowToast("已移到資源回收筒");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "無法刪除檔案：" + ex.Message, "LightView", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ToggleSidebar()
        {
            _leftSidebar.Visible = !_leftSidebar.Visible;
        }

        private void ToggleRightPanel()
        {
            SetRightPanelVisible(!_rightPanel.Visible);
        }

        private void SetRightPanelVisible(bool visible)
        {
            _rightPanel.Visible = visible;
            _userOpenedRightPanel = visible;
            if (_btnToggleRightPanel != null)
            {
                _btnToggleRightPanel.IsPrimary = visible;
                _btnToggleRightPanel.IsBorderless = !visible;
                if (visible)
                {
                    _btnToggleRightPanel.Text = "調光";
                    _btnToggleRightPanel.BaseColor = AppleTheme.AccentBlue;
                    _btnToggleRightPanel.HoverColor = AppleTheme.AccentBlueHover;
                    _btnToggleRightPanel.IconColor = Color.White;
                }
                else
                {
                    _btnToggleRightPanel.Text = "調光";
                    _btnToggleRightPanel.BaseColor = Color.Transparent;
                    _btnToggleRightPanel.HoverColor = AppleTheme.BgPill;
                    _btnToggleRightPanel.IconColor = AppleTheme.AccentOrange;
                }
                _btnToggleRightPanel.Invalidate();
            }
            _viewerCanvas.Invalidate();
        }

        private void ToggleFullScreen()
        {
            _isFullScreen = !_isFullScreen;
            if (_isFullScreen)
            {
                _prevWindowState = this.WindowState;
                _prevBorderStyle = this.FormBorderStyle;
                _prevLeftVisibleBeforeFs = _leftSidebar.Visible;
                _prevRightVisibleBeforeFs = _rightPanel.Visible;
                _topBar.Visible = false;
                if (_viewModeSubBar != null) _viewModeSubBar.Visible = false;
                _leftSidebar.Visible = false;
                _rightPanel.Visible = false;
                this.FormBorderStyle = FormBorderStyle.None;
                this.WindowState = FormWindowState.Maximized;
            }
            else
            {
                _topBar.Visible = true;
                if (_viewModeSubBar != null) _viewModeSubBar.Visible = (_photos.Count > 0 || !string.IsNullOrEmpty(_currentFolderPathLoaded));
                _leftSidebar.Visible = _prevLeftVisibleBeforeFs;
                _rightPanel.Visible = _prevRightVisibleBeforeFs;
                this.FormBorderStyle = _prevBorderStyle;
                this.WindowState = _prevWindowState;
            }
        }

        private void RegisterAsDefaultViewer()
        {
            using (FileAssociationDialog dlg = new FileAssociationDialog())
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.ResultMessage))
                {
                    ShowToast(dlg.ResultMessage);
                }
            }
        }

        // Mouse & Keyboard Events
        private void ViewerCanvas_MouseWheel(object sender, MouseEventArgs e)
        {
            if (_currentAdjustedBitmap == null) return;
            float factor = e.Delta > 0 ? 1.15f : (1.0f / 1.15f);
            _zoom = Math.Max(0.2f, Math.Min(12.0f, _zoom * factor));
            if (Math.Abs(_zoom - 1.0f) < 0.05f) _panReset();
            _viewerCanvas.Invalidate();
        }

        private void _panReset()
        {
            _zoom = 1.0f;
            _panOffset = PointF.Empty;
        }

        private void ViewerCanvas_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (_currentAdjustedBitmap == null)
                {
                    // Check clicks on the 6 Fresh Apple Launchpad Home Screen cards
                    for (int i = 0; i < 6; i++)
                    {
                        if (_homeCardRects[i].Contains(e.Location))
                        {
                            if (i == 0) OpenFilesDialog();
                            else if (i == 1) OpenScreenshotCenterDialog();
                            else if (i == 2) OpenScreenStudioDialog();
                            else if (i == 3) OpenWallpaperStudio();
                            else if (i == 4) OpenDiscDialog();
                            else if (i == 5) ConvertHeicToJpgAction();
                            return;
                        }
                    }
                }
                else
                {
                    _isPanning = true;
                    _panStartMouse = e.Location;
                    _panStartOffset = _panOffset;
                }
            }
        }

        private void ViewerCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (_currentAdjustedBitmap == null)
            {
                int newHover = -1;
                for (int i = 0; i < 6; i++)
                {
                    if (_homeCardRects[i].Contains(e.Location))
                    {
                        newHover = i;
                        break;
                    }
                }
                if (newHover != _hoveredHomeCard)
                {
                    _hoveredHomeCard = newHover;
                    _viewerCanvas.Cursor = (_hoveredHomeCard >= 0) ? Cursors.Hand : Cursors.Default;
                    _viewerCanvas.Invalidate();
                }
                return;
            }

            if (_isPanning)
            {
                int dx = e.X - _panStartMouse.X;
                int dy = e.Y - _panStartMouse.Y;
                if (Math.Abs(dx) >= 6 || Math.Abs(dy) >= 6)
                {
                    _viewerCanvas.Cursor = Cursors.SizeAll;
                    _panOffset = new PointF(_panStartOffset.X + dx, _panStartOffset.Y + dy);
                    _viewerCanvas.Invalidate();
                }
            }
            else
            {
                _viewerCanvas.Cursor = Cursors.Hand;
            }
        }

        private void ViewerCanvas_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _isPanning)
            {
                _isPanning = false;
                int dx = Math.Abs(e.X - _panStartMouse.X);
                int dy = Math.Abs(e.Y - _panStartMouse.Y);

                if (dx < 6 && dy < 6 && _photos.Count > 0)
                {
                    NavigatePhoto(1);
                }
                else if (_currentAdjustedBitmap != null)
                {
                    _viewerCanvas.Cursor = Cursors.Hand;
                }
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Allow native arrow-key navigation inside the Left Folder Tree Browser or Embedded Document Previewer when they have focus!
            if (_folderBrowser != null && _folderBrowser.ContainsFocus &&
                (keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Enter))
            {
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (_docPreviewHost != null && _docPreviewHost.Visible && _docPreviewHost.ContainsFocus)
            {
                if (keyData == (Keys.Control | Keys.P))
                {
                    PrintCurrentPhoto();
                    return true;
                }
                if (keyData == Keys.Escape && !_isFullScreen)
                {
                    SetCenterViewMode(true);
                    return true;
                }
                if (keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.PageUp || keyData == Keys.PageDown || keyData == Keys.Space)
                {
                    return base.ProcessCmdKey(ref msg, keyData);
                }
            }

            bool isMedia = (_currentIndex >= 0 && _currentIndex < _photos.Count && _photos[_currentIndex].IsMedia && (!_isGridMode || _inlinePlayingIndex == _currentIndex));

            if (keyData == (Keys.Shift | Keys.Left) && isMedia)
            {
                _mediaPlayer.SeekRelativeSeconds(-5.0);
                return true;
            }
            if (keyData == (Keys.Shift | Keys.Right) && isMedia)
            {
                _mediaPlayer.SeekRelativeSeconds(5.0);
                return true;
            }
            if (keyData == Keys.Space && isMedia)
            {
                _mediaPlayer.TogglePlayPause();
                UpdateMediaControlBarState();
                return true;
            }
            if (keyData == (Keys.Control | Keys.D))
            {
                OpenDiscDialog();
                return true;
            }
            if (keyData == (Keys.Control | Keys.H))
            {
                ConvertHeicToJpgAction();
                return true;
            }
            if (keyData == (Keys.Control | Keys.R))
            {
                OpenScreenStudioDialog();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Shift | Keys.S))
            {
                OpenScreenshotCenterDialog();
                return true;
            }
            if (keyData == Keys.Left || keyData == Keys.Up)
            {
                NavigatePhoto(-1);
                return true;
            }
            if (keyData == Keys.Right || keyData == Keys.Down)
            {
                NavigatePhoto(1);
                return true;
            }
            if (keyData == Keys.Tab)
            {
                ToggleSidebar();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void MainForm_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.Shift && e.KeyCode == Keys.O)
            {
                OpenFolderDialog();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.O)
            {
                OpenFilesDialog();
                e.Handled = true;
            }
            else if (e.Control && e.Shift && e.KeyCode == Keys.E)
            {
                OpenExportDialog(true);
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.E)
            {
                OpenExportDialog(false);
                e.Handled = true;
            }
            else if (e.Control && e.Shift && e.KeyCode == Keys.P)
            {
                OpenPdfDialog();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.P)
            {
                PrintCurrentPhoto();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.A)
            {
                if (_photos.Count > 0)
                {
                    _suppressSliderEvents = true;
                    for (int i = 0; i < _photos.Count; i++)
                    {
                        _photos[i].Selected = true;
                    }
                    _thumbGrid.Invalidate();
                    _suppressSliderEvents = false;
                    _lblBatchStatus.Text = string.Format("已選取 {0} 項 (可批次列印/匯出/調光)", _photos.Count);
                    ShowToast(string.Format("已全選 {0} 個項目", _photos.Count));
                }
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.C)
            {
                CopyAdjustments();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.V)
            {
                PasteAdjustments();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Left)
            {
                NavigatePhoto(-1);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right)
            {
                NavigatePhoto(1);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.W)
            {
                OpenWallpaperStudio();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.I && !e.Control)
            {
                ToggleRightPanel();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.B && !e.Control)
            {
                OpenAnnotateAndCropDialog();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.D && !e.Control)
            {
                ToggleLightDarkTheme();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.A && !e.Control)
            {
                RunAutoExposure();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter && _isGridMode && _currentIndex >= 0 && _currentIndex < _photos.Count)
            {
                SetCenterViewMode(false);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter && !_isGridMode && _currentIndex >= 0 && _currentIndex < _photos.Count && _photos[_currentIndex].IsDocument)
            {
                try { Process.Start(_photos[_currentIndex].FilePath); } catch { }
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.R && !e.Control)
            {
                RotateCurrent(e.Shift ? -90 : 90);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.OemOpenBrackets)
            {
                StepExposure(-12);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.OemCloseBrackets)
            {
                StepExposure(12);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.D0 || e.KeyCode == Keys.NumPad0)
            {
                _panReset();
                _viewerCanvas.Invalidate();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.F5 && e.Shift)
            {
                StartSlideshowFromCurrentPhoto();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.F5)
            {
                OpenSlideshowAndScreensaverDialog();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.F11 || (e.KeyCode == Keys.Escape && _isFullScreen))
            {
                ToggleFullScreen();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Escape && !_isFullScreen && !_isGridMode && _photos.Count > 0)
            {
                SetCenterViewMode(true);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Tab)
            {
                ToggleSidebar();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Delete)
            {
                DeleteCurrentPhoto();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Space && !_holdingSpaceForOriginal)
            {
                _holdingSpaceForOriginal = true;
                _viewerCanvas.Invalidate();
                e.Handled = true;
            }
        }

        private void MainForm_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space && _holdingSpaceForOriginal)
            {
                _holdingSpaceForOriginal = false;
                _viewerCanvas.Invalidate();
            }
        }

        private void MainForm_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private void MainForm_DragDrop(object sender, DragEventArgs e)
        {
            string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (dropped != null && dropped.Length > 0)
            {
                LoadPath(dropped[0]);
            }
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_docPreviewHost != null)
            {
                _docPreviewHost.UnloadPreview();
            }
            int unsaved = 0;
            foreach (PhotoItem p in _photos)
            {
                if (p.Adjustment.HasAdjustments && !p.ExportedSinceLastEdit)
                    unsaved++;
            }

            if (unsaved > 0)
            {
                DialogResult dr = MessageBox.Show(
                    this,
                    string.Format("{0} 張照片的調整還沒匯出 — 調整不會修改原始檔案。\n如果不匯出，這些調整將會遺失。\n\n要現在匯出嗎？", unsaved),
                    "尚未匯出調整 — LightView",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);

                if (dr == DialogResult.Cancel)
                {
                    e.Cancel = true;
                }
                else if (dr == DialogResult.Yes)
                {
                    OpenExportDialog(false);
                }
            }
        }
    }
}
