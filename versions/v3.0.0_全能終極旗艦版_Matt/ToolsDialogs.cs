using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace LightView
{
    public class ExportDialog : Form
    {
        private List<PhotoItem> _allPhotos;
        private PhotoItem _currentPhoto;

        private RadioButton _rbScopeSelected;
        private RadioButton _rbScopeAdjusted;
        private RadioButton _rbScopeAll;
        private ComboBox _cbSizePreset;
        private RadioButton _rbFmtKeep;
        private RadioButton _rbFmtJpg;
        private TrackBar _tbQuality;
        private Label _lblQuality;
        private ComboBox _cbMaxSize;
        private TextBox _txtOutFolder;

        public int ExportedCount { get; private set; }
        public string OutputFolder { get; private set; }

        public ExportDialog(List<PhotoItem> allPhotos, PhotoItem currentPhoto, bool defaultSmallFileMode)
        {
            _allPhotos = allPhotos ?? new List<PhotoItem>();
            _currentPhoto = currentPhoto;
            InitializeComponent(defaultSmallFileMode);
        }

        private void InitializeComponent(bool defaultSmallFileMode)
        {
            this.Text = defaultSmallFileMode ? "轉小檔（批次縮圖與壓縮）" : "匯出照片 / 批次調整尺寸";
            this.Size = new Size(540, 490);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.5f);
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }

            int y = 18;

            // Scope
            Label lblScope = new Label { Text = "匯出範圍：", Location = new Point(22, y), Size = new Size(100, 22), Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold) };
            this.Controls.Add(lblScope);
            y += 26;

            int selCount = 0, adjCount = 0;
            foreach (PhotoItem p in _allPhotos)
            {
                if (p.Selected) selCount++;
                if (p.Adjustment.HasAdjustments) adjCount++;
            }

            _rbScopeSelected = new RadioButton
            {
                Text = selCount > 1 ? string.Format("選取的照片 ({0} 張)", selCount) : "目前這張照片 (1 張)",
                Location = new Point(26, y),
                Size = new Size(175, 24),
                Checked = true
            };
            _rbScopeAdjusted = new RadioButton
            {
                Text = string.Format("有調整的 ({0} 張)", adjCount),
                Location = new Point(205, y),
                Size = new Size(150, 24),
                Enabled = adjCount > 0
            };
            _rbScopeAll = new RadioButton
            {
                Text = string.Format("全部照片 ({0} 張)", _allPhotos.Count),
                Location = new Point(360, y),
                Size = new Size(150, 24)
            };
            this.Controls.Add(_rbScopeSelected);
            this.Controls.Add(_rbScopeAdjusted);
            this.Controls.Add(_rbScopeAll);
            y += 36;

            // Size Preset
            Label lblSize = new Label { Text = "輸出尺寸與排版：", Location = new Point(22, y), Size = new Size(200, 22), Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold) };
            this.Controls.Add(lblSize);
            y += 26;

            _cbSizePreset = new ComboBox
            {
                Location = new Point(26, y),
                Size = new Size(470, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.White,
                ForeColor = AppleTheme.TextPrimary
            };
            _cbSizePreset.Items.AddRange(new object[]
            {
                "原始尺寸（不縮放）",
                "長邊縮小 1280 px（保持比例，小圖不會放大）",
                "長邊縮小 1920 px（保持比例，小圖不會放大）",
                "長邊縮小 2560 px（保持比例，小圖不會放大）",
                "手機桌布（置中且避開時鐘遮擋） - iPhone (1179×2556)",
                "手機桌布（置中且避開時鐘遮擋） - iPhone Pro Max (1290×2796)",
                "手機桌布（置中且避開時鐘遮擋） - Android (1080×2400)",
                "手機桌布（置中且避開時鐘遮擋） - Android 2K (1440×3200)",
                "電腦桌布（置中且避開工作列） - Full HD (1920×1080)",
                "電腦桌布（置中且避開工作列） - 2K (2560×1440)",
                "電腦桌布（置中且避開工作列） - 4K (3840×2160)",
                "社群正方形 1:1（1080×1080 裁切填滿）",
                "IG 直式 4:5（1080×1350 裁切填滿）",
                "限時動態 9:16（1080×1920 裁切填滿）"
            });
            _cbSizePreset.SelectedIndex = defaultSmallFileMode ? 2 : 0;
            this.Controls.Add(_cbSizePreset);
            y += 40;

            // Format
            Label lblFmt = new Label { Text = "檔案格式与畫質：", Location = new Point(22, y), Size = new Size(200, 22), Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold) };
            this.Controls.Add(lblFmt);
            y += 26;

            _rbFmtJpg = new RadioButton { Text = "轉為 JPG 格式", Location = new Point(26, y), Size = new Size(150, 24), Checked = true };
            _rbFmtKeep = new RadioButton { Text = "維持原格式", Location = new Point(190, y), Size = new Size(150, 24) };
            this.Controls.Add(_rbFmtJpg);
            this.Controls.Add(_rbFmtKeep);
            y += 32;

            Label lblQ = new Label { Text = "JPG 畫質：", Location = new Point(26, y), Size = new Size(90, 22) };
            _lblQuality = new Label { Text = "90%", Location = new Point(440, y), Size = new Size(55, 22), TextAlign = ContentAlignment.MiddleRight };
            this.Controls.Add(lblQ);
            this.Controls.Add(_lblQuality);
            y += 22;

            _tbQuality = new TrackBar
            {
                Location = new Point(22, y),
                Size = new Size(478, 30),
                Minimum = 30,
                Maximum = 100,
                Value = defaultSmallFileMode ? 82 : 92,
                TickStyle = TickStyle.None,
                AutoSize = false
            };
            _lblQuality.Text = _tbQuality.Value + "%";
            _tbQuality.Scroll += (s, e) => _lblQuality.Text = _tbQuality.Value + "%";
            this.Controls.Add(_tbQuality);
            y += 36;

            Label lblMax = new Label { Text = "每張檔案大小上限 (JPG)：", Location = new Point(26, y + 3), Size = new Size(190, 22) };
            _cbMaxSize = new ComboBox
            {
                Location = new Point(220, y),
                Size = new Size(276, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.White,
                ForeColor = AppleTheme.TextPrimary
            };
            _cbMaxSize.Items.AddRange(new object[]
            {
                "不限制檔案大小",
                "上限 300 KB（適合表單上傳）",
                "上限 500 KB（適合一般網站）",
                "上限 1 MB (1000 KB)",
                "上限 2 MB (2000 KB)"
            });
            _cbMaxSize.SelectedIndex = defaultSmallFileMode ? 2 : 0;
            this.Controls.Add(lblMax);
            this.Controls.Add(_cbMaxSize);
            y += 40;

            // Output directory
            Label lblDir = new Label { Text = "儲存資料夾：", Location = new Point(22, y), Size = new Size(150, 22), Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold) };
            this.Controls.Add(lblDir);
            y += 26;

            string baseFolder = (_currentPhoto != null)
                ? Path.GetDirectoryName(_currentPhoto.FilePath)
                : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            string subName = defaultSmallFileMode ? "小檔" : "已匯出";

            _txtOutFolder = new TextBox
            {
                Location = new Point(26, y),
                Size = new Size(380, 26),
                Text = Path.Combine(baseFolder, subName),
                BackColor = Color.White,
                ForeColor = AppleTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
            AppleButton btnBrowse = new AppleButton
            {
                Text = "瀏覽…",
                IconType = AppleIconType.Folder,
                Location = new Point(414, y - 2),
                Size = new Size(82, 28)
            };
            btnBrowse.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { SelectedPath = _txtOutFolder.Text })
                {
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                        _txtOutFolder.Text = fbd.SelectedPath;
                }
            };
            this.Controls.Add(_txtOutFolder);
            this.Controls.Add(btnBrowse);
            y += 48;

            AppleButton btnExport = new AppleButton
            {
                Text = "開始匯出",
                IconType = AppleIconType.ExportShare,
                Location = new Point(260, y),
                Size = new Size(130, 36),
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold)
            };
            btnExport.Click += BtnExport_Click;

            AppleButton btnCancel = new AppleButton
            {
                Text = "取消",
                Location = new Point(402, y),
                Size = new Size(94, 36)
            };
            btnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; this.Close(); };

            this.Controls.Add(btnExport);
            this.Controls.Add(btnCancel);
        }

        private void BtnExport_Click(object sender, EventArgs e)
        {
            List<PhotoItem> targets = new List<PhotoItem>();
            if (_rbScopeAll.Checked)
            {
                targets.AddRange(_allPhotos);
            }
            else if (_rbScopeAdjusted.Checked)
            {
                foreach (PhotoItem p in _allPhotos)
                    if (p.Adjustment.HasAdjustments) targets.Add(p);
            }
            else
            {
                foreach (PhotoItem p in _allPhotos)
                    if (p.Selected) targets.Add(p);
                if (targets.Count == 0 && _currentPhoto != null)
                    targets.Add(_currentPhoto);
            }

            if (targets.Count == 0) return;

            OutputFolder = _txtOutFolder.Text.Trim();
            if (!Directory.Exists(OutputFolder))
                Directory.CreateDirectory(OutputFolder);

            int maxKb = 0;
            if (_cbMaxSize.SelectedIndex == 1) maxKb = 300;
            else if (_cbMaxSize.SelectedIndex == 2) maxKb = 500;
            else if (_cbMaxSize.SelectedIndex == 3) maxKb = 1000;
            else if (_cbMaxSize.SelectedIndex == 4) maxKb = 2000;

            int presetIdx = _cbSizePreset.SelectedIndex;
            int quality = _tbQuality.Value;
            bool forceJpg = _rbFmtJpg.Checked;

            Cursor old = this.Cursor;
            this.Cursor = Cursors.WaitCursor;
            int count = 0;
            try
            {
                foreach (PhotoItem item in targets)
                {
                    using (Bitmap raw = ImageProcessor.LoadBitmapUnlocked(item.FilePath))
                    using (Bitmap adjBmp = ImageProcessor.ApplyAdjustments(raw, item.Adjustment))
                    using (Bitmap finalBmp = ProcessResizePreset(adjBmp, presetIdx))
                    {
                        string ext = forceJpg ? ".jpg" : Path.GetExtension(item.FilePath).ToLowerInvariant();
                        string outPath = Path.Combine(OutputFolder, Path.GetFileNameWithoutExtension(item.FilePath) + ext);

                        if (ext == ".jpg" || ext == ".jpeg")
                            ImageProcessor.SaveJpgWithMaxSize(finalBmp, outPath, quality, maxKb);
                        else if (ext == ".png")
                            finalBmp.Save(outPath, ImageFormat.Png);
                        else
                            ImageProcessor.SaveJpgWithMaxSize(finalBmp, Path.ChangeExtension(outPath, ".jpg"), quality, maxKb);

                        item.ExportedSinceLastEdit = true;
                        count++;
                    }
                }
            }
            finally
            {
                this.Cursor = old;
            }

            ExportedCount = count;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private Bitmap ProcessResizePreset(Bitmap src, int presetIndex)
        {
            if (presetIndex == 1 || presetIndex == 2 || presetIndex == 3)
            {
                int maxLongEdge = presetIndex == 1 ? 1280 : (presetIndex == 2 ? 1920 : 2560);
                int longEdge = Math.Max(src.Width, src.Height);
                if (longEdge <= maxLongEdge)
                    return new Bitmap(src);

                double ratio = (double)maxLongEdge / longEdge;
                int nw = Math.Max(1, (int)Math.Round(src.Width * ratio));
                int nh = Math.Max(1, (int)Math.Round(src.Height * ratio));
                Bitmap res = new Bitmap(nw, nh, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(res))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(src, 0, 0, nw, nh);
                }
                return res;
            }
            else if (presetIndex >= 4 && presetIndex <= 10)
            {
                // Smart Wallpaper presets (with safe zone centering + blurred glass fill!)
                int tw = 1920, th = 1080;
                bool isPhone = false;
                if (presetIndex == 4) { tw = 1179; th = 2556; isPhone = true; }
                else if (presetIndex == 5) { tw = 1290; th = 2796; isPhone = true; }
                else if (presetIndex == 6) { tw = 1080; th = 2400; isPhone = true; }
                else if (presetIndex == 7) { tw = 1440; th = 3200; isPhone = true; }
                else if (presetIndex == 8) { tw = 1920; th = 1080; isPhone = false; }
                else if (presetIndex == 9) { tw = 2560; th = 1440; isPhone = false; }
                else if (presetIndex == 10) { tw = 3840; th = 2160; isPhone = false; }

                WallpaperSettings ws = new WallpaperSettings
                {
                    IsPhoneMode = isPhone,
                    TargetWidth = tw,
                    TargetHeight = th,
                    BgMode = WallpaperBgMode.BlurredGlass,
                    BlurStrength = 28,
                    BgDarken = 25,
                    DrawDropShadow = true
                };
                ImageProcessor.FitPhotoToSafeZone(src, ws);
                return ImageProcessor.RenderWallpaper(src, ws, false);
            }
            else if (presetIndex >= 11 && presetIndex <= 13)
            {
                int tw = 1080, th = 1080;
                if (presetIndex == 12) { tw = 1080; th = 1350; }
                else if (presetIndex == 13) { tw = 1080; th = 1920; }

                Bitmap res = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(res))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    float scale = Math.Max((float)tw / src.Width, (float)th / src.Height);
                    float w = src.Width * scale;
                    float h = src.Height * scale;
                    g.DrawImage(src, (tw - w) * 0.5f, (th - h) * 0.5f, w, h);
                }
                return res;
            }

            return new Bitmap(src);
        }
    }

    public class PdfToolsDialog : Form
    {
        private List<PhotoItem> _photos;
        private ListBox _lbPhotos;
        private RadioButton _rbMergeOne;
        private RadioButton _rbSeparate;
        private ComboBox _cbPerPage;
        private ComboBox _cbPaper;
        private ComboBox _cbOrient;
        private ComboBox _cbQuality;

        public string SavedPdfPath { get; private set; }

        public PdfToolsDialog(List<PhotoItem> photos)
        {
            _photos = new List<PhotoItem>(photos);
            InitializeComponent();
        }

        private void InitializeComponent()
        {
            this.Text = "照片轉成 PDF 工具 (LightView PDF)";
            this.Size = new Size(680, 440);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.5f);
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }

            int y = 20;
            Label lblLeft = new Label { Text = "PDF 版面與輸出設定", Location = new Point(22, y), Size = new Size(260, 24), Font = new Font("Microsoft JhengHei UI", 10.5f, FontStyle.Bold) };
            this.Controls.Add(lblLeft);

            Label lblRight = new Label { Text = string.Format("照片清單與順序 ({0} 張)", _photos.Count), Location = new Point(340, y), Size = new Size(280, 24), Font = new Font("Microsoft JhengHei UI", 10.5f, FontStyle.Bold) };
            this.Controls.Add(lblRight);
            y += 32;

            _rbMergeOne = new RadioButton { Text = "合併成一份 PDF", Location = new Point(26, y), Size = new Size(150, 24), Checked = true };
            _rbSeparate = new RadioButton { Text = "每張各別一個 PDF", Location = new Point(180, y), Size = new Size(150, 24) };
            this.Controls.Add(_rbMergeOne);
            this.Controls.Add(_rbSeparate);

            _lbPhotos = new ListBox
            {
                Location = new Point(340, y),
                Size = new Size(305, 250),
                BackColor = Color.White,
                ForeColor = AppleTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
            RefreshPhotoList();
            this.Controls.Add(_lbPhotos);
            y += 38;

            AddComboRow("一頁幾張：", out _cbPerPage, new string[] { "1 張 (滿版)", "2 張", "4 張 (2×2)", "6 張 (2×3)", "9 張 (3×3)" }, 0, ref y);
            AddComboRow("紙張尺寸：", out _cbPaper, new string[] { "A4 標準紙張", "符合照片原始比例" }, 0, ref y);
            AddComboRow("頁面方向：", out _cbOrient, new string[] { "直式 (Portrait)", "橫式 (Landscape)" }, 0, ref y);
            AddComboRow("輸出畫質：", out _cbQuality, new string[] { "高畫質 (適合列印)", "標準 (平衡檔案大小)", "小檔 (適合傳送)" }, 1, ref y);

            // Reorder buttons under listbox
            AppleButton btnUp = new AppleButton { Text = "▲ 上移", Location = new Point(340, 312), Size = new Size(92, 30) };
            AppleButton btnDown = new AppleButton { Text = "▼ 下移", Location = new Point(438, 312), Size = new Size(92, 30) };
            AppleButton btnRemove = new AppleButton { Text = "✕ 移除", Location = new Point(536, 312), Size = new Size(109, 30) };

            btnUp.Click += (s, e) =>
            {
                int i = _lbPhotos.SelectedIndex;
                if (i > 0)
                {
                    PhotoItem tmp = _photos[i - 1];
                    _photos[i - 1] = _photos[i];
                    _photos[i] = tmp;
                    RefreshPhotoList();
                    _lbPhotos.SelectedIndex = i - 1;
                }
            };
            btnDown.Click += (s, e) =>
            {
                int i = _lbPhotos.SelectedIndex;
                if (i >= 0 && i < _photos.Count - 1)
                {
                    PhotoItem tmp = _photos[i + 1];
                    _photos[i + 1] = _photos[i];
                    _photos[i] = tmp;
                    RefreshPhotoList();
                    _lbPhotos.SelectedIndex = i + 1;
                }
            };
            btnRemove.Click += (s, e) =>
            {
                int i = _lbPhotos.SelectedIndex;
                if (i >= 0 && _photos.Count > 1)
                {
                    _photos.RemoveAt(i);
                    RefreshPhotoList();
                }
            };
            this.Controls.Add(btnUp);
            this.Controls.Add(btnDown);
            this.Controls.Add(btnRemove);

            AppleButton btnCreate = new AppleButton
            {
                Text = "產生 PDF…",
                IconType = AppleIconType.PdfDoc,
                Location = new Point(390, 354),
                Size = new Size(150, 36),
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold)
            };
            btnCreate.Click += BtnCreate_Click;

            AppleButton btnCancel = new AppleButton
            {
                Text = "取消",
                Location = new Point(550, 354),
                Size = new Size(95, 36)
            };
            btnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; this.Close(); };

            this.Controls.Add(btnCreate);
            this.Controls.Add(btnCancel);
        }

        private void AddComboRow(string label, out ComboBox cb, string[] items, int defaultIdx, ref int y)
        {
            Label lbl = new Label { Text = label, Location = new Point(26, y + 4), Size = new Size(90, 22) };
            cb = new ComboBox
            {
                Location = new Point(120, y),
                Size = new Size(195, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.White,
                ForeColor = AppleTheme.TextPrimary
            };
            cb.Items.AddRange(items);
            cb.SelectedIndex = defaultIdx;
            this.Controls.Add(lbl);
            this.Controls.Add(cb);
            y += 40;
        }

        private void RefreshPhotoList()
        {
            _lbPhotos.Items.Clear();
            for (int i = 0; i < _photos.Count; i++)
                _lbPhotos.Items.Add(string.Format("{0}. {1}", i + 1, _photos[i].FileName));
        }

        private void BtnCreate_Click(object sender, EventArgs e)
        {
            if (_photos.Count == 0) return;

            int[] perPageMap = new int[] { 1, 2, 4, 6, 9 };
            int perPage = perPageMap[Math.Max(0, _cbPerPage.SelectedIndex)];
            bool fitPhoto = (_cbPaper.SelectedIndex == 1);
            bool landscape = (_cbOrient.SelectedIndex == 1);
            int jpgQ = _cbQuality.SelectedIndex == 0 ? 92 : (_cbQuality.SelectedIndex == 1 ? 82 : 65);

            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "PDF 文件 (*.pdf)|*.pdf";
                sfd.FileName = Path.GetFileNameWithoutExtension(_photos[0].FilePath) + (_photos.Count > 1 ? "_合併.pdf" : ".pdf");
                sfd.InitialDirectory = Path.GetDirectoryName(_photos[0].FilePath);

                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    Cursor old = this.Cursor;
                    this.Cursor = Cursors.WaitCursor;
                    try
                    {
                        SimplePdfWriter.CreatePhotoPdf(_photos, sfd.FileName, perPage, fitPhoto, landscape, jpgQ);
                        SavedPdfPath = sfd.FileName;
                        this.DialogResult = DialogResult.OK;
                        this.Close();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "產生 PDF 失敗：" + ex.Message, "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    finally
                    {
                        this.Cursor = old;
                    }
                }
            }
        }
    }

    public static class SimplePdfWriter
    {
        public static void CreatePhotoPdf(List<PhotoItem> photos, string outPdfPath, int perPage, bool fitPhoto, bool landscape, int jpgQuality)
        {
            // Render each page as a composed JPEG and write a valid PDF 1.4 file with /DCTDecode image streams
            List<byte[]> pageJpegs = new List<byte[]>();
            List<Size> pagePoints = new List<Size>();

            int idx = 0;
            while (idx < photos.Count)
            {
                List<PhotoItem> batch = new List<PhotoItem>();
                for (int k = 0; k < perPage && idx < photos.Count; k++, idx++)
                    batch.Add(photos[idx]);

                int pageW = landscape ? 1754 : 1240; // ~150 DPI A4
                int pageH = landscape ? 1240 : 1754;
                int ptW = landscape ? 842 : 595;
                int ptH = landscape ? 595 : 842;

                using (Bitmap firstRaw = ImageProcessor.LoadBitmapUnlocked(batch[0].FilePath))
                using (Bitmap firstAdj = ImageProcessor.ApplyAdjustments(firstRaw, batch[0].Adjustment))
                {
                    if (fitPhoto && perPage == 1)
                    {
                        pageW = Math.Min(2400, firstAdj.Width);
                        pageH = Math.Max(100, (int)Math.Round((double)firstAdj.Height / firstAdj.Width * pageW));
                        ptW = 595;
                        ptH = Math.Max(100, (int)Math.Round((double)pageH / pageW * ptW));
                    }

                    using (Bitmap pageBmp = new Bitmap(pageW, pageH, PixelFormat.Format24bppRgb))
                    using (Graphics g = Graphics.FromImage(pageBmp))
                    {
                        g.Clear(Color.White);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                        int cols = perPage == 1 ? 1 : (perPage <= 4 ? (landscape ? 2 : (perPage == 2 ? 1 : 2)) : 3);
                        int rows = (int)Math.Ceiling((double)perPage / cols);
                        int pad = fitPhoto && perPage == 1 ? 0 : 28;
                        int cellW = (pageW - pad * (cols + 1)) / cols;
                        int cellH = (pageH - pad * (rows + 1)) / rows;

                        for (int b = 0; b < batch.Count; b++)
                        {
                            int r = b / cols;
                            int c = b % cols;
                            int cx = pad + c * (cellW + pad);
                            int cy = pad + r * (cellH + pad);

                            using (Bitmap raw = ImageProcessor.LoadBitmapUnlocked(batch[b].FilePath))
                            using (Bitmap adj = ImageProcessor.ApplyAdjustments(raw, batch[b].Adjustment))
                            {
                                float sc = Math.Min((float)cellW / adj.Width, (float)cellH / adj.Height);
                                float dw = adj.Width * sc;
                                float dh = adj.Height * sc;
                                g.DrawImage(adj, cx + (cellW - dw) * 0.5f, cy + (cellH - dh) * 0.5f, dw, dh);
                            }
                        }

                        using (MemoryStream ms = new MemoryStream())
                        {
                            ImageCodecInfo enc = null;
                            foreach (ImageCodecInfo ci in ImageCodecInfo.GetImageDecoders())
                                if (ci.FormatID == ImageFormat.Jpeg.Guid) { enc = ci; break; }

                            using (EncoderParameters ep = new EncoderParameters(1))
                            {
                                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)jpgQuality);
                                pageBmp.Save(ms, enc, ep);
                            }
                            pageJpegs.Add(ms.ToArray());
                            pagePoints.Add(new Size(ptW, ptH));
                        }
                    }
                }
            }

            WritePdfDocument(outPdfPath, pageJpegs, pagePoints);
        }

        private static void WritePdfDocument(string path, List<byte[]> jpegs, List<Size> pagePts)
        {
            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                List<long> offsets = new List<long>();
                Action<string> writeStr = (s) =>
                {
                    byte[] b = Encoding.ASCII.GetBytes(s);
                    fs.Write(b, 0, b.Length);
                };

                writeStr("%PDF-1.4\n");

                // Object 1: Catalog
                offsets.Add(fs.Position);
                writeStr("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

                // Object 2: Pages
                int pageCount = jpegs.Count;
                StringBuilder kids = new StringBuilder();
                for (int i = 0; i < pageCount; i++)
                {
                    int pageObjId = 3 + i * 3;
                    kids.AppendFormat("{0} 0 R ", pageObjId);
                }
                offsets.Add(fs.Position);
                writeStr(string.Format("2 0 obj\n<< /Type /Pages /Kids [ {0}] /Count {1} >>\nendobj\n", kids, pageCount));

                for (int i = 0; i < pageCount; i++)
                {
                    int pageObjId = 3 + i * 3;
                    int contentObjId = pageObjId + 1;
                    int imgObjId = pageObjId + 2;
                    int ptW = pagePts[i].Width;
                    int ptH = pagePts[i].Height;

                    // Decode JPEG dimensions from stream
                    int pxW = ptW, pxH = ptH;
                    using (MemoryStream ms = new MemoryStream(jpegs[i]))
                    using (Image im = Image.FromStream(ms))
                    {
                        pxW = im.Width;
                        pxH = im.Height;
                    }

                    // Page object
                    offsets.Add(fs.Position);
                    writeStr(string.Format(
                        "{0} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {1} {2}] /Resources << /XObject << /Im0 {3} 0 R >> >> /Contents {4} 0 R >>\nendobj\n",
                        pageObjId, ptW, ptH, imgObjId, contentObjId));

                    // Content stream
                    string content = string.Format("q\n{0} 0 0 {1} 0 0 cm\n/Im0 Do\nQ\n", ptW, ptH);
                    offsets.Add(fs.Position);
                    writeStr(string.Format("{0} 0 obj\n<< /Length {1} >>\nstream\n{2}endstream\nendobj\n",
                        contentObjId, content.Length, content));

                    // Image XObject
                    offsets.Add(fs.Position);
                    writeStr(string.Format(
                        "{0} 0 obj\n<< /Type /XObject /Subtype /Image /Width {1} /Height {2} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {3} >>\nstream\n",
                        imgObjId, pxW, pxH, jpegs[i].Length));
                    fs.Write(jpegs[i], 0, jpegs[i].Length);
                    writeStr("\nendstream\nendobj\n");
                }

                // Info object
                int infoObjId = 3 + pageCount * 3;
                offsets.Add(fs.Position);
                writeStr(string.Format("{0} 0 obj\n<< /Producer (LightView) /Creator (LightView) >>\nendobj\n", infoObjId));

                long xrefPos = fs.Position;
                writeStr(string.Format("xref\n0 {0}\n0000000000 65535 f \n", offsets.Count + 1));
                foreach (long off in offsets)
                {
                    writeStr(string.Format("{0:D10} 00000 n \n", off));
                }
                writeStr(string.Format("trailer\n<< /Size {0} /Root 1 0 R /Info {1} 0 R >>\nstartxref\n{2}\n%%EOF\n",
                    offsets.Count + 1, infoObjId, xrefPos));
            }
        }
    }
}
