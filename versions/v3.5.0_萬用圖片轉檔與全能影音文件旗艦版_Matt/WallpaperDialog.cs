using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace LightView
{
    public class WallpaperDialog : Form
    {
        private Bitmap _sourcePhoto;
        private string _sourceFilePath;
        private WallpaperSettings _settings;
        private Bitmap _previewBitmap;

        private DoubleBufferedPanel _canvasPanel;
        private RadioButton _rbDesktop;
        private RadioButton _rbPhoneHome;
        private RadioButton _rbPhoneLock;
        private ComboBox _cbResolution;
        private CheckBox _chkSafeZone;
        private AppleSlider _tbScale;
        private Label _lblScaleVal;
        private AppleSlider _tbOffsetX;
        private AppleSlider _tbOffsetY;
        private ComboBox _cbBgMode;
        private AppleSlider _tbBlur;
        private Label _lblBlurVal;
        private AppleSlider _tbDarken;
        private Label _lblDarkenVal;
        private CheckBox _chkShadow;
        private AppleButton _btnPickColor;
        private AppleButton _btnSetDesktop;
        private AppleButton _btnExportFile;

        private bool _updatingUi = false;
        private bool _isDragging = false;
        private Point _dragStartMouse;
        private float _dragStartOffsetX;
        private float _dragStartOffsetY;
        private RectangleF _lastDrawnCanvasRect;

        public string ResultToastMessage { get; private set; }

        private struct ResPreset
        {
            public string Name;
            public int Width;
            public int Height;
            public bool IsPhone;
            public ResPreset(string n, int w, int h, bool p)
            {
                Name = n; Width = w; Height = h; IsPhone = p;
            }
            public override string ToString() { return Name; }
        }

        public WallpaperDialog(Bitmap adjustedPhoto, string sourceFilePath)
        {
            _sourcePhoto = adjustedPhoto;
            _sourceFilePath = sourceFilePath;
            _settings = new WallpaperSettings();

            InitializeComponent();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }

            // If portrait image, default to iPhone Apple Home Screen preview so user immediately sees Apple Home Screen + Icons!
            if (_sourcePhoto != null && _sourcePhoto.Height > _sourcePhoto.Width)
            {
                _rbPhoneHome.Checked = true;
            }
            else
            {
                PopulateResolutions(false);
                ApplyAutoSafeZoneFit();
            }
        }

        private void InitializeComponent()
        {
            this.Text = "智慧桌布排版工作室 — 清新蘋果風格 (置中且不擋主體)";
            this.Size = new Size(1140, 760);
            this.MinimumSize = new Size(940, 640);
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.25f, FontStyle.Regular);
            this.KeyPreview = true;

            // Right Inspector Sidebar (Fresh Frosted White)
            Panel rightPanel = new Panel
            {
                Dock = DockStyle.Right,
                Width = 376,
                BackColor = AppleTheme.BgHeader,
                Padding = new Padding(18, 14, 18, 14),
                AutoScroll = true
            };
            rightPanel.Paint += (s, e) =>
            {
                using (Pen divPen = new Pen(AppleTheme.BorderSubtle, 1f))
                {
                    e.Graphics.DrawLine(divPen, 0, 0, 0, rightPanel.Height);
                }
            };

            // Left Interactive Preview Container
            Panel leftContainer = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = AppleTheme.BgCanvas,
                Padding = new Padding(18)
            };

            Label topTip = new Label
            {
                Dock = DockStyle.Top,
                Height = 32,
                Text = "💡 在預覽畫面上「按住滑鼠左鍵拖曳」可自由移動照片位置，「滾輪」可縮放大小（綠框內保證不被圖示或時間擋住）",
                ForeColor = AppleTheme.TextSecondary,
                TextAlign = ContentAlignment.MiddleCenter
            };

            _canvasPanel = new DoubleBufferedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = AppleTheme.BgCanvas,
                Cursor = Cursors.SizeAll
            };
            _canvasPanel.Paint += CanvasPanel_Paint;
            _canvasPanel.MouseDown += CanvasPanel_MouseDown;
            _canvasPanel.MouseMove += CanvasPanel_MouseMove;
            _canvasPanel.MouseUp += CanvasPanel_MouseUp;
            _canvasPanel.MouseWheel += CanvasPanel_MouseWheel;
            _canvasPanel.Resize += (s, e) => _canvasPanel.Invalidate();

            leftContainer.Controls.Add(_canvasPanel);
            leftContainer.Controls.Add(topTip);

            int y = 12;

            Label lblTitle = new Label
            {
                Text = "智慧桌布與蘋果主畫面預覽",
                Font = new Font("Microsoft JhengHei UI", 12.5f, FontStyle.Bold),
                ForeColor = AppleTheme.TextPrimary,
                Location = new Point(18, y),
                Size = new Size(330, 28)
            };
            rightPanel.Controls.Add(lblTitle);
            y += 34;

            // Section 1: Target Mode
            AddSectionHeader(rightPanel, "1. 選擇畫面預覽模式與解析度", ref y);

            _rbDesktop = new RadioButton
            {
                Text = "🖥️ 電腦桌布 (Windows / Mac 桌面)",
                Location = new Point(20, y),
                Size = new Size(325, 25),
                Checked = true,
                ForeColor = AppleTheme.TextPrimary,
                Font = new Font("Microsoft JhengHei UI", 9.25f, FontStyle.Bold)
            };
            _rbDesktop.CheckedChanged += ModeRadio_CheckedChanged;
            rightPanel.Controls.Add(_rbDesktop);
            y += 26;

            _rbPhoneHome = new RadioButton
            {
                Text = "📱 蘋果 iPhone 主畫面 (含彩色 App 圖示與 Dock)",
                Location = new Point(20, y),
                Size = new Size(335, 25),
                ForeColor = AppleTheme.TextPrimary,
                Font = new Font("Microsoft JhengHei UI", 9.25f, FontStyle.Bold)
            };
            _rbPhoneHome.CheckedChanged += ModeRadio_CheckedChanged;
            rightPanel.Controls.Add(_rbPhoneHome);
            y += 26;

            _rbPhoneLock = new RadioButton
            {
                Text = "🔒 蘋果 iPhone 鎖定畫面 (09:41 時鐘與底部按鈕)",
                Location = new Point(20, y),
                Size = new Size(335, 25),
                ForeColor = AppleTheme.TextPrimary,
                Font = new Font("Microsoft JhengHei UI", 9.25f, FontStyle.Bold)
            };
            _rbPhoneLock.CheckedChanged += ModeRadio_CheckedChanged;
            rightPanel.Controls.Add(_rbPhoneLock);
            y += 30;

            _cbResolution = new ComboBox
            {
                Location = new Point(20, y),
                Size = new Size(328, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.White,
                ForeColor = AppleTheme.TextPrimary
            };
            _cbResolution.SelectedIndexChanged += CbResolution_SelectedIndexChanged;
            rightPanel.Controls.Add(_cbResolution);
            y += 34;

            _chkSafeZone = new CheckBox
            {
                Text = "顯示「蘋果圖示 / 時鐘 / 工作列」遮擋安全預覽",
                Location = new Point(20, y),
                Size = new Size(330, 24),
                Checked = true,
                ForeColor = Color.FromArgb(22, 163, 74),
                Font = new Font("Microsoft JhengHei UI", 9f, FontStyle.Bold)
            };
            _chkSafeZone.CheckedChanged += (s, e) =>
            {
                _settings.ShowSafeZoneOverlay = _chkSafeZone.Checked;
                UpdatePreview();
            };
            rightPanel.Controls.Add(_chkSafeZone);
            y += 32;

            // Section 2: Subject Positioning
            AddSectionHeader(rightPanel, "2. 主體置中與縮放（不擋主體）", ref y);

            AppleButton btnAutoSafe = new AppleButton
            {
                Text = "自動置中並避開圖示/時間遮擋",
                IconType = AppleIconType.Sparkles,
                Location = new Point(20, y),
                Size = new Size(328, 36),
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold)
            };
            btnAutoSafe.Click += (s, e) => ApplyAutoSafeZoneFit();
            rightPanel.Controls.Add(btnAutoSafe);
            y += 42;

            AppleButton btnFitCenter = new AppleButton
            {
                Text = "正中央完整顯示",
                IconType = AppleIconType.Photo,
                Location = new Point(20, y),
                Size = new Size(160, 32)
            };
            btnFitCenter.Click += (s, e) =>
            {
                _settings.Scale = 1.0f;
                _settings.OffsetX = 0f;
                _settings.OffsetY = 0f;
                SyncSlidersFromSettings();
                UpdatePreview();
            };
            rightPanel.Controls.Add(btnFitCenter);

            AppleButton btnCoverFull = new AppleButton
            {
                Text = "放大填滿整個畫面",
                IconType = AppleIconType.Fullscreen,
                Location = new Point(188, y),
                Size = new Size(160, 32)
            };
            btnCoverFull.Click += (s, e) =>
            {
                ImageProcessor.FitPhotoToCoverCanvas(_sourcePhoto, _settings);
                SyncSlidersFromSettings();
                UpdatePreview();
            };
            rightPanel.Controls.Add(btnCoverFull);
            y += 38;

            Label lblScale = new Label { Text = "主體縮放比例：", Location = new Point(20, y), Size = new Size(120, 20), ForeColor = AppleTheme.TextPrimary };
            _lblScaleVal = new Label { Text = "100%", Location = new Point(280, y), Size = new Size(68, 20), TextAlign = ContentAlignment.MiddleRight, ForeColor = AppleTheme.TextSecondary };
            rightPanel.Controls.Add(lblScale);
            rightPanel.Controls.Add(_lblScaleVal);
            y += 20;

            _tbScale = new AppleSlider
            {
                Location = new Point(16, y),
                Size = new Size(336, 26),
                Minimum = 25,
                Maximum = 250,
                Value = 100
            };
            _tbScale.ValueChanged += (s, e) =>
            {
                if (_updatingUi) return;
                _settings.Scale = _tbScale.Value / 100.0f;
                _lblScaleVal.Text = _tbScale.Value + "%";
                UpdatePreview();
            };
            rightPanel.Controls.Add(_tbScale);
            y += 30;

            Label lblPos = new Label { Text = "微調位置 (左右 X / 上下 Y)：", Location = new Point(20, y), Size = new Size(200, 20) };
            AppleButton btnCenterXY = new AppleButton
            {
                Text = "歸零置中",
                Location = new Point(268, y - 2),
                Size = new Size(80, 24),
                CornerRadius = 7f,
                Font = new Font("Microsoft JhengHei UI", 8.25f)
            };
            btnCenterXY.Click += (s, e) =>
            {
                _settings.OffsetX = 0f;
                _settings.OffsetY = 0f;
                SyncSlidersFromSettings();
                UpdatePreview();
            };
            rightPanel.Controls.Add(lblPos);
            rightPanel.Controls.Add(btnCenterXY);
            y += 24;

            _tbOffsetX = new AppleSlider
            {
                Location = new Point(16, y),
                Size = new Size(164, 26),
                Minimum = -60,
                Maximum = 60,
                Value = 0
            };
            _tbOffsetY = new AppleSlider
            {
                Location = new Point(186, y),
                Size = new Size(164, 26),
                Minimum = -60,
                Maximum = 60,
                Value = 0
            };
            _tbOffsetX.ValueChanged += (s, e) =>
            {
                if (_updatingUi) return;
                _settings.OffsetX = _tbOffsetX.Value / 100.0f;
                UpdatePreview();
            };
            _tbOffsetY.ValueChanged += (s, e) =>
            {
                if (_updatingUi) return;
                _settings.OffsetY = _tbOffsetY.Value / 100.0f;
                UpdatePreview();
            };
            rightPanel.Controls.Add(_tbOffsetX);
            rightPanel.Controls.Add(_tbOffsetY);
            y += 32;

            // Section 3: Background Fill
            AddSectionHeader(rightPanel, "3. 邊緣背景填補樣式", ref y);

            _cbBgMode = new ComboBox
            {
                Location = new Point(20, y),
                Size = new Size(238, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.White,
                ForeColor = AppleTheme.TextPrimary
            };
            _cbBgMode.Items.AddRange(new object[]
            {
                "清新毛玻璃模糊延伸 (最自然推薦)",
                "自動取色柔和漸層",
                "純黑底 (OLED 省電)",
                "純白底 (簡約乾淨)",
                "自訂背景顏色…"
            });
            _cbBgMode.SelectedIndex = 0;
            _cbBgMode.SelectedIndexChanged += (s, e) =>
            {
                _settings.BgMode = (WallpaperBgMode)_cbBgMode.SelectedIndex;
                _btnPickColor.Enabled = (_settings.BgMode == WallpaperBgMode.CustomColor);
                _tbBlur.Enabled = (_settings.BgMode == WallpaperBgMode.BlurredGlass);
                UpdatePreview();
            };
            rightPanel.Controls.Add(_cbBgMode);

            _btnPickColor = new AppleButton
            {
                Text = "選色…",
                Location = new Point(264, y - 1),
                Size = new Size(84, 28),
                Enabled = false
            };
            _btnPickColor.Click += (s, e) =>
            {
                using (ColorDialog cd = new ColorDialog { Color = _settings.CustomBgColor, FullOpen = true })
                {
                    if (cd.ShowDialog(this) == DialogResult.OK)
                    {
                        _settings.CustomBgColor = cd.Color;
                        _cbBgMode.SelectedIndex = (int)WallpaperBgMode.CustomColor;
                        UpdatePreview();
                    }
                }
            };
            rightPanel.Controls.Add(_btnPickColor);
            y += 32;

            Label lblBlur = new Label { Text = "毛玻璃模糊程度：", Location = new Point(20, y), Size = new Size(140, 20) };
            _lblBlurVal = new Label { Text = "28", Location = new Point(285, y), Size = new Size(63, 20), TextAlign = ContentAlignment.MiddleRight, ForeColor = AppleTheme.TextSecondary };
            rightPanel.Controls.Add(lblBlur);
            rightPanel.Controls.Add(_lblBlurVal);
            y += 18;

            _tbBlur = new AppleSlider
            {
                Location = new Point(16, y),
                Size = new Size(336, 26),
                Minimum = 6,
                Maximum = 60,
                Value = 28
            };
            _tbBlur.ValueChanged += (s, e) =>
            {
                _settings.BlurStrength = _tbBlur.Value;
                _lblBlurVal.Text = _tbBlur.Value.ToString();
                UpdatePreview();
            };
            rightPanel.Controls.Add(_tbBlur);
            y += 28;

            Label lblDark = new Label { Text = "背景明暗微調 (左調亮 / 右壓暗)：", Location = new Point(20, y), Size = new Size(220, 20) };
            _lblDarkenVal = new Label { Text = "0%", Location = new Point(285, y), Size = new Size(63, 20), TextAlign = ContentAlignment.MiddleRight, ForeColor = AppleTheme.TextSecondary };
            rightPanel.Controls.Add(lblDark);
            rightPanel.Controls.Add(_lblDarkenVal);
            y += 18;

            _tbDarken = new AppleSlider
            {
                Location = new Point(16, y),
                Size = new Size(336, 26),
                Minimum = -45,
                Maximum = 70,
                Value = 0
            };
            _tbDarken.ValueChanged += (s, e) =>
            {
                _settings.BgDarken = _tbDarken.Value;
                _lblDarkenVal.Text = _tbDarken.Value + "%";
                UpdatePreview();
            };
            rightPanel.Controls.Add(_tbDarken);
            y += 28;

            _chkShadow = new CheckBox
            {
                Text = "前景照片加上蘋果風立體柔和陰影",
                Location = new Point(20, y),
                Size = new Size(320, 24),
                Checked = true,
                ForeColor = AppleTheme.TextPrimary
            };
            _chkShadow.CheckedChanged += (s, e) =>
            {
                _settings.DrawDropShadow = _chkShadow.Checked;
                UpdatePreview();
            };
            rightPanel.Controls.Add(_chkShadow);
            y += 30;

            // Section 4: Actions
            _btnSetDesktop = new AppleButton
            {
                Text = "立即設為 Windows 電腦桌布",
                IconType = AppleIconType.DesktopMac,
                Location = new Point(20, y),
                Size = new Size(328, 40),
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                IsPrimary = true,
                CornerRadius = 11f,
                Font = new Font("Microsoft JhengHei UI", 10f, FontStyle.Bold)
            };
            _btnSetDesktop.Click += BtnSetDesktop_Click;
            rightPanel.Controls.Add(_btnSetDesktop);
            y += 46;

            _btnExportFile = new AppleButton
            {
                Text = "匯出桌布圖檔 (傳到 iPhone / 存檔)…",
                IconType = AppleIconType.ExportShare,
                Location = new Point(20, y),
                Size = new Size(328, 36),
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                IsPrimary = true,
                CornerRadius = 11f,
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold)
            };
            _btnExportFile.Click += BtnExportFile_Click;
            rightPanel.Controls.Add(_btnExportFile);
            y += 42;

            Label lblStatusHint = new Label
            {
                Text = "※ 設為桌布或匯出時，畫面上的蘋果圖示、時鐘與安全框線會自動隱藏，只輸出乾淨高畫質桌布。",
                Location = new Point(20, y),
                Size = new Size(328, 38),
                ForeColor = AppleTheme.TextSecondary,
                Font = new Font("Microsoft JhengHei UI", 8.25f)
            };
            rightPanel.Controls.Add(lblStatusHint);

            this.Controls.Add(leftContainer);
            this.Controls.Add(rightPanel);
        }

        private void AddSectionHeader(Panel parent, string text, ref int y)
        {
            Label lbl = new Label
            {
                Text = text,
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold),
                ForeColor = AppleTheme.AccentBlue,
                Location = new Point(18, y),
                Size = new Size(330, 22)
            };
            parent.Controls.Add(lbl);
            y += 24;
        }

        private void PopulateResolutions(bool phoneMode)
        {
            _updatingUi = true;
            _cbResolution.Items.Clear();
            if (!phoneMode)
            {
                Rectangle scr = Screen.PrimaryScreen.Bounds;
                _cbResolution.Items.Add(new ResPreset(string.Format("目前螢幕解析度 ({0}×{1})", scr.Width, scr.Height), scr.Width, scr.Height, false));
                _cbResolution.Items.Add(new ResPreset("電腦桌布 Full HD (1920×1080)", 1920, 1080, false));
                _cbResolution.Items.Add(new ResPreset("電腦桌布 2K QHD (2560×1440)", 2560, 1440, false));
                _cbResolution.Items.Add(new ResPreset("電腦桌布 4K UHD (3840×2160)", 3840, 2160, false));
                _cbResolution.Items.Add(new ResPreset("超寬螢幕 21:9 (3440×1440)", 3440, 1440, false));
            }
            else
            {
                _cbResolution.Items.Add(new ResPreset("iPhone 標準版 (1179×2556)", 1179, 2556, true));
                _cbResolution.Items.Add(new ResPreset("iPhone Pro Max / Plus (1290×2796)", 1290, 2796, true));
                _cbResolution.Items.Add(new ResPreset("Android 主流 FHD+ (1080×2400)", 1080, 2400, true));
                _cbResolution.Items.Add(new ResPreset("Android 旗艦 2K (1440×3200)", 1440, 3200, true));
            }
            _cbResolution.SelectedIndex = 0;
            _updatingUi = false;
            ApplySelectedResolution();
        }

        private void ModeRadio_CheckedChanged(object sender, EventArgs e)
        {
            if (_updatingUi) return;
            bool phone = _rbPhoneHome.Checked || _rbPhoneLock.Checked;
            bool prevPhone = _settings.IsPhoneMode;
            _settings.IsPhoneMode = phone;
            _settings.IsPhoneHomeScreenOverlay = _rbPhoneHome.Checked;

            if (phone != prevPhone || _cbResolution.Items.Count == 0)
            {
                PopulateResolutions(phone);
                ApplyAutoSafeZoneFit();
            }
            else
            {
                UpdatePreview();
            }
        }

        private void CbResolution_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_updatingUi) return;
            ApplySelectedResolution();
            UpdatePreview();
        }

        private void ApplySelectedResolution()
        {
            if (_cbResolution.SelectedItem is ResPreset)
            {
                ResPreset p = (ResPreset)_cbResolution.SelectedItem;
                _settings.TargetWidth = p.Width;
                _settings.TargetHeight = p.Height;
                _settings.IsPhoneMode = p.IsPhone;
            }
        }

        private void ApplyAutoSafeZoneFit()
        {
            ImageProcessor.FitPhotoToSafeZone(_sourcePhoto, _settings);
            SyncSlidersFromSettings();
            UpdatePreview();
        }

        private void SyncSlidersFromSettings()
        {
            _updatingUi = true;
            int scalePct = (int)Math.Round(_settings.Scale * 100.0f);
            scalePct = Math.Max(_tbScale.Minimum, Math.Min(_tbScale.Maximum, scalePct));
            _tbScale.Value = scalePct;
            _lblScaleVal.Text = scalePct + "%";

            int ox = (int)Math.Round(_settings.OffsetX * 100.0f);
            int oy = (int)Math.Round(_settings.OffsetY * 100.0f);
            _tbOffsetX.Value = Math.Max(_tbOffsetX.Minimum, Math.Min(_tbOffsetX.Maximum, ox));
            _tbOffsetY.Value = Math.Max(_tbOffsetY.Minimum, Math.Min(_tbOffsetY.Maximum, oy));
            _updatingUi = false;
        }

        private void UpdatePreview()
        {
            float aspect = (float)_settings.TargetWidth / Math.Max(1, _settings.TargetHeight);
            int prevW, prevH;
            if (aspect >= 1.0f)
            {
                prevW = 960;
                prevH = Math.Max(200, (int)Math.Round(prevW / aspect));
            }
            else
            {
                prevH = 920;
                prevW = Math.Max(200, (int)Math.Round(prevH * aspect));
            }

            WallpaperSettings previewSettings = new WallpaperSettings
            {
                IsPhoneMode = _settings.IsPhoneMode,
                IsPhoneHomeScreenOverlay = _settings.IsPhoneHomeScreenOverlay,
                TargetWidth = prevW,
                TargetHeight = prevH,
                Scale = _settings.Scale,
                OffsetX = _settings.OffsetX,
                OffsetY = _settings.OffsetY,
                BgMode = _settings.BgMode,
                BlurStrength = _settings.BlurStrength,
                BgDarken = _settings.BgDarken,
                CustomBgColor = _settings.CustomBgColor,
                DrawDropShadow = _settings.DrawDropShadow,
                ShowSafeZoneOverlay = _settings.ShowSafeZoneOverlay
            };

            Bitmap old = _previewBitmap;
            _previewBitmap = ImageProcessor.RenderWallpaper(_sourcePhoto, previewSettings, true);
            if (old != null) old.Dispose();

            _canvasPanel.Invalidate();
        }

        private void CanvasPanel_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_canvasPanel.BackColor);
            if (_previewBitmap == null) return;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            int availW = _canvasPanel.ClientSize.Width - 36;
            int availH = _canvasPanel.ClientSize.Height - 36;
            if (availW <= 10 || availH <= 10) return;

            float scale = Math.Min((float)availW / _previewBitmap.Width, (float)availH / _previewBitmap.Height);
            float drawW = _previewBitmap.Width * scale;
            float drawH = _previewBitmap.Height * scale;
            float drawX = (_canvasPanel.ClientSize.Width - drawW) * 0.5f;
            float drawY = (_canvasPanel.ClientSize.Height - drawH) * 0.5f;

            _lastDrawnCanvasRect = new RectangleF(drawX, drawY, drawW, drawH);

            // Soft Apple device bezel & drop shadow
            using (SolidBrush shBrush = new SolidBrush(Color.FromArgb(28, 15, 23, 42)))
            {
                g.FillRectangle(shBrush, drawX + 4, drawY + 6, drawW + 4, drawH + 4);
            }

            g.DrawImage(_previewBitmap, _lastDrawnCanvasRect);

            using (Pen framePen = new Pen(Color.FromArgb(180, 203, 213, 225), 2f))
            {
                g.DrawRectangle(framePen, drawX - 1, drawY - 1, drawW + 2, drawH + 2);
            }
        }

        private void CanvasPanel_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _isDragging = true;
                _dragStartMouse = e.Location;
                _dragStartOffsetX = _settings.OffsetX;
                _dragStartOffsetY = _settings.OffsetY;
            }
        }

        private void CanvasPanel_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging) return;
            if (_lastDrawnCanvasRect.Width <= 10 || _lastDrawnCanvasRect.Height <= 10) return;

            float dx = (e.X - _dragStartMouse.X) / _lastDrawnCanvasRect.Width;
            float dy = (e.Y - _dragStartMouse.Y) / _lastDrawnCanvasRect.Height;

            _settings.OffsetX = Math.Max(-0.85f, Math.Min(0.85f, _dragStartOffsetX + dx));
            _settings.OffsetY = Math.Max(-0.85f, Math.Min(0.85f, _dragStartOffsetY + dy));

            SyncSlidersFromSettings();
            UpdatePreview();
        }

        private void CanvasPanel_MouseUp(object sender, MouseEventArgs e)
        {
            _isDragging = false;
        }

        private void CanvasPanel_MouseWheel(object sender, MouseEventArgs e)
        {
            float delta = e.Delta > 0 ? 0.06f : -0.06f;
            _settings.Scale = Math.Max(0.25f, Math.Min(2.50f, _settings.Scale + delta));
            SyncSlidersFromSettings();
            UpdatePreview();
        }

        private void BtnSetDesktop_Click(object sender, EventArgs e)
        {
            Cursor oldCursor = this.Cursor;
            this.Cursor = Cursors.WaitCursor;
            try
            {
                using (Bitmap finalBmp = ImageProcessor.RenderWallpaper(_sourcePhoto, _settings, false))
                {
                    string savedPath, err;
                    if (ImageProcessor.SetWindowsDesktopWallpaper(finalBmp, out savedPath, out err))
                    {
                        ResultToastMessage = "已成功設為電腦桌布（主體已置中並避開遮擋）";
                        MessageBox.Show(
                            this,
                            "已將目前排版好的圖片設為您的 Windows 電腦桌布！\n\n桌布備份路徑：\n" + savedPath,
                            "已設為電腦桌布",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                        this.DialogResult = DialogResult.OK;
                        this.Close();
                    }
                    else
                    {
                        MessageBox.Show(this, "設定桌布失敗：" + err, "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
            finally
            {
                this.Cursor = oldCursor;
            }
        }

        private void BtnExportFile_Click(object sender, EventArgs e)
        {
            string baseDir = !string.IsNullOrEmpty(_sourceFilePath)
                ? Path.GetDirectoryName(_sourceFilePath)
                : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);

            string defaultFolder = Path.Combine(baseDir, "桌布");
            string baseName = !string.IsNullOrEmpty(_sourceFilePath)
                ? Path.GetFileNameWithoutExtension(_sourceFilePath)
                : "LightView_Wallpaper";

            string suffix = _settings.IsPhoneMode
                ? string.Format("_手機桌布_{0}x{1}.jpg", _settings.TargetWidth, _settings.TargetHeight)
                : string.Format("_電腦桌布_{0}x{1}.jpg", _settings.TargetWidth, _settings.TargetHeight);

            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "儲存排版後的桌布圖檔";
                sfd.InitialDirectory = Directory.Exists(defaultFolder) ? defaultFolder : baseDir;
                sfd.FileName = baseName + suffix;
                sfd.Filter = "JPG 高畫質圖片 (*.jpg)|*.jpg|PNG 無損圖片 (*.png)|*.png";

                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    Cursor oldCursor = this.Cursor;
                    this.Cursor = Cursors.WaitCursor;
                    try
                    {
                        using (Bitmap finalBmp = ImageProcessor.RenderWallpaper(_sourcePhoto, _settings, false))
                        {
                            string ext = Path.GetExtension(sfd.FileName).ToLowerInvariant();
                            if (ext == ".png")
                                finalBmp.Save(sfd.FileName, ImageFormat.Png);
                            else
                                ImageProcessor.SaveJpg(finalBmp, sfd.FileName, 96);
                        }
                        ResultToastMessage = "已匯出桌布：" + Path.GetFileName(sfd.FileName);
                        this.DialogResult = DialogResult.OK;
                        this.Close();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "匯出失敗：" + ex.Message, "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    finally
                    {
                        this.Cursor = oldCursor;
                    }
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_previewBitmap != null)
            {
                _previewBitmap.Dispose();
                _previewBitmap = null;
            }
            base.OnFormClosed(e);
        }
    }

    public class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.UpdateStyles();
        }
    }
}
