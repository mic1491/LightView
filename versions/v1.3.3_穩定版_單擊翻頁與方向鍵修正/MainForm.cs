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

        // Home screen interactive cards
        private RectangleF[] _homeCardRects = new RectangleF[4];
        private int _hoveredHomeCard = -1;

        // UI Controls
        private Panel _topBar;
        private Panel _leftSidebar;
        private AppleThumbnailList _lbThumbnails;
        private Label _lblBatchStatus;
        private Panel _rightPanel;
        private DoubleBufferedPanel _viewerCanvas;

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

        private void InitializeComponent()
        {
            this.Text = "LightView 明暗看圖";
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
            _viewerCanvas.BringToFront();
        }

        private void BuildTopToolbar()
        {
            _topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 52,
                BackColor = AppleTheme.BgHeader,
                Padding = new Padding(12, 8, 12, 8)
            };
            _topBar.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                // Draw mini Apple App Icon on far left of toolbar
                if (_heroAppIconBmp != null)
                {
                    e.Graphics.DrawImage(_heroAppIconBmp, new Rectangle(14, 10, 32, 32));
                }
                using (Pen divPen = new Pen(AppleTheme.BorderSubtle, 1f))
                {
                    e.Graphics.DrawLine(divPen, 0, _topBar.Height - 1, _topBar.Width, _topBar.Height - 1);
                }
            };

            int x = 52;
            AddToolbarButton("開啟照片", AppleIconType.Photo, "開啟單張或多張圖片 (Ctrl+O)", ref x, 94, false, AppleTheme.AccentBlue, (s, e) => OpenFilesDialog());
            AddToolbarButton("開啟資料夾", AppleIconType.Folder, "開啟整個相簿資料夾 (Ctrl+Shift+O)", ref x, 106, false, AppleTheme.AccentOrange, (s, e) => OpenFolderDialog());
            x += 2;
            AddToolbarButton("", AppleIconType.ChevronLeft, "上一張 (←)", ref x, 36, false, AppleTheme.TextPrimary, (s, e) => NavigatePhoto(-1));
            AddToolbarButton("", AppleIconType.ChevronRight, "下一張 (→)", ref x, 36, false, AppleTheme.TextPrimary, (s, e) => NavigatePhoto(1));
            x += 2;
            AddToolbarButton("左轉", AppleIconType.RotateLeft, "向左旋轉 90°", ref x, 64, false, AppleTheme.TextPrimary, (s, e) => RotateCurrent(-90));
            AddToolbarButton("右轉", AppleIconType.RotateRight, "向右旋轉 90° (R)", ref x, 64, false, AppleTheme.TextPrimary, (s, e) => RotateCurrent(90));
            AddToolbarButton("自動曝光", AppleIconType.MagicWand, "智慧調整亮度與陰影 (A)", ref x, 92, false, AppleTheme.AccentOrange, (s, e) => RunAutoExposure());
            x += 4;

            // Primary Fresh Mint Green Button: Smart Wallpaper Studio
            AppleButton btnWallpaper = AddToolbarButton(
                "設為桌布 / 智慧置中排版",
                AppleIconType.Wallpaper,
                "把照片設成電腦或手機桌布（自動置中且避開蘋果圖示/時間遮擋，快速鍵 W）",
                ref x,
                194,
                true,
                Color.White,
                (s, e) => OpenWallpaperStudio());
            btnWallpaper.BaseColor = AppleTheme.AccentGreen;
            btnWallpaper.HoverColor = AppleTheme.AccentGreenHover;
            btnWallpaper.Font = new Font("Microsoft JhengHei UI", 9.25f, FontStyle.Bold);
            x += 2;

            // Primary Apple Blue Button: Export
            AppleButton btnExport = AddToolbarButton(
                "匯出 / 轉小檔",
                AppleIconType.ExportShare,
                "批次匯出或壓縮轉小檔 (Ctrl+E)",
                ref x,
                116,
                true,
                Color.White,
                (s, e) => OpenExportDialog(false));
            btnExport.BaseColor = AppleTheme.AccentBlue;
            btnExport.HoverColor = AppleTheme.AccentBlueHover;
            btnExport.Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold);

            AddToolbarButton("轉 PDF", AppleIconType.PdfDoc, "將照片轉成 PDF (Ctrl+Shift+P)", ref x, 82, false, AppleTheme.AccentPink, (s, e) => OpenPdfDialog());
            AddToolbarButton("列印", AppleIconType.Printer, "列印照片 (Ctrl+P)", ref x, 68, false, AppleTheme.TextPrimary, (s, e) => PrintCurrentPhoto());
            AddToolbarButton("側欄", AppleIconType.Sidebar, "切換左側相簿欄 (Tab)", ref x, 66, false, AppleTheme.TextPrimary, (s, e) => ToggleSidebar());
            AddToolbarButton("全螢幕", AppleIconType.Fullscreen, "切換全螢幕 (F11)", ref x, 74, false, AppleTheme.TextPrimary, (s, e) => ToggleFullScreen());

            this.Controls.Add(_topBar);
        }

        private AppleButton AddToolbarButton(string text, AppleIconType icon, string tooltip, ref int x, int width, bool isPrimary, Color iconColor, EventHandler onClick)
        {
            AppleButton btn = new AppleButton
            {
                Text = text,
                IconType = icon,
                IconColor = iconColor,
                IsPrimary = isPrimary,
                Location = new Point(x, 8),
                Size = new Size(width, 35),
                CornerRadius = 10f
            };
            btn.Click += onClick;
            ToolTip tt = new ToolTip();
            tt.SetToolTip(btn, tooltip);
            _topBar.Controls.Add(btn);
            x += width + 6;
            return btn;
        }

        private void BuildLeftSidebar()
        {
            _leftSidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 256,
                BackColor = AppleTheme.BgSidebar,
                Padding = new Padding(10, 12, 10, 10)
            };
            _leftSidebar.Paint += (s, e) =>
            {
                using (Pen divPen = new Pen(AppleTheme.BorderSubtle, 1f))
                {
                    e.Graphics.DrawLine(divPen, _leftSidebar.Width - 1, 0, _leftSidebar.Width - 1, _leftSidebar.Height);
                }
            };

            Label lblListHeader = new Label
            {
                Text = "相簿縮圖清單 (Ctrl+A 全選)",
                Dock = DockStyle.Top,
                Height = 26,
                ForeColor = AppleTheme.TextSecondary,
                Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold)
            };

            _lblBatchStatus = new Label
            {
                Text = "尚未載入照片",
                Dock = DockStyle.Bottom,
                Height = 28,
                ForeColor = AppleTheme.AccentBlue,
                Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };

            _lbThumbnails = new AppleThumbnailList
            {
                Dock = DockStyle.Fill,
                BackColor = AppleTheme.BgSidebar,
                ForeColor = AppleTheme.TextPrimary,
                ItemHeight = 62
            };
            _lbThumbnails.SelectionChanged += LbThumbnails_SelectionChanged;
            _lbThumbnails.ItemClicked += (s, idx) =>
            {
                if (!_suppressSliderEvents && idx >= 0 && idx != _currentIndex)
                {
                    SelectPhoto(idx, false);
                }
            };
            _lbThumbnails.ViewportChanged += (s, e) =>
            {
                // Re-prioritize visible viewport thumbnails when user scrolls
                StartBackgroundThumbnailLoading();
            };

            _leftSidebar.Controls.Add(_lbThumbnails);
            _leftSidebar.Controls.Add(lblListHeader);
            _leftSidebar.Controls.Add(_lblBatchStatus);
            this.Controls.Add(_leftSidebar);
        }

        private void LbThumbnails_SelectionChanged(object sender, EventArgs e)
        {
            if (_suppressSliderEvents) return;
            int selCount = 0;
            for (int i = 0; i < _photos.Count; i++)
            {
                if (_photos[i].Selected) selCount++;
            }

            if (selCount > 1)
                _lblBatchStatus.Text = string.Format("已選取 {0} 張，調整會同時套用", selCount);
            else
                _lblBatchStatus.Text = string.Format("共 {0} 張照片", _photos.Count);
        }

        private void BuildRightPanel()
        {
            _rightPanel = new Panel
            {
                Dock = DockStyle.Right,
                Width = 294,
                BackColor = AppleTheme.BgHeader,
                Padding = new Padding(16),
                AutoScroll = true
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
                Size = new Size(248, 22)
            };
            _rightPanel.Controls.Add(lblToneHeader);
            y += 26;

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

            AppleButton btnDefaultApp = new AppleButton
            {
                Text = "設為 Windows 預設看圖程式…",
                IconType = AppleIconType.Sparkles,
                Location = new Point(14, y),
                Size = new Size(248, 28)
            };
            btnDefaultApp.Click += (s, e) => RegisterAsDefaultViewer();
            _rightPanel.Controls.Add(btnDefaultApp);
            y += 32;

            Label lblAuthor = new Label
            {
                Text = "LightView v1.3.0  ·  開發者 Matt",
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
            _viewerCanvas.Resize += (s, e) => _viewerCanvas.Invalidate();

            ContextMenuStrip cms = new ContextMenuStrip();
            cms.Items.Add("🖼️ 設為桌布 / 蘋果主畫面置中排版 (W)…", null, (s, e) => OpenWallpaperStudio());
            cms.Items.Add("⚡ 一鍵置中設為目前電腦桌布", null, (s, e) => QuickSetCenteredDesktopWallpaper());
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

            this.Controls.Add(_viewerCanvas);
            _viewerCanvas.BringToFront();
        }

        // Loading Photos
        public void LoadPath(string path)
        {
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

        private void LoadFolder(string folderPath, string targetFile)
        {
            try
            {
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

                RefreshThumbnailList();
                if (_photos.Count > 0)
                {
                    SelectPhoto(selectIdx, true);
                }
                else
                {
                    ClearCurrentPhoto();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "無法讀取資料夾：" + ex.Message, "LightView", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void RefreshThumbnailList()
        {
            _suppressSliderEvents = true;
            _lbThumbnails.SetItems(_photos, _currentIndex);
            _lblBatchStatus.Text = string.Format("共 {0} 張照片", _photos.Count);
            _suppressSliderEvents = false;

            StartBackgroundThumbnailLoading();
        }

        private void StartBackgroundThumbnailLoading()
        {
            int gen = ++_thumbLoadGeneration;
            List<PhotoItem> snapshot = new List<PhotoItem>(_photos);
            int firstVis = Math.Max(0, _lbThumbnails.FirstVisibleIndex);
            int lastVis = Math.Min(snapshot.Count - 1, _lbThumbnails.LastVisibleIndex);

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

                if (anyVisibleLoaded && gen == _thumbLoadGeneration && !this.IsDisposed && _lbThumbnails.IsHandleCreated)
                {
                    try
                    {
                        _lbThumbnails.BeginInvoke((Action)(() =>
                        {
                            if (!this.IsDisposed) _lbThumbnails.Invalidate();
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
                            if (gen == _thumbLoadGeneration && !this.IsDisposed && _lbThumbnails.IsHandleCreated)
                            {
                                try
                                {
                                    _lbThumbnails.BeginInvoke((Action)(() =>
                                    {
                                        if (!this.IsDisposed) _lbThumbnails.Invalidate();
                                    }));
                                }
                                catch { }
                            }
                        }
                    }
                }

                if (pendingUpdates > 0 && gen == _thumbLoadGeneration && !this.IsDisposed && _lbThumbnails.IsHandleCreated)
                {
                    try
                    {
                        _lbThumbnails.BeginInvoke((Action)(() =>
                        {
                            if (!this.IsDisposed) _lbThumbnails.Invalidate();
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
                _lbThumbnails.CurrentIndex = _currentIndex;
                _suppressSliderEvents = false;
            }
            else
            {
                _lbThumbnails.CurrentIndex = _currentIndex;
            }

            try
            {
                Bitmap oldRaw = _currentRawBitmap;
                Bitmap oldDisp = _displayRawBitmap;
                _currentRawBitmap = ImageProcessor.LoadBitmapUnlocked(item.FilePath);
                _displayRawBitmap = ImageProcessor.CreateDisplayBitmap(_currentRawBitmap, 1600);
                if (oldRaw != null) oldRaw.Dispose();
                if (oldDisp != null) oldDisp.Dispose();

                if (item.RawThumbnail == null && _displayRawBitmap != null)
                {
                    item.RawThumbnail = ImageProcessor.CreateCenterCropThumbnail(_displayRawBitmap, 92, 92);
                    item.UpdateAdjustedThumbnail();
                }

                _zoom = 1.0f;
                _panOffset = PointF.Empty;

                SyncSlidersFromPhoto(item.Adjustment);
                RebuildAdjustedBitmap();
                UpdateWindowTitleAndInfo();
                _lbThumbnails.Invalidate();
            }
            catch (Exception ex)
            {
                ShowToast("載入圖片失敗：" + ex.Message);
            }
        }

        private void ClearCurrentPhoto()
        {
            _currentIndex = -1;
            if (_currentRawBitmap != null) { _currentRawBitmap.Dispose(); _currentRawBitmap = null; }
            if (_displayRawBitmap != null) { _displayRawBitmap.Dispose(); _displayRawBitmap = null; }
            if (_currentAdjustedBitmap != null) { _currentAdjustedBitmap.Dispose(); _currentAdjustedBitmap = null; }
            this.Text = "LightView 明暗看圖";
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
            _lbThumbnails.Invalidate();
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
            if (_currentIndex < 0 || _currentRawBitmap == null) return;
            PhotoItem item = _photos[_currentIndex];
            this.Text = string.Format("{0}  ({1} / {2})  —  LightView 明暗看圖", item.FileName, _currentIndex + 1, _photos.Count);
            double kb = item.FileSize / 1024.0;
            string sizeStr = kb >= 1024.0 ? string.Format("{0:F2} MB", kb / 1024.0) : string.Format("{0:F0} KB", kb);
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

            if (_holdingSpaceForOriginal)
            {
                DrawPillBanner(g, "原圖預覽 (放開空白鍵恢復)", new Point(cw / 2, 36), AppleTheme.AccentOrange);
            }

            if (!string.IsNullOrEmpty(_toastText))
            {
                DrawPillBanner(g, _toastText, new Point(cw / 2, ch - 46), AppleTheme.AccentBlue);
            }
        }

        private void DrawFreshAppleHomeScreen(Graphics g)
        {
            int cw = _viewerCanvas.ClientSize.Width;
            int ch = _viewerCanvas.ClientSize.Height;
            if (cw <= 20 || ch <= 20) return;

            // 1. Fresh Airy Apple Morning Sky-Mint Pastel Gradient Backdrop
            using (LinearGradientBrush bgGrad = new LinearGradientBrush(
                new Rectangle(0, 0, cw, ch),
                Color.FromArgb(245, 249, 255),
                Color.FromArgb(238, 250, 246),
                LinearGradientMode.ForwardDiagonal))
            {
                g.FillRectangle(bgGrad, 0, 0, cw, ch);
            }

            // Soft decorative pastel bokeh circles for fresh depth
            using (SolidBrush glowBlue = new SolidBrush(Color.FromArgb(22, 56, 189, 248)))
            using (SolidBrush glowMint = new SolidBrush(Color.FromArgb(22, 52, 211, 153)))
            {
                g.FillEllipse(glowBlue, cw * 0.08f, -ch * 0.1f, cw * 0.45f, cw * 0.45f);
                g.FillEllipse(glowMint, cw * 0.52f, ch * 0.45f, cw * 0.45f, cw * 0.45f);
            }

            float centerX = cw * 0.5f;
            float topY = Math.Max(28f, ch * 0.08f);

            // 2. Center Apple Squircle Rainbow Petal Hero Icon
            if (_heroAppIconBmp != null)
            {
                float iconSz = 88f;
                g.DrawImage(_heroAppIconBmp, new RectangleF(centerX - iconSz * 0.5f, topY, iconSz, iconSz));
                topY += iconSz + 14f;
            }

            // 3. Title & Fresh Subtitle
            using (Font titleFont = new Font("Microsoft JhengHei UI", 21f, FontStyle.Bold))
            using (Font subFont = new Font("Microsoft JhengHei UI", 10.25f, FontStyle.Regular))
            using (SolidBrush titleBrush = new SolidBrush(AppleTheme.TextPrimary))
            using (SolidBrush subBrush = new SolidBrush(AppleTheme.TextSecondary))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString("LightView 明暗看圖", titleFont, titleBrush, new PointF(centerX, topY + 12f), sf);
                topY += 38f;
                g.DrawString("清新蘋果風格 · 智慧置中桌布（不擋主體） · 無損光影調整", subFont, subBrush, new PointF(centerX, topY + 10f), sf);
                topY += 38f;
            }

            // 4. 2x2 Interactive Apple Squircle Feature Cards
            float cardW = Math.Min(280f, (cw - 80f) * 0.46f);
            float cardH = 92f;
            float gapX = 20f;
            float gapY = 16f;
            float gridStartX = centerX - cardW - gapX * 0.5f;
            float gridStartY = topY + 6f;

            string[] titles = new string[]
            {
                "開啟照片",
                "開啟相簿資料夾",
                "智慧桌布排版 (不擋主體)",
                "照片轉成 PDF"
            };
            string[] descs = new string[]
            {
                "選擇單張或多張照片，或直接拖曳進來",
                "載入整個資料夾，高速切換與批次調光",
                "預覽蘋果主畫面圖示與鎖屏時鐘，自動置中",
                "多張照片合併、A4 滿版或一頁多張輸出"
            };
            Color[,] badgeColors = new Color[,]
            {
                { Color.FromArgb(56, 189, 248), Color.FromArgb(0, 122, 255) },   // Sky Blue
                { Color.FromArgb(251, 191, 36), Color.FromArgb(245, 158, 11) },  // Warm Amber
                { Color.FromArgb(52, 211, 153), Color.FromArgb(16, 185, 129) },  // Fresh Mint Green
                { Color.FromArgb(251, 113, 133), Color.FromArgb(244, 63, 94) }   // Coral Pink
            };
            AppleIconType[] icons = new AppleIconType[]
            {
                AppleIconType.Photo,
                AppleIconType.Folder,
                AppleIconType.iPhone,
                AppleIconType.PdfDoc
            };

            using (Font cardTitleFont = new Font("Microsoft JhengHei UI", 10.5f, FontStyle.Bold))
            using (Font cardDescFont = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Regular))
            using (SolidBrush primaryText = new SolidBrush(AppleTheme.TextPrimary))
            using (SolidBrush secondaryText = new SolidBrush(AppleTheme.TextSecondary))
            {
                for (int i = 0; i < 4; i++)
                {
                    int row = i / 2;
                    int col = i % 2;
                    float cx = gridStartX + col * (cardW + gapX);
                    float cy = gridStartY + row * (cardH + gapY);
                    RectangleF cardRect = new RectangleF(cx, cy, cardW, cardH);
                    _homeCardRects[i] = cardRect;

                    bool hovered = (_hoveredHomeCard == i);

                    // Soft card shadow
                    RectangleF shRect = new RectangleF(cx + 1, cy + (hovered ? 5 : 3), cardW - 2, cardH);
                    using (GraphicsPath sp = AppleTheme.CreateRoundedRect(shRect, 16f))
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(hovered ? 26 : 14, 15, 23, 42)))
                    {
                        g.FillPath(sb, sp);
                    }

                    // Card white body
                    using (GraphicsPath cp = AppleTheme.CreateRoundedRect(cardRect, 16f))
                    using (SolidBrush cb = new SolidBrush(hovered ? Color.FromArgb(255, 255, 255) : Color.FromArgb(248, 255, 255, 255)))
                    using (Pen borderPen = new Pen(hovered ? AppleTheme.AccentBlue : Color.FromArgb(215, 226, 232, 240), hovered ? 1.8f : 1.1f))
                    {
                        g.FillPath(cb, cp);
                        g.DrawPath(borderPen, cp);
                    }

                    // Colored Apple Squircle Icon on left of card
                    RectangleF badgeRect = new RectangleF(cx + 16f, cy + (cardH - 52f) * 0.5f, 52f, 52f);
                    AppleTheme.DrawSquircleBadge(g, badgeRect, badgeColors[i, 0], badgeColors[i, 1], icons[i]);

                    // Card text
                    g.DrawString(titles[i], cardTitleFont, primaryText, new PointF(cx + 80f, cy + 20f));
                    g.DrawString(descs[i], cardDescFont, secondaryText, new RectangleF(cx + 80f, cy + 44f, cardW - 92f, 38f));
                }
            }

            // 5. Bottom Apple Frosted Glass Dock Hint Bar
            float dockW = Math.Min(560f, cw - 60f);
            float dockH = 44f;
            float dockY = Math.Max(gridStartY + cardH * 2 + gapY + 24f, ch - dockH - 22f);
            if (dockY + dockH < ch - 6)
            {
                RectangleF dockRect = new RectangleF(centerX - dockW * 0.5f, dockY, dockW, dockH);
                using (GraphicsPath dp = AppleTheme.CreateRoundedRect(dockRect, 22f))
                using (SolidBrush db = new SolidBrush(Color.FromArgb(210, 255, 255, 255)))
                using (Pen dPen = new Pen(Color.FromArgb(190, 226, 232, 240), 1.2f))
                using (Font dockFont = new Font("Microsoft JhengHei UI", 8.75f))
                using (SolidBrush dockText = new SolidBrush(AppleTheme.TextSecondary))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.FillPath(db, dp);
                    g.DrawPath(dPen, dp);
                    g.DrawString("支援拖放照片或資料夾  ·  JPG / PNG / HEIC / WebP / TIFF / BMP / GIF", dockFont, dockText, dockRect, sf);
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
            _viewerCanvas.Invalidate();
        }

        // Actions
        private void OpenWallpaperStudio()
        {
            if (_currentAdjustedBitmap == null || _currentIndex < 0)
            {
                OpenFilesDialog();
                if (_currentAdjustedBitmap == null || _currentIndex < 0) return;
            }

            using (WallpaperDialog dlg = new WallpaperDialog(_currentAdjustedBitmap, _photos[_currentIndex].FilePath))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.ResultToastMessage))
                {
                    ShowToast(dlg.ResultToastMessage);
                }
            }
        }

        private void QuickSetCenteredDesktopWallpaper()
        {
            if (_currentAdjustedBitmap == null || _currentIndex < 0)
            {
                OpenFilesDialog();
                if (_currentAdjustedBitmap == null || _currentIndex < 0) return;
            }

            Cursor old = this.Cursor;
            this.Cursor = Cursors.WaitCursor;
            try
            {
                WallpaperSettings ws = new WallpaperSettings();
                ImageProcessor.FitPhotoToSafeZone(_currentAdjustedBitmap, ws);
                using (Bitmap wp = ImageProcessor.RenderWallpaper(_currentAdjustedBitmap, ws, false))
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
            finally
            {
                this.Cursor = old;
            }
        }

        private void NavigatePhoto(int delta)
        {
            if (_photos.Count == 0) return;
            int next = (_currentIndex + delta + _photos.Count) % _photos.Count;
            SelectPhoto(next, true);
        }

        private void RotateCurrent(int degrees)
        {
            if (_currentIndex < 0) return;
            List<PhotoItem> targets = GetTargetPhotosForAdjustment();
            foreach (PhotoItem p in targets)
            {
                p.Adjustment.Rotation = (p.Adjustment.Rotation + degrees + 360) % 360;
                p.ExportedSinceLastEdit = false;
                p.UpdateAdjustedThumbnail();
            }
            RebuildAdjustedBitmap();
            UpdateWindowTitleAndInfo();
            _lbThumbnails.Invalidate();
        }

        private void RunAutoExposure()
        {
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
            _lbThumbnails.Invalidate();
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
            _lbThumbnails.Invalidate();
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
            _lbThumbnails.Invalidate();
            ShowToast(targets.Count > 1 ? string.Format("已套用到 {0} 張照片", targets.Count) : "已套用到目前照片");
        }

        private void OpenFilesDialog()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "開啟照片";
                ofd.Filter = "所有支援的圖片|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic;*.ico|所有檔案 (*.*)|*.*";
                ofd.Multiselect = true;
                if (ofd.ShowDialog(this) == DialogResult.OK && ofd.FileNames.Length > 0)
                {
                    if (ofd.FileNames.Length == 1)
                    {
                        LoadPath(ofd.FileName);
                    }
                    else
                    {
                        _photos.Clear();
                        foreach (string f in ofd.FileNames)
                            if (ImageProcessor.IsSupportedFile(f)) _photos.Add(new PhotoItem(f));
                        RefreshThumbnailList();
                        if (_photos.Count > 0) SelectPhoto(0, true);
                    }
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

        private void PrintCurrentPhoto()
        {
            if (_currentAdjustedBitmap == null) return;
            using (PrintDocument pd = new PrintDocument())
            {
                pd.PrintPage += (s, e) =>
                {
                    Rectangle m = e.MarginBounds;
                    float sc = Math.Min((float)m.Width / _currentAdjustedBitmap.Width, (float)m.Height / _currentAdjustedBitmap.Height);
                    float w = _currentAdjustedBitmap.Width * sc;
                    float h = _currentAdjustedBitmap.Height * sc;
                    e.Graphics.DrawImage(_currentAdjustedBitmap, m.X + (m.Width - w) * 0.5f, m.Y + (m.Height - h) * 0.5f, w, h);
                };
                using (PrintDialog dlg = new PrintDialog { Document = pd })
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        pd.Print();
                        ShowToast("已送出列印工作");
                    }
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
                RefreshThumbnailList();
                if (_photos.Count > 0)
                {
                    int next = Math.Min(_currentIndex, _photos.Count - 1);
                    SelectPhoto(next, true);
                }
                else
                {
                    ClearCurrentPhoto();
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

        private void ToggleFullScreen()
        {
            _isFullScreen = !_isFullScreen;
            if (_isFullScreen)
            {
                _prevWindowState = this.WindowState;
                _prevBorderStyle = this.FormBorderStyle;
                _topBar.Visible = false;
                _leftSidebar.Visible = false;
                _rightPanel.Visible = false;
                this.FormBorderStyle = FormBorderStyle.None;
                this.WindowState = FormWindowState.Maximized;
            }
            else
            {
                _topBar.Visible = true;
                _leftSidebar.Visible = true;
                _rightPanel.Visible = true;
                this.FormBorderStyle = _prevBorderStyle;
                this.WindowState = _prevWindowState;
            }
        }

        private void RegisterAsDefaultViewer()
        {
            try
            {
                string exePath = Application.ExecutablePath;
                string cmd = "\"" + exePath + "\" \"%1\"";

                using (RegistryKey progId = Registry.CurrentUser.CreateSubKey(@"Software\Classes\LightView.Image"))
                {
                    progId.SetValue("", "LightView Image");
                    using (RegistryKey iconKey = progId.CreateSubKey("DefaultIcon"))
                        iconKey.SetValue("", "\"" + exePath + "\",0");
                    using (RegistryKey shellCmd = progId.CreateSubKey(@"shell\open\command"))
                        shellCmd.SetValue("", cmd);
                }

                using (RegistryKey capKey = Registry.CurrentUser.CreateSubKey(@"Software\LightView\Capabilities"))
                {
                    capKey.SetValue("ApplicationName", "LightView 明暗看圖");
                    capKey.SetValue("ApplicationDescription", "LightView 清新蘋果風格看圖與智慧桌布工具");
                    using (RegistryKey assoc = capKey.CreateSubKey("FileAssociations"))
                    {
                        foreach (string ext in ImageProcessor.SupportedExtensions)
                            assoc.SetValue(ext, "LightView.Image");
                    }
                }

                using (RegistryKey regApps = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
                {
                    regApps.SetValue("LightView", @"Software\LightView\Capabilities");
                }

                Process.Start("ms-settings:defaultapps?registeredAppUser=LightView");
                ShowToast("已註冊預設程式關聯，請在 Windows 設定中選擇 LightView");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "設定失敗：" + ex.Message, "LightView", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
                    // Check clicks on the 4 Fresh Apple Home Screen cards
                    for (int i = 0; i < 4; i++)
                    {
                        if (_homeCardRects[i].Contains(e.Location))
                        {
                            if (i == 0) OpenFilesDialog();
                            else if (i == 1) OpenFolderDialog();
                            else if (i == 2) OpenWallpaperStudio();
                            else if (i == 3) OpenPdfDialog();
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
                for (int i = 0; i < 4; i++)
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
                    _lbThumbnails.Invalidate();
                    _suppressSliderEvents = false;
                    _lblBatchStatus.Text = string.Format("已選取 {0} 張，調整會同時套用", _photos.Count);
                    ShowToast(string.Format("已全選 {0} 張照片", _photos.Count));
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
            else if (e.KeyCode == Keys.A && !e.Control)
            {
                RunAutoExposure();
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
            else if (e.KeyCode == Keys.F11 || (e.KeyCode == Keys.Escape && _isFullScreen))
            {
                ToggleFullScreen();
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
