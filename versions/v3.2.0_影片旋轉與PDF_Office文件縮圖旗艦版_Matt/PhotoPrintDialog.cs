using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.IO;
using System.Windows.Forms;

namespace LightView
{
    public class PrintLayoutPreset
    {
        public string Name { get; set; }
        public string Subtitle { get; set; }
        public int Cols { get; set; }
        public int Rows { get; set; }
        public bool ShowFileNameByDefault { get; set; }

        public int CellsPerPage { get { return Cols * Rows; } }
    }

    // Classic Windows Photo Viewer Style Multi-Layout Photo Print Studio (Fresh Apple Light Mode)
    // Supports Full Page, 1/2 Page (2-up), 4-Grid (2x2), 6-Grid (2x3), Wallet (9-up 3x3), Contact Sheet (20-up & 35-up)
    public class PhotoPrintDialog : Form
    {
        private List<PhotoItem> _sourcePhotos;
        private List<PrintLayoutPreset> _presets;
        private int _selectedLayoutIndex = 0;
        private int _previewPageIndex = 0;

        // Cached preview bitmaps so live page switching and layout clicking are instant
        private Dictionary<string, Bitmap> _thumbCache = new Dictionary<string, Bitmap>();

        // UI Controls
        private ComboBox _cbPrinters;
        private ComboBox _cbPaperSize;
        private RadioButton _rbPortrait;
        private RadioButton _rbLandscape;
        private NumericUpDown _numCopiesPerPhoto;
        private NumericUpDown _numPrintCopies;
        private CheckBox _chkFitToFrame;
        private CheckBox _chkShowFileName;
        private CheckBox _chkDrawCutLines;
        private ListBox _lbLayouts;
        private DoubleBufferedPanel _previewCanvas;
        private Label _lblPageNav;
        private AppleButton _btnPrevPage;
        private AppleButton _btnNextPage;

        // Printing state
        private List<PhotoItem> _expandedPrintQueue = new List<PhotoItem>();
        private int _currentPrintingPage = 0;

        public bool DidPrint { get; private set; }

        public PhotoPrintDialog(List<PhotoItem> photos)
        {
            _sourcePhotos = new List<PhotoItem>();
            if (photos != null)
            {
                foreach (PhotoItem p in photos)
                {
                    if (p != null && !p.IsMedia)
                        _sourcePhotos.Add(p);
                }
            }

            _presets = new List<PrintLayoutPreset>
            {
                new PrintLayoutPreset { Name = "全頁相片 (1 張/頁)", Subtitle = "1 × 1 大幅滿版列印", Cols = 1, Rows = 1, ShowFileNameByDefault = false },
                new PrintLayoutPreset { Name = "半頁相片 — 1/2 全頁 (2 張/頁)", Subtitle = "1 × 2 經典上下兩張", Cols = 1, Rows = 2, ShowFileNameByDefault = false },
                new PrintLayoutPreset { Name = "4 格相片 (4 張/頁)", Subtitle = "2 × 2 標準四格相片", Cols = 2, Rows = 2, ShowFileNameByDefault = false },
                new PrintLayoutPreset { Name = "6 格相片 (6 張/頁)", Subtitle = "2 × 3 明信片六格", Cols = 2, Rows = 3, ShowFileNameByDefault = false },
                new PrintLayoutPreset { Name = "皮夾相片 — 9 格 (9 張/頁)", Subtitle = "3 × 3 經典皮夾/證件格", Cols = 3, Rows = 3, ShowFileNameByDefault = false },
                new PrintLayoutPreset { Name = "縮圖索引表 — 20 格 (20 張/頁)", Subtitle = "4 × 5 相簿聯絡表", Cols = 4, Rows = 5, ShowFileNameByDefault = true },
                new PrintLayoutPreset { Name = "經典縮圖表 — 35 格 (35 張/頁)", Subtitle = "5 × 7 經典 35 格聯絡表", Cols = 5, Rows = 7, ShowFileNameByDefault = true }
            };

            InitializeComponent();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
            LoadSystemPrinters();
            RebuildExpandedQueue();
            UpdatePreviewState();
        }

