using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace LightView
{
    // 1. EXIF Camera Info Viewer & One-Click Privacy (GPS/EXIF) Scrubber Dialog
    public class ExifAndPrivacyDialog : Form
    {
        private List<PhotoItem> _photos;
        private PhotoItem _current;
        private TextBox _txtInfo;

        public string CleanedFilePath { get; private set; }

        public ExifAndPrivacyDialog(PhotoItem current, List<PhotoItem> allPhotos)
        {
            _current = current;
            _photos = allPhotos ?? new List<PhotoItem>();
            InitializeComponent();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
            LoadExifInfo();
        }

        private void InitializeComponent()
        {
            this.Text = "📷 EXIF 相機資訊 & 隱私 GPS 定位清除器 — LightView";
            this.Size = new Size(560, 470);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.25f);

            Label lblTitle = new Label
            {
                Text = "📷 照片拍攝 EXIF 資訊與隱私保護",
                Font = new Font("Microsoft JhengHei UI", 12.0f, FontStyle.Bold),
                Location = new Point(20, 16),
                Size = new Size(480, 26)
            };

            _txtInfo = new TextBox
            {
                Location = new Point(20, 50),
                Size = new Size(504, 286),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.White,
                Font = new Font("Consolas", 9.75f)
            };

            AppleButton btnStripOne = new AppleButton
            {
                Text = "🛡️ 清除本張 EXIF/GPS 並另存",
                Location = new Point(20, 354),
                Size = new Size(242, 42),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                CornerRadius = 10f,
                Font = new Font("Microsoft JhengHei UI", 9.25f, FontStyle.Bold)
            };
            btnStripOne.Click += (s, e) => StripSinglePhoto();

            AppleButton btnStripAll = new AppleButton
            {
                Text = "🛡️ 批次清除整個資料夾隱私資訊",
                Location = new Point(272, 354),
                Size = new Size(252, 42),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                CornerRadius = 10f,
                Font = new Font("Microsoft JhengHei UI", 9.25f, FontStyle.Bold)
            };
            btnStripAll.Click += (s, e) => StripBatchPhotos();

            this.Controls.AddRange(new Control[] { lblTitle, _txtInfo, btnStripOne, btnStripAll });
        }

        public static string ExtractExifSummary(string filePath)
        {
            StringBuilder sb = new StringBuilder();
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                return "尚未載入照片。";

            FileInfo fi = new FileInfo(filePath);
            sb.AppendLine("檔案名稱： " + fi.Name);
            sb.AppendLine("檔案大小： " + string.Format("{0:F2} MB ({1:N0} bytes)", fi.Length / (1024.0 * 1024.0), fi.Length));
            sb.AppendLine("修改時間： " + fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("--------------------------------------------------");

            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image img = Image.FromStream(fs, false, false))
                {
                    sb.AppendLine(string.Format("影像尺寸： {0} × {1} px", img.Width, img.Height));

                    string make = ReadExifAscii(img, 0x010F);
                    string model = ReadExifAscii(img, 0x0110);
                    string dateTaken = ReadExifAscii(img, 0x9003);
                    string software = ReadExifAscii(img, 0x0131);
                    string iso = ReadExifShort(img, 0x8827);
                    string fNum = ReadExifRational(img, 0x829D, "f/{0:0.0}");
                    string focal = ReadExifRational(img, 0x920A, "{0:0.#} mm");
                    string exp = ReadExifExposure(img, 0x829A);
                    bool hasGps = Array.IndexOf(img.PropertyIdList, 0x0002) >= 0 || Array.IndexOf(img.PropertyIdList, 0x0004) >= 0;

                    if (!string.IsNullOrEmpty(make)) sb.AppendLine("相機/手機廠牌： " + make);
                    if (!string.IsNullOrEmpty(model)) sb.AppendLine("拍攝裝置型號： " + model);
                    if (!string.IsNullOrEmpty(dateTaken)) sb.AppendLine("原始拍攝時間： " + dateTaken);
                    if (!string.IsNullOrEmpty(fNum)) sb.AppendLine("光圈值 (F-Stop)： " + fNum);
                    if (!string.IsNullOrEmpty(exp)) sb.AppendLine("快門速度： " + exp);
                    if (!string.IsNullOrEmpty(iso)) sb.AppendLine("感光度 (ISO)： " + iso);
                    if (!string.IsNullOrEmpty(focal)) sb.AppendLine("鏡頭焦距： " + focal);
                    if (!string.IsNullOrEmpty(software)) sb.AppendLine("處理軟體/系統： " + software);

                    sb.AppendLine("--------------------------------------------------");
                    sb.AppendLine(string.Format("EXIF 中繼資料欄位總數： {0} 項", img.PropertyIdList.Length));
                    sb.AppendLine(hasGps ? "⚠️ GPS 定位隱私警告：本張照片內含 GPS 經緯度位置資訊！分享前建議清除。" : "✅ GPS 狀態：未偵測到 GPS 定位資訊。");
                }
            }
            catch
            {
                sb.AppendLine("（此圖片格式不含標準 EXIF 區塊或已被去個資處理）");
            }
            return sb.ToString();
        }

        private static string ReadExifAscii(Image img, int id)
        {
            if (Array.IndexOf(img.PropertyIdList, id) < 0) return "";
            try { return Encoding.ASCII.GetString(img.GetPropertyItem(id).Value).Trim('\0', ' '); } catch { return ""; }
        }

        private static string ReadExifShort(Image img, int id)
        {
            if (Array.IndexOf(img.PropertyIdList, id) < 0) return "";
            try { return BitConverter.ToUInt16(img.GetPropertyItem(id).Value, 0).ToString(); } catch { return ""; }
        }

        private static string ReadExifRational(Image img, int id, string fmt)
        {
            if (Array.IndexOf(img.PropertyIdList, id) < 0) return "";
            try
            {
                byte[] v = img.GetPropertyItem(id).Value;
                uint num = BitConverter.ToUInt32(v, 0);
                uint den = BitConverter.ToUInt32(v, 4);
                if (den == 0) return "";
                return string.Format(fmt, (double)num / den);
            }
            catch { return ""; }
        }

        private static string ReadExifExposure(Image img, int id)
        {
            if (Array.IndexOf(img.PropertyIdList, id) < 0) return "";
            try
            {
                byte[] v = img.GetPropertyItem(id).Value;
                uint num = BitConverter.ToUInt32(v, 0);
                uint den = BitConverter.ToUInt32(v, 4);
                if (den == 0 || num == 0) return "";
                double sec = (double)num / den;
                if (sec < 1.0) return string.Format("1/{0} 秒", Math.Round(1.0 / sec));
                return string.Format("{0:0.##} 秒", sec);
            }
            catch { return ""; }
        }

        // Re-encodes pure pixels into a clean Bitmap with ZERO EXIF / GPS metadata!
        public static void SaveMetadataStrippedCopy(string srcPath, string dstPath)
        {
            using (Bitmap raw = ImageProcessor.LoadBitmapUnlocked(srcPath))
            {
                if (dstPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    raw.Save(dstPath, ImageFormat.Png);
                else
                    ImageProcessor.SaveJpg(raw, dstPath, 95);
            }
        }

        private void LoadExifInfo()
        {
            _txtInfo.Text = (_current != null) ? ExtractExifSummary(_current.FilePath) : "請先開啟一張照片。";
        }

        private void StripSinglePhoto()
        {
            if (_current == null) return;
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "儲存已清除 EXIF/GPS 隱私資訊的照片";
                sfd.InitialDirectory = Path.GetDirectoryName(_current.FilePath);
                sfd.FileName = Path.GetFileNameWithoutExtension(_current.FilePath) + "_已去個資.jpg";
                sfd.Filter = "JPG 照片 (*.jpg)|*.jpg|PNG 無損 (*.png)|*.png";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    SaveMetadataStrippedCopy(_current.FilePath, sfd.FileName);
                    CleanedFilePath = sfd.FileName;
                    MessageBox.Show(this, "✅ 已徹底清除所有 GPS 定位與相機 EXIF 隱私資訊！\n儲存於：" + sfd.FileName, "隱私保護完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    this.DialogResult = DialogResult.OK;
                    this.Close();
                }
            }
        }

        private void StripBatchPhotos()
        {
            List<PhotoItem> imgs = new List<PhotoItem>();
            foreach (PhotoItem p in _photos) if (!p.IsMedia) imgs.Add(p);
            if (imgs.Count == 0) return;

            string outDir = Path.Combine(Path.GetDirectoryName(imgs[0].FilePath), "已清除隱私資訊");
            if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);

            int ok = 0;
            foreach (PhotoItem p in imgs)
            {
                try
                {
                    string dst = Path.Combine(outDir, Path.GetFileNameWithoutExtension(p.FilePath) + ".jpg");
                    SaveMetadataStrippedCopy(p.FilePath, dst);
                    ok++;
                }
                catch { }
            }
            MessageBox.Show(this, string.Format("✅ 已批次清除 {0} 張照片的 GPS / EXIF 隱私資訊！\n資料夾：{1}", ok, outDir), "批次去個資完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + outDir + "\""); } catch { }
        }
    }

    // 2. Batch Watermark & Batch Photo Renamer Utility Dialog
    public class WatermarkAndRenameDialog : Form
    {
        private List<PhotoItem> _photos;
        private TextBox _txtWmText;
        private ComboBox _cbWmPos;
        private NumericUpDown _numWmOpacity;
        private NumericUpDown _numWmSize;

        private TextBox _txtRenamePrefix;
        private NumericUpDown _numStartIdx;
        private CheckBox _chkAddDate;
        private ListBox _lbRenamePreview;

        public bool DidRename { get; private set; }

        public WatermarkAndRenameDialog(List<PhotoItem> photos)
        {
            _photos = new List<PhotoItem>();
            foreach (PhotoItem p in photos) if (!p.IsMedia) _photos.Add(p);

            InitializeComponent();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
            RefreshRenamePreview();
        }

        private void InitializeComponent()
        {
            this.Text = "💧 批次浮水印 & 批次重新命名工具 — LightView";
            this.Size = new Size(640, 520);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.25f);

            TabControl tabs = new TabControl { Dock = DockStyle.Fill };

            // Tab 1: Batch Watermark
            TabPage tabWm = new TabPage("💧 批次加上浮水印") { BackColor = Color.White, Padding = new Padding(18) };
            int y = 20;
            tabWm.Controls.Add(new Label { Text = string.Format("將套用至目前 {0} 張照片（輸出至 \\已加浮水印 資料夾，絕不破壞原圖）", _photos.Count), Location = new Point(20, y), Size = new Size(560, 22), ForeColor = AppleTheme.AccentBlue, Font = new Font("Microsoft JhengHei UI", 9.25f, FontStyle.Bold) });
            y += 38;

            tabWm.Controls.Add(new Label { Text = "浮水印文字：", Location = new Point(20, y + 4), Size = new Size(92, 22) });
            _txtWmText = new TextBox { Location = new Point(116, y), Size = new Size(450, 26), Text = "© Matt · LightView " + DateTime.Now.Year };
            tabWm.Controls.Add(_txtWmText);
            y += 40;

            tabWm.Controls.Add(new Label { Text = "擺放位置：", Location = new Point(20, y + 4), Size = new Size(92, 22) });
            _cbWmPos = new ComboBox { Location = new Point(116, y), Size = new Size(210, 26), DropDownStyle = ComboBoxStyle.DropDownList };
            _cbWmPos.Items.AddRange(new object[] { "右下角 (經典攝影浮水印)", "左下角", "正中央大字", "防盜用滿版斜紋浮水印 (Tiled)" });
            _cbWmPos.SelectedIndex = 0;
            tabWm.Controls.Add(_cbWmPos);
            y += 40;

            tabWm.Controls.Add(new Label { Text = "透明度 (%)：", Location = new Point(20, y + 4), Size = new Size(92, 22) });
            _numWmOpacity = new NumericUpDown { Location = new Point(116, y + 1), Size = new Size(74, 26), Minimum = 10, Maximum = 100, Value = 65 };
            tabWm.Controls.Add(_numWmOpacity);

            tabWm.Controls.Add(new Label { Text = "字體比例 (%)：", Location = new Point(216, y + 4), Size = new Size(98, 22) });
            _numWmSize = new NumericUpDown { Location = new Point(318, y + 1), Size = new Size(74, 26), Minimum = 50, Maximum = 250, Value = 100 };
            tabWm.Controls.Add(_numWmSize);
            y += 58;

            AppleButton btnRunWm = new AppleButton
            {
                Text = "💧 立即批次加上浮水印並匯出",
                Location = new Point(20, y),
                Size = new Size(546, 46),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                CornerRadius = 11f,
                Font = new Font("Microsoft JhengHei UI", 10.25f, FontStyle.Bold)
            };
            btnRunWm.Click += BtnRunWm_Click;
            tabWm.Controls.Add(btnRunWm);

            // Tab 2: Batch Renamer
            TabPage tabRen = new TabPage("🏷️ 批次重新命名") { BackColor = Color.White, Padding = new Padding(18) };
            int ry = 18;
            tabRen.Controls.Add(new Label { Text = "檔名前綴：", Location = new Point(20, ry + 4), Size = new Size(78, 22) });
            _txtRenamePrefix = new TextBox { Location = new Point(100, ry), Size = new Size(190, 26), Text = "Photo_" };
            _txtRenamePrefix.TextChanged += (s, e) => RefreshRenamePreview();

            tabRen.Controls.Add(new Label { Text = "起始編號：", Location = new Point(304, ry + 4), Size = new Size(74, 22) });
            _numStartIdx = new NumericUpDown { Location = new Point(380, ry + 1), Size = new Size(64, 26), Minimum = 1, Maximum = 9999, Value = 1 };
            _numStartIdx.ValueChanged += (s, e) => RefreshRenamePreview();

            _chkAddDate = new CheckBox { Text = "加上今日日期", Location = new Point(456, ry + 3), Size = new Size(124, 24), Checked = false };
            _chkAddDate.CheckedChanged += (s, e) => RefreshRenamePreview();
            tabRen.Controls.AddRange(new Control[] { _txtRenamePrefix, _numStartIdx, _chkAddDate });
            ry += 38;

            tabRen.Controls.Add(new Label { Text = "重新命名預覽（原檔名 ➔ 新檔名）：", Location = new Point(20, ry), Size = new Size(340, 20), ForeColor = AppleTheme.TextSecondary });
            ry += 22;

            _lbRenamePreview = new ListBox { Location = new Point(20, ry), Size = new Size(560, 260), Font = new Font("Consolas", 9.0f) };
            tabRen.Controls.Add(_lbRenamePreview);
            ry += 274;

            AppleButton btnRunRename = new AppleButton
            {
                Text = "🏷️ 確認執行批次重新命名",
                Location = new Point(20, ry),
                Size = new Size(560, 44),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                CornerRadius = 10f,
                Font = new Font("Microsoft JhengHei UI", 10f, FontStyle.Bold)
            };
            btnRunRename.Click += BtnRunRename_Click;
            tabRen.Controls.Add(btnRunRename);

            tabs.TabPages.Add(tabWm);
            tabs.TabPages.Add(tabRen);
            this.Controls.Add(tabs);
        }

        public static void ApplyWatermarkToBitmap(Bitmap bmp, string text, int posMode, int opacityPct, int sizePct)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

                int alpha = (int)Math.Round(255 * Math.Max(0.1, Math.Min(1.0, opacityPct / 100.0)));
                float fontSz = Math.Max(14f, (bmp.Width * 0.032f) * (sizePct / 100f));

                using (Font f = new Font("Microsoft JhengHei UI", fontSz, FontStyle.Bold))
                using (SolidBrush fg = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
                using (SolidBrush sh = new SolidBrush(Color.FromArgb((int)(alpha * 0.65), 0, 0, 0)))
                {
                    SizeF sz = g.MeasureString(text, f);
                    float pad = Math.Max(16f, bmp.Width * 0.025f);

                    if (posMode == 3) // Tiled diagonal watermark
                    {
                        float stepX = Math.Max(sz.Width * 1.45f, bmp.Width * 0.30f);
                        float stepY = Math.Max(sz.Height * 3.0f, bmp.Height * 0.22f);
                        for (float y = -bmp.Height * 0.3f; y < bmp.Height * 1.3f; y += stepY)
                        {
                            for (float x = -bmp.Width * 0.3f; x < bmp.Width * 1.3f; x += stepX)
                            {
                                GraphicsState st = g.Save();
                                g.TranslateTransform(x, y);
                                g.RotateTransform(-28f);
                                g.DrawString(text, f, sh, 2f, 2f);
                                g.DrawString(text, f, fg, 0f, 0f);
                                g.Restore(st);
                            }
                        }
                    }
                    else
                    {
                        float x = bmp.Width - sz.Width - pad;
                        float y = bmp.Height - sz.Height - pad;
                        if (posMode == 1) x = pad;
                        else if (posMode == 2) { x = (bmp.Width - sz.Width) * 0.5f; y = (bmp.Height - sz.Height) * 0.5f; }
                        g.DrawString(text, f, sh, x + 2f, y + 2f);
                        g.DrawString(text, f, fg, x, y);
                    }
                }
            }
        }

        private void BtnRunWm_Click(object sender, EventArgs e)
        {
            if (_photos.Count == 0) return;
            string outDir = Path.Combine(Path.GetDirectoryName(_photos[0].FilePath), "已加浮水印");
            if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);

            int ok = 0;
            foreach (PhotoItem p in _photos)
            {
                try
                {
                    using (Bitmap raw = ImageProcessor.LoadBitmapUnlocked(p.FilePath))
                    using (Bitmap adj = ImageProcessor.ApplyAdjustments(raw, p.Adjustment))
                    {
                        ApplyWatermarkToBitmap(adj, _txtWmText.Text, _cbWmPos.SelectedIndex, (int)_numWmOpacity.Value, (int)_numWmSize.Value);
                        string dst = Path.Combine(outDir, Path.GetFileNameWithoutExtension(p.FilePath) + ".jpg");
                        ImageProcessor.SaveJpg(adj, dst, 95);
                        ok++;
                    }
                }
                catch { }
            }
            MessageBox.Show(this, string.Format("✅ 已為 {0} 張照片加上浮水印並儲存於：\n{1}", ok, outDir), "批次浮水印完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + outDir + "\""); } catch { }
        }

        private string ComputeNewFileName(PhotoItem item, int seqNum)
        {
            string ext = Path.GetExtension(item.FilePath);
            string datePart = _chkAddDate.Checked ? (DateTime.Now.ToString("yyyyMMdd") + "_") : "";
            string prefix = _txtRenamePrefix.Text.Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) prefix = prefix.Replace(c, '_');
            return string.Format("{0}{1}{2:D3}{3}", datePart, prefix, seqNum, ext);
        }

        private void RefreshRenamePreview()
        {
            _lbRenamePreview.Items.Clear();
            int seq = (int)_numStartIdx.Value;
            foreach (PhotoItem p in _photos)
            {
                _lbRenamePreview.Items.Add(string.Format("{0}   ➔   {1}", p.FileName, ComputeNewFileName(p, seq)));
                seq++;
            }
        }

        private void BtnRunRename_Click(object sender, EventArgs e)
        {
            if (_photos.Count == 0) return;
            int seq = (int)_numStartIdx.Value;
            int ok = 0;
            foreach (PhotoItem p in _photos)
            {
                try
                {
                    string dir = Path.GetDirectoryName(p.FilePath);
                    string newPath = Path.Combine(dir, ComputeNewFileName(p, seq));
                    if (!string.Equals(p.FilePath, newPath, StringComparison.OrdinalIgnoreCase) && !File.Exists(newPath))
                    {
                        File.Move(p.FilePath, newPath);
                        ok++;
                    }
                }
                catch { }
                seq++;
            }
            DidRename = (ok > 0);
            MessageBox.Show(this, string.Format("✅ 已成功批次重新命名 {0} 個檔案！", ok), "批次重新命名完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            this.DialogResult = DialogResult.OK;
            this.Close();
        }
    }
}
