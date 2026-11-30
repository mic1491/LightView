using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace LightView
{
    // WYSIWYG Document Print & Multi-Page Preview Studio for PDF, Word (.doc/.docx), Excel (.xls/.xlsx/.csv) & PowerPoint (.ppt/.pptx)
    // Supports BOTH Direct Multi-Page Print Preview (via Windows.Data.Pdf + Paginated Content Engine) AND Native Office/Acrobat Shell "printto" Printing!
    public class DocumentPrintDialog : Form
    {
        private readonly string _filePath;
        private readonly string _ext;
        private int _totalPages = 1;
        private int _previewPageIndex = 0;

        // Prepared paginated text/table data for Word/Excel/PPT direct print & preview
        private List<List<string>> _textPages = new List<List<string>>();
        private List<List<List<string>>> _tablePages = new List<List<List<string>>>();
        private bool _isPdf = false;
        private bool _isTable = false;
        private string _tableSheetTitle = "";

        private ComboBox _cbPrinters;
        private RadioButton _rbAllPages;
        private RadioButton _rbPageRange;
        private TextBox _txtPageRange;
        private ComboBox _cbOrientation;
        private NumericUpDown _numCopies;
        private Label _lblFileBadge;
        private Label _lblPageNav;
        private AppleButton _btnPrevPage;
        private AppleButton _btnNextPage;
        private DoubleBufferedPanel _previewPanel;

        public bool DidPrint { get; private set; }
        public int TotalPages { get { return _totalPages; } }

        public DocumentPrintDialog(string filePath)
        {
            _filePath = filePath ?? "";
            _ext = Path.GetExtension(_filePath).ToLowerInvariant();
            _isPdf = (_ext == ".pdf");

            PrepareDocumentPages();
            InitializeComponent();
            UpdatePageNavState();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
        }

        private void PrepareDocumentPages()
        {
            _textPages.Clear();
            _tablePages.Clear();

            if (_isPdf)
            {
                int cnt = DocumentThumbnailEngine.GetPdfPageCount(_filePath);
                _totalPages = Math.Max(1, cnt);
                return;
            }

            if (_ext == ".xls" || _ext == ".xlsx" || _ext == ".csv")
            {
                _isTable = true;
                List<List<string>> allRows = null;
                if (_ext == ".csv")
                    allRows = DocumentThumbnailEngine.ExtractCsvRows(_filePath, 1500, 12, out _tableSheetTitle);
                else if (_ext == ".xlsx" && HasZipHeader(_filePath))
                    allRows = DocumentThumbnailEngine.ExtractXlsxRows(_filePath, 1500, 12, out _tableSheetTitle);
                else
                    allRows = DocumentThumbnailEngine.ExtractOle2XlsRows(_filePath, 1500, 12, out _tableSheetTitle);

                if (allRows == null || allRows.Count == 0)
                {
                    _tablePages.Add(new List<List<string>>());
                }
                else
                {
                    const int rowsPerPage = 32;
                    for (int i = 0; i < allRows.Count; i += rowsPerPage)
                    {
                        int count = Math.Min(rowsPerPage, allRows.Count - i);
                        _tablePages.Add(allRows.GetRange(i, count));
                    }
                }
                _totalPages = Math.Max(1, _tablePages.Count);
                return;
            }

            // Word (.doc/.docx) or PowerPoint (.ppt/.pptx)
            string fullText = "";
            try
            {
                if (_ext == ".docx" && HasZipHeader(_filePath))
                    fullText = DocumentPreviewHost.ExtractDocxPlainText(_filePath);
                else if (_ext == ".pptx" && HasZipHeader(_filePath))
                    fullText = DocumentPreviewHost.ExtractPptxPlainText(_filePath);
                else if (_ext == ".doc" || _ext == ".docx")
                    fullText = DocumentThumbnailEngine.ExtractOle2DocFullText(_filePath);
            }
            catch { }

            if (string.IsNullOrWhiteSpace(fullText))
            {
                fullText = "（此文件格式無法直接展開純文字分頁預覽，建議點擊左側藍色「🏢 原生 Office / Acrobat 原版列印」保留完整圖文表格列印）";
            }

            // Wrap & paginate cleanly (~38 lines per A4 page, ~44 chars per line)
            List<string> wrapped = WrapLinesForPage(fullText, 46);
            const int linesPerPage = 36;
            for (int i = 0; i < wrapped.Count; i += linesPerPage)
            {
                int count = Math.Min(linesPerPage, wrapped.Count - i);
                _textPages.Add(wrapped.GetRange(i, count));
            }
            if (_textPages.Count == 0) _textPages.Add(new List<string> { Path.GetFileName(_filePath) });
            _totalPages = _textPages.Count;
        }

        private static bool HasZipHeader(string path)
        {
            try
            {
                byte[] b = new byte[4];
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Read(b, 0, 4) < 4) return false;
                }
                return b[0] == 0x50 && b[1] == 0x4B;
            }
            catch { return false; }
        }

        private static List<string> WrapLinesForPage(string fullText, int maxCharsPerLine)
        {
            List<string> res = new List<string>();
            string[] rawLines = (fullText ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (string raw in rawLines)
            {
                string line = raw ?? "";
                if (line.Length == 0) { res.Add(""); continue; }
                int idx = 0;
                while (idx < line.Length)
                {
                    int widthUnits = 0;
                    int take = 0;
                    while (idx + take < line.Length)
                    {
                        char ch = line[idx + take];
                        int u = (ch > 255) ? 2 : 1;
                        if (widthUnits + u > maxCharsPerLine * 2 && take > 0) break;
                        widthUnits += u;
                        take++;
                    }
                    res.Add(line.Substring(idx, take));
                    idx += take;
                }
            }
            return res;
        }

        private void InitializeComponent()
        {
            this.Text = "🖨️ 文件列印與多頁預覽工作室  —  " + Path.GetFileName(_filePath);
            this.Size = new Size(980, 720);
            this.MinimumSize = new Size(860, 620);
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.25f);

            // Left Settings Sidebar
            Panel leftPanel = new Panel
            {
                Dock = DockStyle.Left,
                Width = 340,
                BackColor = AppleTheme.BgHeader,
                Padding = new Padding(18)
            };
            leftPanel.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(p, leftPanel.Width - 1, 0, leftPanel.Width - 1, leftPanel.Height);
            };

            int y = 18;
            Label lblTitle = new Label
            {
                Text = "🖨️ 文件列印與預覽設定",
                Location = new Point(18, y),
                Size = new Size(304, 28),
                Font = new Font("Microsoft JhengHei UI", 12.5f, FontStyle.Bold),
                ForeColor = AppleTheme.TextPrimary
            };
            leftPanel.Controls.Add(lblTitle);
            y += 34;

            _lblFileBadge = new Label
            {
                Text = string.Format("📄 {0}\n總頁數：共 {1} 頁   ({2})",
                    Path.GetFileName(_filePath), _totalPages, _ext.ToUpperInvariant().TrimStart('.')),
                Location = new Point(18, y),
                Size = new Size(304, 44),
                ForeColor = AppleTheme.AccentBlue,
                Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold)
            };
            leftPanel.Controls.Add(_lblFileBadge);
            y += 52;

            Label lblP = new Label { Text = "選擇印表機：", Location = new Point(18, y), Size = new Size(200, 20), Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold) };
            leftPanel.Controls.Add(lblP);
            y += 22;

            _cbPrinters = new ComboBox { Location = new Point(18, y), Size = new Size(304, 26), DropDownStyle = ComboBoxStyle.DropDownList };
            string defPrinter = "";
            try { defPrinter = new PrinterSettings().PrinterName; } catch { }
            try
            {
                foreach (string pr in PrinterSettings.InstalledPrinters)
                {
                    int idx = _cbPrinters.Items.Add(pr);
                    if (string.Equals(pr, defPrinter, StringComparison.OrdinalIgnoreCase))
                        _cbPrinters.SelectedIndex = idx;
                }
            }
            catch { }
            if (_cbPrinters.SelectedIndex < 0 && _cbPrinters.Items.Count > 0) _cbPrinters.SelectedIndex = 0;
            leftPanel.Controls.Add(_cbPrinters);
            y += 40;

            Label lblRange = new Label { Text = "列印頁數範圍：", Location = new Point(18, y), Size = new Size(200, 20), Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold) };
            leftPanel.Controls.Add(lblRange);
            y += 24;

            _rbAllPages = new RadioButton { Text = string.Format("全部頁數 (1 – {0})", _totalPages), Location = new Point(20, y), Size = new Size(280, 24), Checked = true };
            leftPanel.Controls.Add(_rbAllPages);
            y += 26;

            _rbPageRange = new RadioButton { Text = "指定頁碼：", Location = new Point(20, y), Size = new Size(98, 24) };
            _txtPageRange = new TextBox { Location = new Point(122, y), Size = new Size(198, 24), Text = "1", Enabled = false };
            _rbPageRange.CheckedChanged += (s, e) => _txtPageRange.Enabled = _rbPageRange.Checked;
            leftPanel.Controls.Add(_rbPageRange);
            leftPanel.Controls.Add(_txtPageRange);
            y += 30;

            Label lblHintR = new Label { Text = "提示：可填寫如 1, 3-5", Location = new Point(122, y - 4), Size = new Size(198, 18), ForeColor = AppleTheme.TextSecondary, Font = new Font("Microsoft JhengHei UI", 7.75f) };
            leftPanel.Controls.Add(lblHintR);
            y += 24;

            Label lblOrient = new Label { Text = "紙張方向：", Location = new Point(18, y + 4), Size = new Size(88, 22), Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold) };
            _cbOrientation = new ComboBox { Location = new Point(110, y), Size = new Size(212, 26), DropDownStyle = ComboBoxStyle.DropDownList };
            _cbOrientation.Items.AddRange(new object[] { "直式列印 (Portrait)", "橫式列印 (Landscape · 寬表格推薦)" });
            _cbOrientation.SelectedIndex = _isTable ? 1 : 0;
            _cbOrientation.SelectedIndexChanged += (s, e) => _previewPanel.Invalidate();
            leftPanel.Controls.Add(lblOrient);
            leftPanel.Controls.Add(_cbOrientation);
            y += 38;

            Label lblCopies = new Label { Text = "列印份數：", Location = new Point(18, y + 3), Size = new Size(88, 22), Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold) };
            _numCopies = new NumericUpDown { Location = new Point(110, y), Size = new Size(80, 26), Minimum = 1, Maximum = 99, Value = 1 };
            leftPanel.Controls.Add(lblCopies);
            leftPanel.Controls.Add(_numCopies);
            y += 46;

            // Mode Note Card
            Label lblNote = new Label
            {
                Location = new Point(18, y),
                Size = new Size(304, 72),
                ForeColor = AppleTheme.TextSecondary,
                Font = new Font("Microsoft JhengHei UI", 8.25f),
                Text = _isPdf
                    ? "✨ PDF 採用 Windows 原生高解析渲染，右側預覽即為實際列印效果，可直接指定頁碼與份數印出！"
                    : "💡 兩種列印方式任您選：\n•「依預覽直接列印」免開 Word/Excel 直接印出\n•「原生原版列印」可保留複雜原版字型與表格框線"
            };
            leftPanel.Controls.Add(lblNote);
            y += 80;

            AppleButton btnPrintPreview = new AppleButton
            {
                Text = "🖨️  依預覽畫面直接列印",
                Location = new Point(18, y),
                Size = new Size(304, 42),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                CornerRadius = 10f,
                Font = new Font("Microsoft JhengHei UI", 9.75f, FontStyle.Bold)
            };
            btnPrintPreview.Click += BtnDirectPrint_Click;
            leftPanel.Controls.Add(btnPrintPreview);
            y += 50;

            AppleButton btnNativePrint = new AppleButton
            {
                Text = _isPdf ? "🏢  呼叫 Adobe 原版列印…" : "🏢  呼叫原生 Office 原版格式列印…",
                Location = new Point(18, y),
                Size = new Size(304, 38),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                CornerRadius = 10f,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold)
            };
            btnNativePrint.Click += BtnNativeShellPrint_Click;
            leftPanel.Controls.Add(btnNativePrint);
            y += 48;

            AppleButton btnCancel = new AppleButton
            {
                Text = "關閉",
                Location = new Point(18, y),
                Size = new Size(304, 34),
                CornerRadius = 9f
            };
            btnCancel.Click += (s, e) => this.Close();
            leftPanel.Controls.Add(btnCancel);

            // Right Live Multi-Page Print Preview Area
            Panel rightArea = new Panel { Dock = DockStyle.Fill, BackColor = AppleTheme.BgCanvas };
            Panel navBar = new Panel { Dock = DockStyle.Bottom, Height = 48, BackColor = AppleTheme.BgHeader };
            navBar.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(p, 0, 0, navBar.Width, 0);
            };

            _btnPrevPage = new AppleButton { Text = "◀ 上一頁", Size = new Size(92, 32), CornerRadius = 8f };
            _btnPrevPage.Click += (s, e) =>
            {
                if (_previewPageIndex > 0) { _previewPageIndex--; UpdatePageNavState(); _previewPanel.Invalidate(); }
            };
            _lblPageNav = new Label { Text = "第 1 / 1 頁", Size = new Size(140, 32), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Microsoft JhengHei UI", 9.25f, FontStyle.Bold) };
            _btnNextPage = new AppleButton { Text = "下一頁 ▶", Size = new Size(92, 32), CornerRadius = 8f };
            _btnNextPage.Click += (s, e) =>
            {
                if (_previewPageIndex < _totalPages - 1) { _previewPageIndex++; UpdatePageNavState(); _previewPanel.Invalidate(); }
            };

            navBar.Controls.Add(_btnPrevPage);
            navBar.Controls.Add(_lblPageNav);
            navBar.Controls.Add(_btnNextPage);
            navBar.Resize += (s, e) =>
            {
                int cx = navBar.ClientSize.Width / 2;
                _lblPageNav.Location = new Point(cx - 70, 8);
                _btnPrevPage.Location = new Point(_lblPageNav.Left - 98, 8);
                _btnNextPage.Location = new Point(_lblPageNav.Right + 6, 8);
            };

            _previewPanel = new DoubleBufferedPanel { Dock = DockStyle.Fill, BackColor = AppleTheme.BgCanvas };
            _previewPanel.Paint += PreviewPanel_Paint;
            _previewPanel.Resize += (s, e) => _previewPanel.Invalidate();

            rightArea.Controls.Add(_previewPanel);
            rightArea.Controls.Add(navBar);
            navBar.SendToBack();
            _previewPanel.BringToFront();

            this.Controls.Add(rightArea);
            this.Controls.Add(leftPanel);
            leftPanel.SendToBack();
            rightArea.BringToFront();
        }

        private void UpdatePageNavState()
        {
            if (_lblPageNav == null) return;
            _lblPageNav.Text = string.Format("第 {0} / {1} 頁", _previewPageIndex + 1, _totalPages);
            _btnPrevPage.Enabled = (_previewPageIndex > 0);
            _btnNextPage.Enabled = (_previewPageIndex < _totalPages - 1);
        }

        private void PreviewPanel_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(AppleTheme.BgCanvas);

            int cw = _previewPanel.ClientSize.Width;
            int ch = _previewPanel.ClientSize.Height;
            if (cw < 100 || ch < 100) return;

            bool landscape = (_cbOrientation != null && _cbOrientation.SelectedIndex == 1);
            float pageRatio = landscape ? (297f / 210f) : (210f / 297f);

            float maxW = cw - 56f;
            float maxH = ch - 44f;
            float drawW = maxW;
            float drawH = drawW / pageRatio;
            if (drawH > maxH)
            {
                drawH = maxH;
                drawW = drawH * pageRatio;
            }
            RectangleF pageRect = new RectangleF((cw - drawW) * 0.5f, (ch - drawH) * 0.5f, drawW, drawH);

            using (SolidBrush sh = new SolidBrush(Color.FromArgb(26, 15, 23, 42)))
                g.FillRectangle(sh, pageRect.X + 4, pageRect.Y + 6, pageRect.Width, pageRect.Height);
            g.FillRectangle(Brushes.White, pageRect);

            RenderDocumentPageToGraphics(g, pageRect, _previewPageIndex, true);

            using (Pen bp = new Pen(Color.FromArgb(203, 213, 225), 1.2f))
                g.DrawRectangle(bp, pageRect.X, pageRect.Y, pageRect.Width, pageRect.Height);
        }

        public void RenderDocumentPageToGraphics(Graphics g, RectangleF targetBounds, int pageIndex, bool isScreenPreview)
        {
            if (pageIndex < 0 || pageIndex >= _totalPages) return;

            if (_isPdf)
            {
                int renderW = isScreenPreview ? 800 : 1650;
                using (Bitmap pageBmp = DocumentThumbnailEngine.RenderPdfPageBitmap(_filePath, (uint)pageIndex, renderW, renderW, renderW, false))
                {
                    if (pageBmp != null)
                    {
                        float sc = Math.Min(targetBounds.Width / pageBmp.Width, targetBounds.Height / pageBmp.Height);
                        float dw = pageBmp.Width * sc;
                        float dh = pageBmp.Height * sc;
                        float dx = targetBounds.X + (targetBounds.Width - dw) * 0.5f;
                        float dy = targetBounds.Y + (targetBounds.Height - dh) * 0.5f;
                        g.DrawImage(pageBmp, dx, dy, dw, dh);
                        return;
                    }
                }
            }

            float margin = targetBounds.Width * 0.065f;
            RectangleF inner = new RectangleF(targetBounds.X + margin, targetBounds.Y + margin, targetBounds.Width - margin * 2f, targetBounds.Height - margin * 2f);

            if (_isTable && pageIndex < _tablePages.Count)
            {
                List<List<string>> rows = _tablePages[pageIndex];
                int maxCols = 0;
                foreach (List<string> r in rows) if (r != null && r.Count > maxCols) maxCols = r.Count;
                maxCols = Math.Max(1, Math.Min(maxCols, 10));

                float titleH = inner.Height * 0.055f;
                using (Font titleF = new Font("Microsoft JhengHei UI", Math.Max(7.5f, inner.Width * 0.022f), FontStyle.Bold))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(21, 128, 61)))
                    g.DrawString(string.Format("{0}  {1}  (第 {2}/{3} 頁)", Path.GetFileName(_filePath), string.IsNullOrEmpty(_tableSheetTitle) ? "" : "— " + _tableSheetTitle, pageIndex + 1, _totalPages), titleF, tb, inner.X, inner.Y);

                float gridTop = inner.Y + titleH;
                float gridH = inner.Height - titleH;
                int rowSlots = Math.Max(10, rows.Count);
                float cellH = gridH / rowSlots;
                float colW = inner.Width / maxCols;

                using (Pen gridP = new Pen(Color.FromArgb(203, 213, 225), isScreenPreview ? 0.8f : 1f))
                using (Font cellF = new Font("Microsoft JhengHei UI", Math.Max(5.8f, Math.Min(9.5f, cellH * 0.45f))))
                using (Font hdrF = new Font("Microsoft JhengHei UI", Math.Max(5.8f, Math.Min(9.5f, cellH * 0.45f)), FontStyle.Bold))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    for (int r = 0; r < rows.Count; r++)
                    {
                        float ry = gridTop + r * cellH;
                        if (r == 0 && pageIndex == 0)
                        {
                            using (SolidBrush hb = new SolidBrush(Color.FromArgb(241, 245, 249)))
                                g.FillRectangle(hb, inner.X, ry, inner.Width, cellH);
                        }
                        for (int c = 0; c < maxCols; c++)
                        {
                            float cx = inner.X + c * colW;
                            string v = (rows[r] != null && c < rows[r].Count) ? (rows[r][c] ?? "") : "";
                            g.DrawRectangle(gridP, cx, ry, colW, cellH);
                            if (v.Length > 0)
                                g.DrawString(v, (r == 0 && pageIndex == 0) ? hdrF : cellF, Brushes.Black, new RectangleF(cx + 2f, ry, colW - 4f, cellH), sf);
                        }
                    }
                }
                return;
            }

            if (pageIndex < _textPages.Count)
            {
                List<string> lines = _textPages[pageIndex];
                float headerH = inner.Height * 0.045f;
                using (Font hf = new Font("Microsoft JhengHei UI", Math.Max(6.8f, inner.Width * 0.017f), FontStyle.Bold))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(100, 116, 139)))
                    g.DrawString(string.Format("{0}   —   第 {1} / {2} 頁", Path.GetFileName(_filePath), pageIndex + 1, _totalPages), hf, hb, inner.X, inner.Y);

                float textTop = inner.Y + headerH;
                float lineH = (inner.Height - headerH) / 37f;
                float fontSz = Math.Max(6.5f, Math.Min(11.5f, lineH * 0.62f));
                using (Font bf = new Font("Microsoft JhengHei UI", fontSz))
                using (StringFormat lsf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                {
                    for (int i = 0; i < lines.Count; i++)
                    {
                        g.DrawString(lines[i], bf, Brushes.Black, new RectangleF(inner.X, textTop + i * lineH, inner.Width, lineH), lsf);
                    }
                }
            }
        }

        public static List<int> ParsePageRangeIndices(string spec, int totalPages)
        {
            List<int> pages = new List<int>();
            if (string.IsNullOrWhiteSpace(spec))
            {
                for (int i = 0; i < totalPages; i++) pages.Add(i);
                return pages;
            }
            string[] tokens = spec.Split(new char[] { ',', '、', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string tok in tokens)
            {
                int dash = tok.IndexOf('-');
                if (dash > 0)
                {
                    int a, b;
                    if (int.TryParse(tok.Substring(0, dash), out a) && int.TryParse(tok.Substring(dash + 1), out b))
                    {
                        int lo = Math.Max(1, Math.Min(a, b));
                        int hi = Math.Min(totalPages, Math.Max(a, b));
                        for (int p = lo; p <= hi; p++)
                            if (!pages.Contains(p - 1)) pages.Add(p - 1);
                    }
                }
                else
                {
                    int single;
                    if (int.TryParse(tok, out single) && single >= 1 && single <= totalPages && !pages.Contains(single - 1))
                        pages.Add(single - 1);
                }
            }
            if (pages.Count == 0)
            {
                for (int i = 0; i < totalPages; i++) pages.Add(i);
            }
            return pages;
        }

        private void BtnDirectPrint_Click(object sender, EventArgs e)
        {
            if (_cbPrinters.Items.Count == 0)
            {
                MessageBox.Show(this, "找不到可用的印表機，請確認 Windows 已安裝印表機（或 Microsoft Print to PDF）。", "列印", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            List<int> pageIndices = _rbAllPages.Checked
                ? ParsePageRangeIndices(null, _totalPages)
                : ParsePageRangeIndices(_txtPageRange.Text, _totalPages);

            bool landscape = (_cbOrientation.SelectedIndex == 1);
            int curPos = 0;

            PrintDocument pd = new PrintDocument();
            pd.DocumentName = Path.GetFileName(_filePath);
            pd.PrinterSettings.PrinterName = _cbPrinters.SelectedItem.ToString();
            pd.PrinterSettings.Copies = (short)_numCopies.Value;
            pd.DefaultPageSettings.Landscape = landscape;

            pd.PrintPage += (s, ev) =>
            {
                if (curPos < pageIndices.Count)
                {
                    int targetPageIdx = pageIndices[curPos++];
                    RectangleF bounds = _isPdf ? (RectangleF)ev.PageBounds : (RectangleF)ev.MarginBounds;
                    RenderDocumentPageToGraphics(ev.Graphics, bounds, targetPageIdx, false);
                }
                ev.HasMorePages = (curPos < pageIndices.Count);
            };

            Cursor old = this.Cursor;
            this.Cursor = Cursors.WaitCursor;
            try
            {
                pd.Print();
                DidPrint = true;
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "列印失敗：" + ex.Message, "LightView 文件列印", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                this.Cursor = old;
                pd.Dispose();
            }
        }

        private void BtnNativeShellPrint_Click(object sender, EventArgs e)
        {
            if (!File.Exists(_filePath)) return;
            string printerName = (_cbPrinters.SelectedItem != null) ? _cbPrinters.SelectedItem.ToString() : "";

            try
            {
                ProcessStartInfo psi;
                if (!string.IsNullOrEmpty(printerName))
                {
                    psi = new ProcessStartInfo
                    {
                        FileName = _filePath,
                        Verb = "printto",
                        Arguments = "\"" + printerName + "\"",
                        UseShellExecute = true,
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                }
                else
                {
                    psi = new ProcessStartInfo
                    {
                        FileName = _filePath,
                        Verb = "print",
                        UseShellExecute = true,
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                }

                Process.Start(psi);
                DidPrint = true;
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            catch
            {
                // Fallback to standard 'print' verb if 'printto' isn't supported by an app
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = _filePath,
                        Verb = "print",
                        UseShellExecute = true
                    });
                    DidPrint = true;
                    this.DialogResult = DialogResult.OK;
                    this.Close();
                }
                catch (Exception ex2)
                {
                    MessageBox.Show(this, "無法呼叫原生程式列印：" + ex2.Message + "\n\n建議改用上方綠色的「🖨️ 依預覽畫面直接列印」。", "LightView 文件列印", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
    }
}