        private void InitializeComponent()
        {
            this.Text = "🖨️ 經典多版面相片列印工作室 — LightView";
            this.Size = new Size(1060, 720);
            this.MinimumSize = new Size(920, 620);
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.25f);

            // Top Printer & Paper Configuration Bar
            Panel topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 62,
                BackColor = Color.White,
                Padding = new Padding(16, 10, 16, 10)
            };
            topBar.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(p, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
            };

            Label lblP = new Label { Text = "印表機：", Location = new Point(16, 20), Size = new Size(56, 22), Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold) };
            _cbPrinters = new ComboBox { Location = new Point(74, 17), Size = new Size(240, 26), DropDownStyle = ComboBoxStyle.DropDownList };

            Label lblPaper = new Label { Text = "紙張：", Location = new Point(328, 20), Size = new Size(44, 22), Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold) };
            _cbPaperSize = new ComboBox { Location = new Point(374, 17), Size = new Size(138, 26), DropDownStyle = ComboBoxStyle.DropDownList };
            _cbPaperSize.Items.AddRange(new object[] { "A4 (210×297mm)", "Letter (8.5×11\")", "4×6 相片紙", "5×7 相片紙", "A3 (297×420mm)" });
            _cbPaperSize.SelectedIndex = 0;
            _cbPaperSize.SelectedIndexChanged += (s, e) => _previewCanvas.Invalidate();

            _rbPortrait = new RadioButton { Text = "直向", Location = new Point(528, 19), Size = new Size(56, 22), Checked = true };
            _rbLandscape = new RadioButton { Text = "橫向", Location = new Point(588, 19), Size = new Size(56, 22) };
            _rbPortrait.CheckedChanged += (s, e) => _previewCanvas.Invalidate();

            Label lblPer = new Label { Text = "每張相片重複：", Location = new Point(658, 20), Size = new Size(96, 22) };
            _numCopiesPerPhoto = new NumericUpDown { Location = new Point(756, 17), Size = new Size(52, 26), Minimum = 1, Maximum = 35, Value = 1 };
            _numCopiesPerPhoto.ValueChanged += (s, e) => { RebuildExpandedQueue(); UpdatePreviewState(); };

            Label lblCopies = new Label { Text = "列印份數：", Location = new Point(822, 20), Size = new Size(68, 22) };
            _numPrintCopies = new NumericUpDown { Location = new Point(892, 17), Size = new Size(52, 26), Minimum = 1, Maximum = 99, Value = 1 };

            topBar.Controls.AddRange(new Control[] { lblP, _cbPrinters, lblPaper, _cbPaperSize, _rbPortrait, _rbLandscape, lblPer, _numCopiesPerPhoto, lblCopies, _numPrintCopies });

            // Right Panel: Classic Windows Photo Viewer Layout Presets List
            Panel rightPanel = new Panel
            {
                Dock = DockStyle.Right,
                Width = 300,
                BackColor = Color.White,
                Padding = new Padding(12)
            };
            rightPanel.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(p, 0, 0, 0, rightPanel.Height);
            };

            Label lblLayoutTitle = new Label
            {
                Text = "📐 選擇列印版面 (即時預覽)",
                Dock = DockStyle.Top,
                Height = 28,
                Font = new Font("Microsoft JhengHei UI", 10.0f, FontStyle.Bold),
                ForeColor = AppleTheme.AccentBlue
            };

            _lbLayouts = new ListBox
            {
                Dock = DockStyle.Fill,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 62,
                BorderStyle = BorderStyle.None,
                BackColor = Color.White
            };
            foreach (PrintLayoutPreset preset in _presets)
                _lbLayouts.Items.Add(preset);
            _lbLayouts.SelectedIndex = 0;
            _lbLayouts.DrawItem += LbLayouts_DrawItem;
            _lbLayouts.SelectedIndexChanged += (s, e) =>
            {
                if (_lbLayouts.SelectedIndex >= 0)
                {
                    _selectedLayoutIndex = _lbLayouts.SelectedIndex;
                    _chkShowFileName.Checked = _presets[_selectedLayoutIndex].ShowFileNameByDefault;
                    _previewPageIndex = 0;
                    UpdatePreviewState();
                }
            };

            // Quick fill button when user only has 1 photo selected (e.g. fill all 4 or 9 slots with the same photo!)
            AppleButton btnFillPage = new AppleButton
            {
                Text = "✨ 自動用目前照片填滿整頁格子",
                Dock = DockStyle.Bottom,
                Height = 36,
                CornerRadius = 9f,
                Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold)
            };
            btnFillPage.Click += (s, e) =>
            {
                PrintLayoutPreset pr = _presets[_selectedLayoutIndex];
                if (_sourcePhotos.Count > 0)
                {
                    int needed = Math.Max(1, (int)Math.Ceiling((double)pr.CellsPerPage / _sourcePhotos.Count));
                    _numCopiesPerPhoto.Value = Math.Min(_numCopiesPerPhoto.Maximum, needed);
                }
            };

            rightPanel.Controls.Add(_lbLayouts);
            rightPanel.Controls.Add(lblLayoutTitle);
            rightPanel.Controls.Add(btnFillPage);

            // Bottom Action & Options Bar
            Panel bottomBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 64,
                BackColor = Color.White,
                Padding = new Padding(16, 10, 16, 10)
            };
            bottomBar.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(p, 0, 0, bottomBar.Width, 0);
            };

            _chkFitToFrame = new CheckBox
            {
                Text = "使圖片符合框架 (自動滿版裁切)",
                Location = new Point(16, 20),
                Size = new Size(216, 24),
                Checked = false,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold),
                ForeColor = AppleTheme.TextPrimary
            };
            _chkFitToFrame.CheckedChanged += (s, e) => _previewCanvas.Invalidate();

            _chkShowFileName = new CheckBox
            {
                Text = "印出檔名",
                Location = new Point(238, 20),
                Size = new Size(88, 24),
                Checked = false
            };
            _chkShowFileName.CheckedChanged += (s, e) => _previewCanvas.Invalidate();

            _chkDrawCutLines = new CheckBox
            {
                Text = "顯示淡灰裁切格線",
                Location = new Point(332, 20),
                Size = new Size(138, 24),
                Checked = false
            };
            _chkDrawCutLines.CheckedChanged += (s, e) => _previewCanvas.Invalidate();

            AppleButton btnCancel = new AppleButton
            {
                Text = "取消",
                Size = new Size(82, 38),
                CornerRadius = 10f,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            btnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; this.Close(); };

            AppleButton btnPrintNow = new AppleButton
            {
                Text = "🖨️ 開始列印",
                IconType = AppleIconType.Printer,
                Size = new Size(138, 38),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                CornerRadius = 10f,
                Font = new Font("Microsoft JhengHei UI", 9.75f, FontStyle.Bold),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            btnPrintNow.Click += BtnPrintNow_Click;

            bottomBar.Controls.AddRange(new Control[] { _chkFitToFrame, _chkShowFileName, _chkDrawCutLines, btnCancel, btnPrintNow });
            Action layoutBottomRight = () =>
            {
                btnPrintNow.Location = new Point(bottomBar.ClientSize.Width - 16 - btnPrintNow.Width, 13);
                btnCancel.Location = new Point(btnPrintNow.Left - 10 - btnCancel.Width, 13);
            };
            bottomBar.Resize += (s, e) => layoutBottomRight();

            // Center Live Paper Preview Area + Page Navigator
            Panel centerPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = AppleTheme.BgCanvas
            };

            Panel pageNavBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 44,
                BackColor = AppleTheme.BgCanvas
            };

            _btnPrevPage = new AppleButton { Text = "◀ 上一頁", Size = new Size(88, 30), CornerRadius = 8f };
            _btnPrevPage.Click += (s, e) => { if (_previewPageIndex > 0) { _previewPageIndex--; UpdatePreviewState(); } };

            _lblPageNav = new Label
            {
                Text = "第 1 / 1 頁",
                Size = new Size(260, 26),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold),
                ForeColor = AppleTheme.TextSecondary
            };

            _btnNextPage = new AppleButton { Text = "下一頁 ▶", Size = new Size(88, 30), CornerRadius = 8f };
            _btnNextPage.Click += (s, e) => { if (_previewPageIndex < GetTotalPages() - 1) { _previewPageIndex++; UpdatePreviewState(); } };

            pageNavBar.Controls.AddRange(new Control[] { _btnPrevPage, _lblPageNav, _btnNextPage });
            pageNavBar.Resize += (s, e) =>
            {
                int cx = pageNavBar.ClientSize.Width / 2;
                _lblPageNav.Location = new Point(cx - _lblPageNav.Width / 2, 9);
                _btnPrevPage.Location = new Point(_lblPageNav.Left - _btnPrevPage.Width - 8, 7);
                _btnNextPage.Location = new Point(_lblPageNav.Right + 8, 7);
            };

            _previewCanvas = new DoubleBufferedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = AppleTheme.BgCanvas
            };
            _previewCanvas.Paint += PreviewCanvas_Paint;

            centerPanel.Controls.Add(_previewCanvas);
            centerPanel.Controls.Add(pageNavBar);

            this.Controls.Add(centerPanel);
            this.Controls.Add(rightPanel);
            this.Controls.Add(bottomBar);
            this.Controls.Add(topBar);

            // Ensure proper dock order: topBar & bottomBar span full width
            bottomBar.SendToBack();
            topBar.SendToBack();
            layoutBottomRight();
        }

        private void LoadSystemPrinters()
        {
            _cbPrinters.Items.Clear();
            string defaultPrinter = "";
            try
            {
                PrinterSettings ps = new PrinterSettings();
                defaultPrinter = ps.PrinterName;
                foreach (string p in PrinterSettings.InstalledPrinters)
                {
                    _cbPrinters.Items.Add(p);
                }
            }
            catch { }

            if (_cbPrinters.Items.Count == 0)
                _cbPrinters.Items.Add("Microsoft Print to PDF");

            int defIdx = _cbPrinters.Items.IndexOf(defaultPrinter);
            _cbPrinters.SelectedIndex = defIdx >= 0 ? defIdx : 0;
        }

        private void RebuildExpandedQueue()
        {
            _expandedPrintQueue.Clear();
            int reps = (int)_numCopiesPerPhoto.Value;
            foreach (PhotoItem p in _sourcePhotos)
            {
                for (int r = 0; r < reps; r++)
                    _expandedPrintQueue.Add(p);
            }
        }

        private int GetTotalPages()
        {
            PrintLayoutPreset pr = _presets[_selectedLayoutIndex];
            if (_expandedPrintQueue.Count == 0) return 1;
            return (int)Math.Ceiling((double)_expandedPrintQueue.Count / pr.CellsPerPage);
        }

        private void UpdatePreviewState()
        {
            int totalPages = GetTotalPages();
            if (_previewPageIndex >= totalPages) _previewPageIndex = Math.Max(0, totalPages - 1);

            PrintLayoutPreset pr = _presets[_selectedLayoutIndex];
            _lblPageNav.Text = string.Format("第 {0} / {1} 頁   (共 {2} 張 · 每頁 {3} 格)",
                _previewPageIndex + 1, totalPages, _expandedPrintQueue.Count, pr.CellsPerPage);
            _btnPrevPage.Enabled = (_previewPageIndex > 0);
            _btnNextPage.Enabled = (_previewPageIndex < totalPages - 1);
            _previewCanvas.Invalidate();
        }

        private void LbLayouts_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _presets.Count) return;
            PrintLayoutPreset preset = _presets[e.Index];

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (SolidBrush bg = new SolidBrush(Color.White))
                g.FillRectangle(bg, e.Bounds);

            RectangleF card = new RectangleF(e.Bounds.X + 4, e.Bounds.Y + 3, e.Bounds.Width - 8, e.Bounds.Height - 6);
            using (GraphicsPath gp = AppleTheme.CreateRoundedRect(card, 10f))
            using (SolidBrush cardBg = new SolidBrush(selected ? Color.FromArgb(232, 242, 255) : Color.FromArgb(248, 250, 252)))
            using (Pen cardPen = new Pen(selected ? AppleTheme.AccentBlue : Color.FromArgb(226, 232, 240), selected ? 1.6f : 1f))
            {
                g.FillPath(cardBg, gp);
                g.DrawPath(cardPen, gp);
            }

            // Draw mini visual grid diagram icon on the left of each layout card (just like Windows Photo Viewer!)
            RectangleF paperMini = new RectangleF(card.X + 12, card.Y + 8, 30, 40);
            using (SolidBrush paperB = new SolidBrush(Color.White))
            using (Pen paperP = new Pen(selected ? AppleTheme.AccentBlue : Color.FromArgb(148, 163, 184), 1.2f))
            {
                g.FillRectangle(paperB, paperMini);
                g.DrawRectangle(paperP, paperMini.X, paperMini.Y, paperMini.Width, paperMini.Height);
            }

            float pad = 2.5f;
            float innerW = paperMini.Width - pad * 2;
            float innerH = paperMini.Height - pad * 2;
            float cellW = innerW / preset.Cols;
            float cellH = innerH / preset.Rows;
            using (SolidBrush cellB = new SolidBrush(selected ? AppleTheme.AccentBlue : Color.FromArgb(100, 116, 139)))
            {
                for (int r = 0; r < preset.Rows; r++)
                {
                    for (int c = 0; c < preset.Cols; c++)
                    {
                        float gap = (preset.Cols >= 4) ? 1.0f : 1.8f;
                        g.FillRectangle(cellB,
                            paperMini.X + pad + c * cellW + gap * 0.5f,
                            paperMini.Y + pad + r * cellH + gap * 0.5f,
                            Math.Max(1.5f, cellW - gap),
                            Math.Max(1.5f, cellH - gap));
                    }
                }
            }

            // Text labels
            using (Font tf = new Font("Microsoft JhengHei UI", 9.25f, selected ? FontStyle.Bold : FontStyle.Regular))
            using (Font sf = new Font("Microsoft JhengHei UI", 8.0f))
            using (SolidBrush tb = new SolidBrush(selected ? AppleTheme.AccentBlue : AppleTheme.TextPrimary))
            using (SolidBrush sb = new SolidBrush(AppleTheme.TextSecondary))
            {
                g.DrawString(preset.Name, tf, tb, card.X + 52, card.Y + 11);
                g.DrawString(preset.Subtitle, sf, sb, card.X + 52, card.Y + 32);
            }
        }

        private SizeF GetPaperAspectInches()
        {
            float w = 8.27f, h = 11.69f; // A4 default
            switch (_cbPaperSize.SelectedIndex)
            {
                case 1: w = 8.5f; h = 11.0f; break;   // Letter
                case 2: w = 4.0f; h = 6.0f; break;    // 4x6
                case 3: w = 5.0f; h = 7.0f; break;    // 5x7
                case 4: w = 11.69f; h = 16.54f; break;// A3
            }
            return _rbLandscape.Checked ? new SizeF(h, w) : new SizeF(w, h);
        }

        private Bitmap GetPreviewImageFor(PhotoItem item)
        {
            if (item == null) return null;
            string key = item.FilePath + "|" + item.Adjustment.Rotation + "|" + item.Adjustment.Brightness + "|" + item.Adjustment.Contrast;
            if (_thumbCache.ContainsKey(key)) return _thumbCache[key];

            try
            {
                using (Bitmap raw = ImageProcessor.LoadBitmapUnlocked(item.FilePath))
                using (Bitmap disp = ImageProcessor.CreateDisplayBitmap(raw, 720))
                {
                    Bitmap adj = ImageProcessor.ApplyAdjustments(disp, item.Adjustment);
                    _thumbCache[key] = adj;
                    return adj;
                }
            }
            catch
            {
                return null;
            }
        }

        private void PreviewCanvas_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(AppleTheme.BgCanvas);

            SizeF paperIn = GetPaperAspectInches();
            float availW = Math.Max(100, _previewCanvas.ClientSize.Width - 56);
            float availH = Math.Max(100, _previewCanvas.ClientSize.Height - 40);

            float scale = Math.Min(availW / paperIn.Width, availH / paperIn.Height);
            float pw = paperIn.Width * scale;
            float ph = paperIn.Height * scale;
            float px = (_previewCanvas.ClientSize.Width - pw) * 0.5f;
            float py = (_previewCanvas.ClientSize.Height - ph) * 0.5f;

            // Realistic paper drop shadow
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(30, 15, 23, 42)))
                g.FillRectangle(shadow, px + 5, py + 7, pw, ph);

            RectangleF paperRect = new RectangleF(px, py, pw, ph);
            using (SolidBrush whiteB = new SolidBrush(Color.White))
            using (Pen borderP = new Pen(Color.FromArgb(203, 213, 225), 1f))
            {
                g.FillRectangle(whiteB, paperRect);
                g.DrawRectangle(borderP, paperRect.X, paperRect.Y, paperRect.Width, paperRect.Height);
            }

            // Inner printable margin (approx 5% of paper width)
            float margin = Math.Min(pw, ph) * 0.055f;
            RectangleF contentRect = new RectangleF(px + margin, py + margin, pw - margin * 2f, ph - margin * 2f);

            RenderPrintPageToGraphics(g, contentRect, _previewPageIndex, true);
        }

        // Shared high-precision layout renderer used by BOTH Live Preview and Real Physical Printing!
        public void RenderPrintPageToGraphics(Graphics g, RectangleF printableBounds, int pageIndex, bool isPreview)
        {
            PrintLayoutPreset preset = _presets[_selectedLayoutIndex];
            int cols = preset.Cols;
            int rows = preset.Rows;
            if (_rbLandscape.Checked && cols != rows)
            {
                // Swap grid columns & rows automatically in Landscape orientation so cells match paper shape naturally!
                int tmp = cols;
                cols = rows;
                rows = tmp;
            }

            int perPage = cols * rows;
            int startIdx = pageIndex * perPage;
            float gap = (perPage == 1) ? 0f : Math.Min(printableBounds.Width, printableBounds.Height) * ((perPage >= 20) ? 0.016f : 0.024f);
            float cellW = (printableBounds.Width - gap * (cols - 1)) / cols;
            float cellH = (printableBounds.Height - gap * (rows - 1)) / rows;
            bool showNames = _chkShowFileName.Checked;
            bool fitToFrame = _chkFitToFrame.Checked;
            bool drawCutLines = _chkDrawCutLines.Checked;

            float nameStripH = showNames ? Math.Max(12f, Math.Min(22f, cellH * 0.16f)) : 0f;

            for (int slot = 0; slot < perPage; slot++)
            {
                int itemIdx = startIdx + slot;
                if (itemIdx >= _expandedPrintQueue.Count) break;

                int r = slot / cols;
                int c = slot % cols;
                float cx = printableBounds.X + c * (cellW + gap);
                float cy = printableBounds.Y + r * (cellH + gap);

                RectangleF slotRect = new RectangleF(cx, cy, cellW, cellH);
                RectangleF imgBox = new RectangleF(cx, cy, cellW, Math.Max(10f, cellH - nameStripH));

                if (drawCutLines)
                {
                    using (Pen cutPen = new Pen(Color.FromArgb(190, 203, 213, 225), 1f) { DashStyle = DashStyle.Dash })
                    {
                        g.DrawRectangle(cutPen, slotRect.X, slotRect.Y, slotRect.Width, slotRect.Height);
                    }
                }

                PhotoItem item = _expandedPrintQueue[itemIdx];
                Bitmap bmp = null;
                bool disposeAfter = false;
                if (isPreview)
                {
                    bmp = GetPreviewImageFor(item);
                }
                else
                {
                    try
                    {
                        using (Bitmap raw = ImageProcessor.LoadBitmapUnlocked(item.FilePath))
                            bmp = ImageProcessor.ApplyAdjustments(raw, item.Adjustment);
                        disposeAfter = true;
                    }
                    catch { }
                }

                if (bmp != null)
                {
                    try
                    {
                        DrawPhotoInCell(g, bmp, imgBox, fitToFrame);
                    }
                    finally
                    {
                        if (disposeAfter) bmp.Dispose();
                    }
                }

                if (showNames)
                {
                    float fontSize = Math.Max(6.5f, Math.Min(10f, nameStripH * 0.56f));
                    using (Font fnFont = new Font("Microsoft JhengHei UI", fontSize))
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(71, 85, 105)))
                    using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    {
                        RectangleF textRect = new RectangleF(cx, imgBox.Bottom, cellW, nameStripH);
                        g.DrawString(item.FileName, fnFont, tb, textRect, sf);
                    }
                }
            }
        }

        private static void DrawPhotoInCell(Graphics g, Bitmap bmp, RectangleF cell, bool fitToFrameCrop)
        {
            if (fitToFrameCrop)
            {
                // Center-crop image to fill 100% of the cell frame with zero white bars (classic "Fit picture to frame")
                float scale = Math.Max(cell.Width / bmp.Width, cell.Height / bmp.Height);
                float srcW = cell.Width / scale;
                float srcH = cell.Height / scale;
                float srcX = (bmp.Width - srcW) * 0.5f;
                float srcY = (bmp.Height - srcH) * 0.5f;

                g.DrawImage(bmp, cell, new RectangleF(srcX, srcY, srcW, srcH), GraphicsUnit.Pixel);
            }
            else
            {
                // Full photo preserved centered inside the cell with zero cropping
                float scale = Math.Min(cell.Width / bmp.Width, cell.Height / bmp.Height);
                float dw = bmp.Width * scale;
                float dh = bmp.Height * scale;
                float dx = cell.X + (cell.Width - dw) * 0.5f;
                float dy = cell.Y + (cell.Height - dh) * 0.5f;

                g.DrawImage(bmp, new RectangleF(dx, dy, dw, dh));
            }
        }

        private void BtnPrintNow_Click(object sender, EventArgs e)
        {
            if (_expandedPrintQueue.Count == 0)
            {
                MessageBox.Show(this, "目前沒有可列印的照片！", "LightView", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                using (PrintDocument pd = new PrintDocument())
                {
                    if (_cbPrinters.SelectedItem != null)
                        pd.PrinterSettings.PrinterName = _cbPrinters.SelectedItem.ToString();

                    pd.PrinterSettings.Copies = (short)_numPrintCopies.Value;
                    pd.DefaultPageSettings.Landscape = _rbLandscape.Checked;
                    pd.DefaultPageSettings.Margins = new Margins(45, 45, 45, 45); // ~0.45 inch clean photo margin

                    // Try matching selected paper size
                    PaperKind wantKind = PaperKind.A4;
                    if (_cbPaperSize.SelectedIndex == 1) wantKind = PaperKind.Letter;
                    else if (_cbPaperSize.SelectedIndex == 4) wantKind = PaperKind.A3;
                    foreach (PaperSize ps in pd.PrinterSettings.PaperSizes)
                    {
                        if (ps.Kind == wantKind)
                        {
                            pd.DefaultPageSettings.PaperSize = ps;
                            break;
                        }
                    }

                    int totalPages = GetTotalPages();
                    _currentPrintingPage = 0;

                    pd.PrintPage += (ps, pe) =>
                    {
                        pe.Graphics.SmoothingMode = SmoothingMode.HighQuality;
                        pe.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        Rectangle m = pe.MarginBounds;
                        RenderPrintPageToGraphics(pe.Graphics, new RectangleF(m.X, m.Y, m.Width, m.Height), _currentPrintingPage, false);

                        _currentPrintingPage++;
                        pe.HasMorePages = (_currentPrintingPage < totalPages);
                    };

                    pd.Print();
                    DidPrint = true;
                    this.DialogResult = DialogResult.OK;
                    this.Close();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "送出列印工作失敗：" + ex.Message, "列印錯誤", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            foreach (Bitmap b in _thumbCache.Values)
            {
                try { b.Dispose(); } catch { }
            }
            _thumbCache.Clear();
            base.OnFormClosed(e);
        }
    }
}
