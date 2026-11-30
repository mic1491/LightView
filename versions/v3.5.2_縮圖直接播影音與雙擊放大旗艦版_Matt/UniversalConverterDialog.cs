using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace LightView
{
    public enum TargetImageFormat
    {
        Jpg = 0,
        Png = 1,
        Bmp = 2,
        Tiff = 3,
        Ico = 4,
        Pdf = 5
    }

    // One-Click Universal Image Format Converter Studio (WebP / AVIF / HEIC / JFIF / RAW / PNG / BMP / TIFF -> JPG / PNG / BMP / TIFF / ICO / PDF)
    public class UniversalConverterDialog : Form
    {
        private List<string> _filePaths = new List<string>();
        private ListBox _lbFiles;
        private Label _lblCount;
        private ComboBox _cbFormat;
        private AppleSlider _tbQuality;
        private Label _lblQualityVal;
        private ComboBox _cbResize;
        private TextBox _txtOutDir;
        private CheckBox _chkStripExif;
        private CheckBox _chkOpenFolder;
        private ProgressBar _progressBar;
        private Label _lblStatus;
        private AppleButton _btnConvert;

        public int ConvertedCount { get; private set; }
        public string OutputFolder { get; private set; }
        public string FirstConvertedFile { get; private set; }

        public UniversalConverterDialog(List<PhotoItem> initialItems)
        {
            if (initialItems != null && initialItems.Count > 0)
            {
                // 1. Prioritize user-selected images first
                foreach (PhotoItem p in initialItems)
                {
                    if (p.Selected && p.IsImage && File.Exists(p.FilePath))
                        AddUniquePath(p.FilePath);
                }

                // 2. If none selected, prioritize special web/phone/RAW files (.webp/.avif/.heic/.arw/etc.)
                if (_filePaths.Count == 0)
                {
                    foreach (PhotoItem p in initialItems)
                    {
                        if (p.IsImage && File.Exists(p.FilePath) && IsSpecialConvertibleExt(p.FilePath))
                            AddUniquePath(p.FilePath);
                    }
                }

                // 3. Otherwise include all currently loaded images
                if (_filePaths.Count == 0)
                {
                    foreach (PhotoItem p in initialItems)
                    {
                        if (p.IsImage && File.Exists(p.FilePath))
                            AddUniquePath(p.FilePath);
                    }
                }
            }

            InitializeComponent();
            RefreshListAndDefaultOutput();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
        }

        public static bool IsSpecialConvertibleExt(string path)
        {
            string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            return ext == ".webp" || ext == ".avif" || ext == ".heic" || ext == ".heif" || ext == ".hif" ||
                   ext == ".jfif" || ext == ".jxl" || ext == ".arw" || ext == ".cr2" || ext == ".cr3" ||
                   ext == ".nef" || ext == ".dng" || ext == ".orf" || ext == ".rw2" || ext == ".raf";
        }

        private void AddUniquePath(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            foreach (string existing in _filePaths)
                if (string.Equals(existing, path, StringComparison.OrdinalIgnoreCase)) return;
            _filePaths.Add(path);
        }

        private void InitializeComponent()
        {
            this.Text = "🔄 萬用圖片轉檔中心 (WebP / AVIF / HEIC / RAW ➔ JPG / PNG / ICO / PDF)";
            this.Size = new Size(720, 610);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.25f);
            this.AllowDrop = true;
            this.DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            this.DragDrop += (s, e) =>
            {
                string[] dropped = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (dropped != null)
                {
                    foreach (string p in dropped)
                    {
                        if (Directory.Exists(p)) AddFolderImages(p);
                        else if (ImageProcessor.IsSupportedImageFile(p)) AddUniquePath(p);
                    }
                    RefreshListAndDefaultOutput();
                }
            };

            int y = 16;
            Label lblTitle = new Label
            {
                Text = "🔄 一鍵萬用圖片轉檔中心",
                Font = new Font("Microsoft JhengHei UI", 13.0f, FontStyle.Bold),
                ForeColor = AppleTheme.TextPrimary,
                Location = new Point(20, y),
                Size = new Size(460, 28)
            };
            this.Controls.Add(lblTitle);
            y += 30;

            Label lblSub = new Label
            {
                Text = "支援網頁 WebP / AVIF / JFIF、手機 HEIC / HEIF、單眼 RAW (ARW/CR2/NEF/DNG) 及各類圖片批次互轉（可直接拖放檔案進來）",
                Font = new Font("Microsoft JhengHei UI", 8.25f),
                ForeColor = AppleTheme.TextSecondary,
                Location = new Point(20, y),
                Size = new Size(666, 22)
            };
            this.Controls.Add(lblSub);
            y += 28;

            // File toolbar
            AppleButton btnAddFiles = new AppleButton
            {
                Text = "+ 加入圖片檔…",
                Location = new Point(20, y),
                Size = new Size(124, 32),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                CornerRadius = 8f,
                Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold)
            };
            btnAddFiles.Click += BtnAddFiles_Click;

            AppleButton btnAddFolder = new AppleButton
            {
                Text = "📂 加入資料夾…",
                Location = new Point(150, y),
                Size = new Size(122, 32),
                CornerRadius = 8f
            };
            btnAddFolder.Click += BtnAddFolder_Click;

            AppleButton btnRemove = new AppleButton
            {
                Text = "移除所選",
                Location = new Point(278, y),
                Size = new Size(84, 32),
                CornerRadius = 8f
            };
            btnRemove.Click += (s, e) =>
            {
                if (_lbFiles.SelectedIndex >= 0 && _lbFiles.SelectedIndex < _filePaths.Count)
                {
                    _filePaths.RemoveAt(_lbFiles.SelectedIndex);
                    RefreshListAndDefaultOutput();
                }
            };

            AppleButton btnClear = new AppleButton
            {
                Text = "清空清單",
                Location = new Point(368, y),
                Size = new Size(84, 32),
                CornerRadius = 8f
            };
            btnClear.Click += (s, e) =>
            {
                _filePaths.Clear();
                RefreshListAndDefaultOutput();
            };

            _lblCount = new Label
            {
                Text = "共 0 張待轉檔圖片",
                Location = new Point(464, y + 6),
                Size = new Size(220, 22),
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = AppleTheme.AccentBlue,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold)
            };

            this.Controls.AddRange(new Control[] { btnAddFiles, btnAddFolder, btnRemove, btnClear, _lblCount });
            y += 40;

            _lbFiles = new ListBox
            {
                Location = new Point(20, y),
                Size = new Size(664, 152),
                BackColor = Color.White,
                ForeColor = AppleTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                HorizontalScrollbar = true,
                Font = new Font("Microsoft JhengHei UI", 8.75f)
            };
            this.Controls.Add(_lbFiles);
            y += 162;

            // Conversion Settings Card
            Panel card = new Panel
            {
                Location = new Point(20, y),
                Size = new Size(664, 198),
                BackColor = Color.White
            };
            card.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                    e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
            };

            int cy = 14;
            Label lblFmt = new Label { Text = "輸出目標格式：", Location = new Point(16, cy + 4), Size = new Size(106, 22), Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold) };
            _cbFormat = new ComboBox
            {
                Location = new Point(126, cy),
                Size = new Size(292, 26),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cbFormat.Items.AddRange(new object[]
            {
                "JPG (.jpg) — 最通用相容（LINE / Word / 印表機首選）",
                "PNG (.png) — 無損高畫質（完整保留透明背景）",
                "BMP (.bmp) — 原始無壓縮點陣圖",
                "TIFF (.tif) — 專業印刷與無損保存",
                "ICO (.ico) — Windows 256px 程式圖示檔",
                "PDF (.pdf) — 全部圖片合併成一份 PDF 文件"
            });
            _cbFormat.SelectedIndex = 0;
            _cbFormat.SelectedIndexChanged += (s, e) =>
            {
                bool isJpg = (_cbFormat.SelectedIndex == 0);
                _tbQuality.Enabled = isJpg;
                _lblQualityVal.ForeColor = isJpg ? AppleTheme.AccentBlue : AppleTheme.TextSecondary;
                UpdateSuggestedOutDirName();
            };

            Label lblQ = new Label { Text = "JPG 畫質：", Location = new Point(430, cy + 4), Size = new Size(74, 22) };
            _tbQuality = new AppleSlider { Location = new Point(504, cy + 2), Size = new Size(102, 24), Minimum = 60, Maximum = 100, Value = 95 };
            _lblQualityVal = new Label { Text = "95%", Location = new Point(608, cy + 4), Size = new Size(44, 22), ForeColor = AppleTheme.AccentBlue, Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold) };
            _tbQuality.ValueChanged += (s, e) => _lblQualityVal.Text = _tbQuality.Value + "%";
            card.Controls.AddRange(new Control[] { lblFmt, _cbFormat, lblQ, _tbQuality, _lblQualityVal });
            cy += 42;

            Label lblSize = new Label { Text = "尺寸調整選項：", Location = new Point(16, cy + 4), Size = new Size(106, 22), Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold) };
            _cbResize = new ComboBox
            {
                Location = new Point(126, cy),
                Size = new Size(292, 26),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cbResize.Items.AddRange(new object[]
            {
                "保持原始解析度（不縮放）",
                "長邊上限 2560 px（2K 超清）",
                "長邊上限 1920 px（Full HD 簡報適用）",
                "長邊上限 1280 px（LINE / Email 輕量快傳）",
                "長邊上限 800 px（網頁縮圖）"
            });
            _cbResize.SelectedIndex = 0;
            card.Controls.AddRange(new Control[] { lblSize, _cbResize });
            cy += 42;

            Label lblOut = new Label { Text = "輸出儲存位置：", Location = new Point(16, cy + 4), Size = new Size(106, 22), Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold) };
            _txtOutDir = new TextBox { Location = new Point(126, cy + 1), Size = new Size(432, 25) };
            AppleButton btnBrowseOut = new AppleButton { Text = "瀏覽…", Location = new Point(566, cy - 2), Size = new Size(80, 30), CornerRadius = 8f };
            btnBrowseOut.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = "選擇轉檔後的儲存資料夾", SelectedPath = _txtOutDir.Text })
                {
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                        _txtOutDir.Text = fbd.SelectedPath;
                }
            };
            card.Controls.AddRange(new Control[] { lblOut, _txtOutDir, btnBrowseOut });
            cy += 42;

            _chkStripExif = new CheckBox
            {
                Text = "轉檔時自動移除 GPS 與相機 EXIF 個資（分享上網更安心）",
                Location = new Point(16, cy),
                Size = new Size(420, 24),
                Checked = true
            };
            _chkOpenFolder = new CheckBox
            {
                Text = "轉檔完成後自動開啟輸出資料夾",
                Location = new Point(16, cy + 28),
                Size = new Size(340, 24),
                Checked = true
            };
            card.Controls.AddRange(new Control[] { _chkStripExif, _chkOpenFolder });

            this.Controls.Add(card);
            y += 208;

            _progressBar = new ProgressBar { Location = new Point(20, y), Size = new Size(664, 18), Style = ProgressBarStyle.Continuous };
            this.Controls.Add(_progressBar);
            y += 24;

            _lblStatus = new Label
            {
                Text = "就緒：點擊「開始一鍵轉檔」即可快速完成轉換（不會修改或刪除原始檔案）",
                Location = new Point(20, y),
                Size = new Size(420, 26),
                ForeColor = AppleTheme.TextSecondary,
                TextAlign = ContentAlignment.MiddleLeft
            };

            _btnConvert = new AppleButton
            {
                Text = "⚡ 開始一鍵萬用轉檔",
                Location = new Point(448, y - 4),
                Size = new Size(156, 38),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                CornerRadius = 10f,
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold)
            };
            _btnConvert.Click += BtnConvert_Click;

            AppleButton btnClose = new AppleButton
            {
                Text = "關閉",
                Location = new Point(612, y - 4),
                Size = new Size(72, 38),
                CornerRadius = 10f
            };
            btnClose.Click += (s, e) => this.Close();

            this.Controls.AddRange(new Control[] { _lblStatus, _btnConvert, btnClose });
        }

        private void BtnAddFiles_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "選擇要轉檔的圖片（支援 WebP / AVIF / HEIC / RAW / PNG / JPG 等）";
                ofd.Filter =
                    "所有支援的圖片 (WebP/AVIF/HEIC/RAW/JPG/PNG)|*.webp;*.avif;*.heic;*.heif;*.hif;*.jfif;*.jxl;*.arw;*.cr2;*.cr3;*.nef;*.dng;*.orf;*.rw2;*.raf;*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.ico|" +
                    "網頁與手機圖片 (*.webp;*.avif;*.heic;*.heif;*.jfif)|*.webp;*.avif;*.heic;*.heif;*.hif;*.jfif;*.jxl|" +
                    "單眼相機 RAW 檔 (*.arw;*.cr2;*.cr3;*.nef;*.dng)|*.arw;*.cr2;*.cr3;*.nef;*.dng;*.orf;*.rw2;*.raf|" +
                    "所有檔案 (*.*)|*.*";
                ofd.Multiselect = true;
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    foreach (string f in ofd.FileNames)
                        AddUniquePath(f);
                    RefreshListAndDefaultOutput();
                }
            }
        }

        private void BtnAddFolder_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = "選擇要整批加入轉檔的圖片資料夾" })
            {
                if (fbd.ShowDialog(this) == DialogResult.OK)
                {
                    AddFolderImages(fbd.SelectedPath);
                    RefreshListAndDefaultOutput();
                }
            }
        }

        private void AddFolderImages(string dir)
        {
            try
            {
                string[] files = Directory.GetFiles(dir);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (string f in files)
                {
                    if (ImageProcessor.IsSupportedImageFile(f))
                        AddUniquePath(f);
                }
            }
            catch { }
        }

        private void RefreshListAndDefaultOutput()
        {
            _lbFiles.Items.Clear();
            foreach (string f in _filePaths)
            {
                string ext = Path.GetExtension(f).ToUpperInvariant().TrimStart('.');
                _lbFiles.Items.Add(string.Format("[{0}]  {1}   ({2})", ext, Path.GetFileName(f), Path.GetDirectoryName(f)));
            }
            _lblCount.Text = string.Format("共 {0} 張待轉檔圖片", _filePaths.Count);
            UpdateSuggestedOutDirName();
        }

        private void UpdateSuggestedOutDirName()
        {
            string baseDir = (_filePaths.Count > 0)
                ? Path.GetDirectoryName(_filePaths[0])
                : Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            string[] fmtNames = new string[] { "JPG", "PNG", "BMP", "TIFF", "ICO", "PDF" };
            string suffix = fmtNames[Math.Max(0, Math.Min(fmtNames.Length - 1, _cbFormat.SelectedIndex))];
            _txtOutDir.Text = Path.Combine(baseDir, "已轉檔_" + suffix);
        }

        private int GetSelectedMaxEdge()
        {
            switch (_cbResize.SelectedIndex)
            {
                case 1: return 2560;
                case 2: return 1920;
                case 3: return 1280;
                case 4: return 800;
                default: return 0;
            }
        }

        public static string ConvertSingleImageFile(string srcPath, string outDir, TargetImageFormat targetFmt, int jpgQuality, int maxEdge)
        {
            if (!Directory.Exists(outDir))
                Directory.CreateDirectory(outDir);

            using (Bitmap raw = ImageProcessor.LoadBitmapUnlocked(srcPath))
            using (Bitmap resized = (maxEdge > 0) ? ImageProcessor.CreateDisplayBitmap(raw, maxEdge) : new Bitmap(raw))
            {
                string baseName = Path.GetFileNameWithoutExtension(srcPath);
                string ext = ".jpg";
                if (targetFmt == TargetImageFormat.Png) ext = ".png";
                else if (targetFmt == TargetImageFormat.Bmp) ext = ".bmp";
                else if (targetFmt == TargetImageFormat.Tiff) ext = ".tif";
                else if (targetFmt == TargetImageFormat.Ico) ext = ".ico";

                string outPath = Path.Combine(outDir, baseName + ext);
                int dup = 2;
                while (File.Exists(outPath) && string.Equals(outPath, srcPath, StringComparison.OrdinalIgnoreCase))
                {
                    outPath = Path.Combine(outDir, baseName + "_" + (dup++) + ext);
                }

                if (targetFmt == TargetImageFormat.Jpg)
                {
                    // Composite onto white background so transparent WebP/PNG doesn't turn black in JPG!
                    using (Bitmap flat = FlattenOnWhiteBackground(resized))
                        ImageProcessor.SaveJpg(flat, outPath, jpgQuality);
                }
                else if (targetFmt == TargetImageFormat.Png)
                {
                    resized.Save(outPath, ImageFormat.Png);
                }
                else if (targetFmt == TargetImageFormat.Bmp)
                {
                    using (Bitmap flat = FlattenOnWhiteBackground(resized))
                        flat.Save(outPath, ImageFormat.Bmp);
                }
                else if (targetFmt == TargetImageFormat.Tiff)
                {
                    resized.Save(outPath, ImageFormat.Tiff);
                }
                else if (targetFmt == TargetImageFormat.Ico)
                {
                    SaveBitmapAs256Ico(resized, outPath);
                }

                return outPath;
            }
        }

        private static Bitmap FlattenOnWhiteBackground(Bitmap src)
        {
            Bitmap flat = new Bitmap(src.Width, src.Height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(flat))
            {
                g.Clear(Color.White);
                g.DrawImage(src, 0, 0, src.Width, src.Height);
            }
            return flat;
        }

        private static void SaveBitmapAs256Ico(Bitmap src, string icoPath)
        {
            using (Bitmap sq = new Bitmap(256, 256, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(sq))
                {
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.Clear(Color.Transparent);
                    float sc = Math.Min(256f / src.Width, 256f / src.Height);
                    float dw = src.Width * sc;
                    float dh = src.Height * sc;
                    g.DrawImage(src, (256f - dw) * 0.5f, (256f - dh) * 0.5f, dw, dh);
                }
                using (MemoryStream pngMs = new MemoryStream())
                {
                    sq.Save(pngMs, ImageFormat.Png);
                    byte[] pngBytes = pngMs.ToArray();
                    using (FileStream fs = new FileStream(icoPath, FileMode.Create, FileAccess.Write))
                    using (BinaryWriter bw = new BinaryWriter(fs))
                    {
                        bw.Write((ushort)0); // Reserved
                        bw.Write((ushort)1); // Icon type
                        bw.Write((ushort)1); // 1 image
                        bw.Write((byte)0);   // 256px width
                        bw.Write((byte)0);   // 256px height
                        bw.Write((byte)0);   // palette
                        bw.Write((byte)0);   // reserved
                        bw.Write((ushort)1); // planes
                        bw.Write((ushort)32);// bpp
                        bw.Write((uint)pngBytes.Length);
                        bw.Write((uint)22);  // offset (6 + 16)
                        bw.Write(pngBytes);
                    }
                }
            }
        }

        private void BtnConvert_Click(object sender, EventArgs e)
        {
            if (_filePaths.Count == 0)
            {
                BtnAddFiles_Click(sender, e);
                if (_filePaths.Count == 0) return;
            }

            string outDir = _txtOutDir.Text.Trim();
            if (string.IsNullOrEmpty(outDir))
            {
                MessageBox.Show(this, "請指定輸出儲存資料夾！", "萬用轉檔", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            TargetImageFormat fmt = (TargetImageFormat)Math.Max(0, Math.Min(5, _cbFormat.SelectedIndex));
            int quality = _tbQuality.Value;
            int maxEdge = GetSelectedMaxEdge();

            _btnConvert.Enabled = false;
            _progressBar.Maximum = _filePaths.Count;
            _progressBar.Value = 0;
            ConvertedCount = 0;
            OutputFolder = outDir;
            FirstConvertedFile = null;

            List<string> errors = new List<string>();
            Cursor oldCur = this.Cursor;
            this.Cursor = Cursors.WaitCursor;

            try
            {
                if (!Directory.Exists(outDir))
                    Directory.CreateDirectory(outDir);

                if (fmt == TargetImageFormat.Pdf)
                {
                    List<byte[]> pageJpegs = new List<byte[]>();
                    List<Size> pagePts = new List<Size>();
                    ImageCodecInfo jpegEnc = null;
                    foreach (ImageCodecInfo ci in ImageCodecInfo.GetImageEncoders())
                        if (ci.FormatID == ImageFormat.Jpeg.Guid) { jpegEnc = ci; break; }

                    for (int i = 0; i < _filePaths.Count; i++)
                    {
                        _lblStatus.Text = string.Format("正在處理 ({0}/{1})：{2}", i + 1, _filePaths.Count, Path.GetFileName(_filePaths[i]));
                        Application.DoEvents();
                        try
                        {
                            using (Bitmap raw = ImageProcessor.LoadBitmapUnlocked(_filePaths[i]))
                            using (Bitmap resized = (maxEdge > 0) ? ImageProcessor.CreateDisplayBitmap(raw, maxEdge) : new Bitmap(raw))
                            using (Bitmap flat = FlattenOnWhiteBackground(resized))
                            using (MemoryStream ms = new MemoryStream())
                            using (EncoderParameters ep = new EncoderParameters(1))
                            {
                                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality);
                                flat.Save(ms, jpegEnc, ep);
                                pageJpegs.Add(ms.ToArray());
                                int ptW = 595;
                                int ptH = Math.Max(100, (int)Math.Round((double)flat.Height / flat.Width * ptW));
                                pagePts.Add(new Size(ptW, ptH));
                                ConvertedCount++;
                            }
                        }
                        catch (Exception ex)
                        {
                            errors.Add(Path.GetFileName(_filePaths[i]) + "：" + ex.Message);
                        }
                        _progressBar.Value = i + 1;
                    }

                    if (pageJpegs.Count > 0)
                    {
                        string pdfPath = Path.Combine(outDir, "LightView_轉檔合併_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".pdf");
                        SimplePdfWriter.WritePdfDocument(pdfPath, pageJpegs, pagePts);
                        FirstConvertedFile = pdfPath;
                    }
                }
                else
                {
                    for (int i = 0; i < _filePaths.Count; i++)
                    {
                        string src = _filePaths[i];
                        _lblStatus.Text = string.Format("正在轉檔 ({0}/{1})：{2}", i + 1, _filePaths.Count, Path.GetFileName(src));
                        Application.DoEvents();

                        try
                        {
                            string outPath = ConvertSingleImageFile(src, outDir, fmt, quality, maxEdge);
                            if (FirstConvertedFile == null) FirstConvertedFile = outPath;
                            ConvertedCount++;
                        }
                        catch (Exception ex)
                        {
                            // Attempt automatic WIC codec helper if missing HEIC/WebP/AVIF codec and retry once
                            if (CodecAutoInstaller.EnsureCodecsForFile(this, src, false))
                            {
                                try
                                {
                                    string outPath = ConvertSingleImageFile(src, outDir, fmt, quality, maxEdge);
                                    if (FirstConvertedFile == null) FirstConvertedFile = outPath;
                                    ConvertedCount++;
                                }
                                catch (Exception ex2) { errors.Add(Path.GetFileName(src) + "：" + ex2.Message); }
                            }
                            else
                            {
                                errors.Add(Path.GetFileName(src) + "：" + ex.Message);
                            }
                        }
                        _progressBar.Value = i + 1;
                    }
                }
            }
            finally
            {
                this.Cursor = oldCur;
                _btnConvert.Enabled = true;
            }

            _lblStatus.Text = string.Format("✅ 轉檔完成！成功 {0} 張{1}", ConvertedCount, errors.Count > 0 ? string.Format("（略過 {0} 張）", errors.Count) : "");

            if (ConvertedCount > 0)
            {
                if (_chkOpenFolder.Checked && Directory.Exists(outDir))
                {
                    try { System.Diagnostics.Process.Start("explorer.exe", "\"" + outDir + "\""); } catch { }
                }
                string msg = string.Format("✅ 萬用轉檔完成！共成功轉換 {0} 張圖片。\n\n儲存資料夾：\n{1}", ConvertedCount, outDir);
                if (errors.Count > 0)
                    msg += "\n\n以下檔案無法解碼已略過：\n• " + string.Join("\n• ", errors.ToArray());
                MessageBox.Show(this, msg, "LightView 萬用轉檔中心", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            else if (errors.Count > 0)
            {
                MessageBox.Show(this, "轉檔失敗：\n• " + string.Join("\n• ", errors.ToArray()), "LightView 萬用轉檔中心", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
