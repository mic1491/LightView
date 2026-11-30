using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Packaging;
using System.Text;
using System.Threading;
using System.Xml;
using Windows.Data.Pdf;
using Windows.Foundation;
using Windows.Storage;
using Windows.Storage.Streams;

namespace LightView
{
    // Real Content Document Thumbnail & Offline Extraction Engine:
    // - PDF: True Visual Page-1 Rasterizer via native Windows 10/11 WinRT Windows.Data.Pdf
    // - Word (.docx / .doc): Embedded thumbnail OR genuine miniature A4 page rendering real paragraphs & headings
    // - Excel (.xlsx / .xls / .csv): Real miniature spreadsheet grid rendering actual sheet name & cell values
    // - PowerPoint (.pptx / .ppt): Embedded Slide-1 image (/docProps/thumbnail.*) OR miniature 16:9 Slide-1 text card
    public static class DocumentThumbnailEngine
    {
        public static Bitmap RenderDocumentThumbnail(string filePath, int tw, int th)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                return null;

            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            try
            {
                // 1. PDF -> Real Page-1 visual render via Windows.Data.Pdf
                if (ext == ".pdf")
                {
                    Bitmap pdfThumb = RenderPdfPage1Thumbnail(filePath, tw, th);
                    if (pdfThumb != null) return pdfThumb;
                }

                bool isZip = HasMagic(filePath, 0x50, 0x4B, 0x03, 0x04);
                bool isOle2 = HasMagic(filePath, 0xD0, 0xCF, 0x11, 0xE0);

                // 2. OpenXML / ZIP package thumbnail (common in .pptx and some .docx/.xlsx)
                if (isZip)
                {
                    Bitmap pkgThumb = TryExtractOpenXmlPackageThumbnail(filePath, tw, th);
                    if (pkgThumb != null) return pkgThumb;
                }

                // 3. Real Spreadsheet Mini-Grid (.xlsx / .xls / .csv)
                if (ext == ".xlsx" || ext == ".xls" || ext == ".csv")
                {
                    string sheetTitle;
                    List<List<string>> rows = null;
                    if (ext == ".csv")
                        rows = ExtractCsvRows(filePath, 14, 6, out sheetTitle);
                    else if (isZip)
                        rows = ExtractXlsxRows(filePath, 14, 6, out sheetTitle);
                    else if (isOle2)
                        rows = ExtractOle2XlsRows(filePath, 14, 6, out sheetTitle);
                    else
                        sheetTitle = Path.GetFileName(filePath);

                    if (rows != null && rows.Count > 0)
                        return RenderMiniSpreadsheetCard(filePath, sheetTitle, rows, tw, th);
                }

                // 4. Real Word Mini-Page (.docx / .doc — handles .doc renamed to .docx too!)
                if (ext == ".docx" || ext == ".doc")
                {
                    List<string> lines = null;
                    if (isZip)
                        lines = ExtractDocxLines(filePath, 18);
                    else if (isOle2)
                        lines = ExtractOle2DocLines(filePath, 18);

                    if (lines != null && lines.Count > 0)
                        return RenderMiniDocumentPageCard(filePath, lines, "WORD", Color.FromArgb(37, 99, 235), Color.FromArgb(29, 78, 216), tw, th);
                }

                // 5. PowerPoint Slide-1 Mini-Card (.pptx / .ppt without embedded thumbnail)
                if (ext == ".pptx" || ext == ".ppt")
                {
                    List<string> slideLines = null;
                    if (isZip)
                        slideLines = ExtractPptxFirstSlideLines(filePath, 10);
                    else if (isOle2)
                        slideLines = ExtractPrintableFallbackLines(filePath, 10);

                    if (slideLines != null && slideLines.Count > 0)
                        return RenderMiniDocumentPageCard(filePath, slideLines, "PPT", Color.FromArgb(249, 115, 22), Color.FromArgb(234, 88, 12), tw, th);
                }
            }
            catch { }

            return null;
        }

        private static bool HasMagic(string path, byte b0, byte b1, byte b2, byte b3)
        {
            try
            {
                byte[] buf = new byte[4];
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Read(buf, 0, 4) < 4) return false;
                }
                return buf[0] == b0 && buf[1] == b1 && buf[2] == b2 && buf[3] == b3;
            }
            catch { return false; }
        }

        #region Native Windows 10/11 WinRT PDF Renderer

        public static int GetPdfPageCount(string pdfPath)
        {
            try
            {
                StorageFile file = AwaitWinRtOp(StorageFile.GetFileFromPathAsync(pdfPath), 8000);
                if (file == null) return 0;
                PdfDocument pdf = AwaitWinRtOp(PdfDocument.LoadFromFileAsync(file), 8000);
                return (pdf != null) ? (int)pdf.PageCount : 0;
            }
            catch { return 0; }
        }

        public static Bitmap RenderPdfPage1Thumbnail(string pdfPath, int tw, int th)
        {
            return RenderPdfPageBitmap(pdfPath, 0, Math.Max(tw, th) * 2, tw, th, true);
        }

        public static Bitmap RenderPdfPageBitmap(string pdfPath, uint pageIndex, int renderWidthPx, int cardW, int cardH, bool frameAsCard)
        {
            try
            {
                using (Bitmap rawPage = RenderPdfPageRawViaWinRt(pdfPath, pageIndex, (uint)Math.Max(180, renderWidthPx)))
                {
                    if (rawPage == null) return null;
                    if (!frameAsCard) return new Bitmap(rawPage);

                    Bitmap card = new Bitmap(cardW, cardH, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(card))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.Clear(Color.FromArgb(245, 247, 250));

                        float pad = Math.Max(4f, cardW * 0.045f);
                        float sc = Math.Min((cardW - pad * 2f) / rawPage.Width, (cardH - pad * 2f) / rawPage.Height);
                        float dw = rawPage.Width * sc;
                        float dh = rawPage.Height * sc;
                        float dx = (cardW - dw) * 0.5f;
                        float dy = (cardH - dh) * 0.5f;

                        using (SolidBrush sh = new SolidBrush(Color.FromArgb(28, 15, 23, 42)))
                            g.FillRectangle(sh, dx + 2f, dy + 3f, dw, dh);
                        g.FillRectangle(Brushes.White, dx, dy, dw, dh);
                        g.DrawImage(rawPage, dx, dy, dw, dh);
                        using (Pen bp = new Pen(Color.FromArgb(203, 213, 225), 1f))
                            g.DrawRectangle(bp, dx, dy, dw, dh);

                        DrawCornerTag(g, cardW, cardH, "PDF", Color.FromArgb(220, 38, 38));
                    }
                    return card;
                }
            }
            catch
            {
                return null;
            }
        }

        private static Bitmap RenderPdfPageRawViaWinRt(string pdfPath, uint pageIndex, uint targetWidthPx)
        {
            StorageFile file = AwaitWinRtOp(StorageFile.GetFileFromPathAsync(pdfPath), 8000);
            if (file == null) return null;

            PdfDocument pdf = AwaitWinRtOp(PdfDocument.LoadFromFileAsync(file), 8000);
            if (pdf == null || pdf.PageCount == 0 || pageIndex >= pdf.PageCount) return null;

            using (PdfPage page = pdf.GetPage(pageIndex))
            using (InMemoryRandomAccessStream ras = new InMemoryRandomAccessStream())
            {
                PdfPageRenderOptions opts = new PdfPageRenderOptions
                {
                    DestinationWidth = targetWidthPx
                };
                AwaitWinRtAction(page.RenderToStreamAsync(ras, opts), 8000);
                uint len = (uint)ras.Size;
                if (len == 0) return null;
                byte[] imgBytes = new byte[len];
                using (DataReader reader = new DataReader(ras.GetInputStreamAt(0)))
                {
                    AwaitWinRtOp(reader.LoadAsync(len), 8000);
                    reader.ReadBytes(imgBytes);
                }
                using (MemoryStream netStream = new MemoryStream(imgBytes))
                using (Image img = Image.FromStream(netStream, false, false))
                {
                    return new Bitmap(img);
                }
            }
        }

        private static T AwaitWinRtOp<T>(IAsyncOperation<T> op, int timeoutMs)
        {
            using (ManualResetEvent ev = new ManualResetEvent(false))
            {
                Exception err = null;
                T result = default(T);
                op.Completed = (asyncInfo, status) =>
                {
                    try
                    {
                        if (status == AsyncStatus.Completed) result = asyncInfo.GetResults();
                        else err = asyncInfo.ErrorCode;
                    }
                    catch (Exception ex) { err = ex; }
                    finally { ev.Set(); }
                };
                if (!ev.WaitOne(timeoutMs)) return default(T);
                if (err != null) throw err;
                return result;
            }
        }

        private static void AwaitWinRtAction(IAsyncAction act, int timeoutMs)
        {
            using (ManualResetEvent ev = new ManualResetEvent(false))
            {
                Exception err = null;
                act.Completed = (asyncInfo, status) =>
                {
                    try
                    {
                        if (status != AsyncStatus.Completed) err = asyncInfo.ErrorCode;
                    }
                    catch (Exception ex) { err = ex; }
                    finally { ev.Set(); }
                };
                if (!ev.WaitOne(timeoutMs)) throw new TimeoutException("WinRT PDF render timeout");
                if (err != null) throw err;
            }
        }

        #endregion

        #region OpenXML Package Thumbnail & Visual Mini-Page / Mini-Spreadsheet Renderers

        private static Bitmap TryExtractOpenXmlPackageThumbnail(string path, int tw, int th)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Package pkg = Package.Open(fs, FileMode.Open, FileAccess.Read))
                {
                    foreach (PackagePart part in pkg.GetParts())
                    {
                        string u = part.Uri.ToString().ToLowerInvariant();
                        if (u.Contains("/docprops/thumbnail") && (u.EndsWith(".jpeg") || u.EndsWith(".jpg") || u.EndsWith(".png") || u.EndsWith(".bmp")))
                        {
                            using (Stream ps = part.GetStream(FileMode.Open, FileAccess.Read))
                            using (Image img = Image.FromStream(ps, false, false))
                            {
                                string tag; Color c1, c2;
                                GetBadgeMeta(path, out tag, out c1, out c2);
                                Bitmap card = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
                                using (Graphics g = Graphics.FromImage(card))
                                {
                                    g.SmoothingMode = SmoothingMode.AntiAlias;
                                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                    g.Clear(Color.FromArgb(245, 247, 250));
                                    float sc = Math.Min((float)(tw - 8) / img.Width, (float)(th - 8) / img.Height);
                                    float dw = img.Width * sc;
                                    float dh = img.Height * sc;
                                    float dx = (tw - dw) * 0.5f;
                                    float dy = (th - dh) * 0.5f;
                                    g.DrawImage(img, dx, dy, dw, dh);
                                    using (Pen bp = new Pen(Color.FromArgb(203, 213, 225), 1f))
                                        g.DrawRectangle(bp, dx, dy, dw, dh);
                                    DrawCornerTag(g, tw, th, tag, c2);
                                }
                                return card;
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static Bitmap RenderMiniDocumentPageCard(string path, List<string> lines, string tag, Color headerTop, Color headerBot, int tw, int th)
        {
            Bitmap bmp = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(Color.FromArgb(243, 246, 250));

                float padX = Math.Max(8f, tw * 0.08f);
                float padY = Math.Max(5f, th * 0.04f);
                RectangleF paper = new RectangleF(padX, padY, tw - padX * 2f, th - padY * 2f);

                using (SolidBrush sh = new SolidBrush(Color.FromArgb(24, 15, 23, 42)))
                    g.FillRectangle(sh, paper.X + 2f, paper.Y + 3f, paper.Width, paper.Height);
                g.FillRectangle(Brushes.White, paper);

                float barH = Math.Max(14f, paper.Height * 0.12f);
                using (LinearGradientBrush hb = new LinearGradientBrush(new RectangleF(paper.X, paper.Y, paper.Width, barH), headerTop, headerBot, LinearGradientMode.Horizontal))
                    g.FillRectangle(hb, paper.X, paper.Y, paper.Width, barH);

                using (Font hdrF = new Font("Microsoft JhengHei UI", Math.Max(6.5f, tw * 0.042f), FontStyle.Bold))
                using (StringFormat hsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString(Path.GetFileNameWithoutExtension(path), hdrF, Brushes.White,
                        new RectangleF(paper.X + 5f, paper.Y, paper.Width - 10f, barH), hsf);
                }

                float curY = paper.Y + barH + 5f;
                float titleSize = Math.Max(7.0f, tw * 0.048f);
                float bodySize = Math.Max(5.8f, tw * 0.038f);
                using (Font titleF = new Font("Microsoft JhengHei UI", titleSize, FontStyle.Bold))
                using (Font bodyF = new Font("Microsoft JhengHei UI", bodySize, FontStyle.Regular))
                using (SolidBrush bTitle = new SolidBrush(Color.FromArgb(15, 23, 42)))
                using (SolidBrush bBody = new SolidBrush(Color.FromArgb(51, 65, 85)))
                using (StringFormat lsf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    bool firstLine = true;
                    foreach (string rawLine in lines)
                    {
                        string ln = (rawLine ?? "").Trim();
                        if (string.IsNullOrEmpty(ln)) continue;
                        Font useF = firstLine ? titleF : bodyF;
                        Brush useB = firstLine ? bTitle : bBody;
                        float rowH = firstLine ? titleSize + 5f : bodySize + 4.2f;
                        if (curY + rowH > paper.Bottom - 4f) break;

                        g.DrawString(ln, useF, useB, new RectangleF(paper.X + 6f, curY, paper.Width - 12f, rowH), lsf);
                        curY += rowH + (firstLine ? 2f : 0f);
                        firstLine = false;
                    }
                }

                using (Pen bp = new Pen(Color.FromArgb(203, 213, 225), 1f))
                    g.DrawRectangle(bp, paper.X, paper.Y, paper.Width, paper.Height);

                DrawCornerTag(g, tw, th, tag, headerBot);
            }
            return bmp;
        }

        private static Bitmap RenderMiniSpreadsheetCard(string path, string sheetTitle, List<List<string>> rows, int tw, int th)
        {
            Bitmap bmp = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(Color.White);

                float barH = Math.Max(18f, th * 0.13f);
                using (LinearGradientBrush hb = new LinearGradientBrush(new RectangleF(0, 0, tw, barH), Color.FromArgb(22, 163, 74), Color.FromArgb(21, 128, 61), LinearGradientMode.Horizontal))
                    g.FillRectangle(hb, 0, 0, tw, barH);

                using (Font hdrF = new Font("Microsoft JhengHei UI", Math.Max(6.5f, tw * 0.044f), FontStyle.Bold))
                using (StringFormat hsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    string title = string.IsNullOrEmpty(sheetTitle) ? Path.GetFileNameWithoutExtension(path) : sheetTitle;
                    g.DrawString("📊 " + title, hdrF, Brushes.White, new RectangleF(5f, 0, tw - 10f, barH), hsf);
                }

                int cols = 4;
                float rowNumW = Math.Max(14f, tw * 0.09f);
                float colW = (tw - rowNumW - 2f) / cols;
                float hdrRowH = Math.Max(13f, th * 0.085f);
                float cellH = Math.Max(13f, th * 0.092f);

                // Column header strip (A, B, C, D)
                using (SolidBrush hdrBg = new SolidBrush(Color.FromArgb(241, 245, 249)))
                using (SolidBrush hdrFg = new SolidBrush(Color.FromArgb(71, 85, 105)))
                using (SolidBrush cellFg = new SolidBrush(Color.FromArgb(30, 41, 59)))
                using (Pen gridP = new Pen(Color.FromArgb(226, 232, 240), 1f))
                using (Font gridF = new Font("Microsoft JhengHei UI", Math.Max(5.8f, tw * 0.036f), FontStyle.Regular))
                using (Font gridBoldF = new Font("Microsoft JhengHei UI", Math.Max(5.8f, tw * 0.036f), FontStyle.Bold))
                using (StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                using (StringFormat lsf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    float y = barH;
                    g.FillRectangle(hdrBg, 0, y, tw, hdrRowH);
                    g.DrawLine(gridP, rowNumW, y, rowNumW, th);
                    for (int c = 0; c < cols; c++)
                    {
                        float cx = rowNumW + c * colW;
                        g.DrawLine(gridP, cx, y, cx, th);
                        g.DrawString(((char)('A' + c)).ToString(), gridBoldF, hdrFg, new RectangleF(cx, y, colW, hdrRowH), csf);
                    }
                    g.DrawLine(gridP, 0, y + hdrRowH, tw, y + hdrRowH);
                    y += hdrRowH;

                    int maxVisRows = Math.Min(rows.Count, 12);
                    for (int r = 0; r < maxVisRows && y + cellH <= th - 2f; r++)
                    {
                        g.FillRectangle(hdrBg, 0, y, rowNumW, cellH);
                        g.DrawString((r + 1).ToString(), gridF, hdrFg, new RectangleF(0, y, rowNumW, cellH), csf);

                        List<string> rowVals = rows[r];
                        for (int c = 0; c < cols; c++)
                        {
                            string val = (rowVals != null && c < rowVals.Count) ? (rowVals[c] ?? "") : "";
                            if (val.Length > 0)
                            {
                                float cx = rowNumW + c * colW;
                                g.DrawString(val, (r == 0) ? gridBoldF : gridF, cellFg, new RectangleF(cx + 2f, y, colW - 3f, cellH), lsf);
                            }
                        }
                        g.DrawLine(gridP, 0, y + cellH, tw, y + cellH);
                        y += cellH;
                    }
                }

                using (Pen bp = new Pen(Color.FromArgb(203, 213, 225), 1f))
                    g.DrawRectangle(bp, 0, 0, tw - 1, th - 1);

                string tag = (Path.GetExtension(path).ToLowerInvariant() == ".csv") ? "CSV" : "EXCEL";
                DrawCornerTag(g, tw, th, tag, Color.FromArgb(21, 128, 61));
            }
            return bmp;
        }

        private static void DrawCornerTag(Graphics g, int w, int h, string tag, Color bgCol)
        {
            float bh = Math.Max(16f, h * 0.145f);
            float bw = Math.Max(34f, w * 0.30f);
            RectangleF rect = new RectangleF(w - bw - 4f, h - bh - 4f, bw, bh);
            using (GraphicsPath gp = AppleTheme.CreateRoundedRect(rect, 5f))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(235, bgCol)))
            using (Font f = new Font("Segoe UI", Math.Max(6.8f, bh * 0.48f), FontStyle.Bold))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.FillPath(bg, gp);
                g.DrawString(tag, f, Brushes.White, rect, sf);
            }
        }

        private static void GetBadgeMeta(string path, out string tag, out Color c1, out Color c2)
        {
            string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            if (ext == ".pdf") { tag = "PDF"; c1 = Color.FromArgb(244, 63, 94); c2 = Color.FromArgb(220, 38, 38); }
            else if (ext == ".doc" || ext == ".docx") { tag = "WORD"; c1 = Color.FromArgb(37, 99, 235); c2 = Color.FromArgb(29, 78, 216); }
            else if (ext == ".xls" || ext == ".xlsx") { tag = "EXCEL"; c1 = Color.FromArgb(22, 163, 74); c2 = Color.FromArgb(21, 128, 61); }
            else if (ext == ".csv") { tag = "CSV"; c1 = Color.FromArgb(16, 185, 129); c2 = Color.FromArgb(5, 150, 105); }
            else if (ext == ".ppt" || ext == ".pptx") { tag = "PPT"; c1 = Color.FromArgb(249, 115, 22); c2 = Color.FromArgb(234, 88, 12); }
            else { tag = "DOC"; c1 = Color.FromArgb(100, 116, 139); c2 = Color.FromArgb(71, 85, 105); }
        }

        #endregion

        #region Fast OpenXML Content Extractors (.docx, .xlsx, .pptx, .csv)

        public static List<string> ExtractDocxLines(string docxPath, int maxLines)
        {
            List<string> lines = new List<string>();
            using (FileStream fs = new FileStream(docxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (Package pkg = Package.Open(fs, FileMode.Open, FileAccess.Read))
            {
                Uri docUri = new Uri("/word/document.xml", UriKind.Relative);
                if (!pkg.PartExists(docUri)) return lines;
                XmlDocument xml = new XmlDocument();
                using (Stream ps = pkg.GetPart(docUri).GetStream(FileMode.Open, FileAccess.Read))
                    xml.Load(ps);

                XmlNamespaceManager nsmgr = new XmlNamespaceManager(xml.NameTable);
                nsmgr.AddNamespace("w", "http://schemas.openxmlformats.org/wordprocessingml/2006/main");

                XmlNodeList paragraphs = xml.SelectNodes("//w:p", nsmgr);
                if (paragraphs != null)
                {
                    foreach (XmlNode p in paragraphs)
                    {
                        StringBuilder line = new StringBuilder();
                        XmlNodeList texts = p.SelectNodes(".//w:t", nsmgr);
                        if (texts != null) foreach (XmlNode t in texts) line.Append(t.InnerText);
                        string trimmed = line.ToString().Trim();
                        if (!string.IsNullOrEmpty(trimmed))
                        {
                            lines.Add(trimmed);
                            if (lines.Count >= maxLines) break;
                        }
                    }
                }
            }
            return lines;
        }

        private static List<string> ExtractPptxFirstSlideLines(string pptxPath, int maxLines)
        {
            List<string> lines = new List<string>();
            using (FileStream fs = new FileStream(pptxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (Package pkg = Package.Open(fs, FileMode.Open, FileAccess.Read))
            {
                Uri s1 = new Uri("/ppt/slides/slide1.xml", UriKind.Relative);
                if (!pkg.PartExists(s1)) return lines;
                XmlDocument xml = new XmlDocument();
                using (Stream ps = pkg.GetPart(s1).GetStream(FileMode.Open, FileAccess.Read))
                    xml.Load(ps);

                XmlNamespaceManager nsmgr = new XmlNamespaceManager(xml.NameTable);
                nsmgr.AddNamespace("a", "http://schemas.openxmlformats.org/drawingml/2006/main");
                XmlNodeList paragraphs = xml.SelectNodes("//a:p", nsmgr);
                if (paragraphs != null)
                {
                    foreach (XmlNode p in paragraphs)
                    {
                        StringBuilder sb = new StringBuilder();
                        XmlNodeList ts = p.SelectNodes(".//a:t", nsmgr);
                        if (ts != null) foreach (XmlNode t in ts) sb.Append(t.InnerText);
                        string trimmed = sb.ToString().Trim();
                        if (!string.IsNullOrEmpty(trimmed))
                        {
                            lines.Add(trimmed);
                            if (lines.Count >= maxLines) break;
                        }
                    }
                }
            }
            return lines;
        }

        public static List<List<string>> ExtractXlsxRows(string xlsxPath, int maxRows, int maxCols, out string sheetTitle)
        {
            sheetTitle = "";
            List<List<string>> result = new List<List<string>>();
            using (FileStream fs = new FileStream(xlsxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (Package pkg = Package.Open(fs, FileMode.Open, FileAccess.Read))
            {
                // Sheet name
                Uri wbUri = new Uri("/xl/workbook.xml", UriKind.Relative);
                if (pkg.PartExists(wbUri))
                {
                    XmlDocument wb = new XmlDocument();
                    using (Stream s = pkg.GetPart(wbUri).GetStream(FileMode.Open, FileAccess.Read)) wb.Load(s);
                    XmlNamespaceManager wns = new XmlNamespaceManager(wb.NameTable);
                    wns.AddNamespace("x", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
                    XmlNode firstSheet = wb.SelectSingleNode("//x:sheets/x:sheet", wns);
                    if (firstSheet != null && firstSheet.Attributes != null && firstSheet.Attributes["name"] != null)
                        sheetTitle = firstSheet.Attributes["name"].Value;
                }

                // Shared strings
                List<string> sharedStrings = new List<string>();
                Uri ssUri = new Uri("/xl/sharedStrings.xml", UriKind.Relative);
                if (pkg.PartExists(ssUri))
                {
                    XmlDocument ssXml = new XmlDocument();
                    using (Stream s = pkg.GetPart(ssUri).GetStream(FileMode.Open, FileAccess.Read)) ssXml.Load(s);
                    XmlNamespaceManager ns = new XmlNamespaceManager(ssXml.NameTable);
                    ns.AddNamespace("x", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");
                    XmlNodeList sis = ssXml.SelectNodes("//x:si", ns);
                    if (sis != null)
                    {
                        foreach (XmlNode si in sis)
                        {
                            StringBuilder sb = new StringBuilder();
                            XmlNodeList ts = si.SelectNodes(".//x:t", ns);
                            if (ts != null) foreach (XmlNode t in ts) sb.Append(t.InnerText);
                            sharedStrings.Add(sb.ToString());
                        }
                    }
                }

                // First worksheet
                PackagePart sheetPart = null;
                Uri s1Uri = new Uri("/xl/worksheets/sheet1.xml", UriKind.Relative);
                if (pkg.PartExists(s1Uri)) sheetPart = pkg.GetPart(s1Uri);
                else
                {
                    foreach (PackagePart p in pkg.GetParts())
                    {
                        if (p.Uri.ToString().ToLowerInvariant().StartsWith("/xl/worksheets/sheet"))
                        {
                            sheetPart = p;
                            break;
                        }
                    }
                }
                if (sheetPart == null) return result;

                XmlDocument sx = new XmlDocument();
                using (Stream s = sheetPart.GetStream(FileMode.Open, FileAccess.Read)) sx.Load(s);
                XmlNamespaceManager sns = new XmlNamespaceManager(sx.NameTable);
                sns.AddNamespace("x", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");

                XmlNodeList rowNodes = sx.SelectNodes("//x:sheetData/x:row", sns);
                if (rowNodes != null)
                {
                    foreach (XmlNode rn in rowNodes)
                    {
                        if (result.Count >= maxRows) break;
                        List<string> row = new List<string>(new string[maxCols]);
                        int autoCol = 0;
                        XmlNodeList cells = rn.SelectNodes("x:c", sns);
                        if (cells != null)
                        {
                            foreach (XmlNode cn in cells)
                            {
                                string rAttr = (cn.Attributes != null && cn.Attributes["r"] != null) ? cn.Attributes["r"].Value : "";
                                int cIdx = string.IsNullOrEmpty(rAttr) ? autoCol : ParseExcelColIdx(rAttr);
                                autoCol = cIdx + 1;
                                if (cIdx < 0 || cIdx >= maxCols) continue;

                                string tAttr = (cn.Attributes != null && cn.Attributes["t"] != null) ? cn.Attributes["t"].Value : "";
                                string val = "";
                                if (tAttr == "inlineStr")
                                {
                                    XmlNode isNode = cn.SelectSingleNode("x:is", sns);
                                    if (isNode != null) val = isNode.InnerText;
                                }
                                else
                                {
                                    XmlNode vNode = cn.SelectSingleNode("x:v", sns);
                                    if (vNode != null)
                                    {
                                        val = vNode.InnerText;
                                        int ssIdx;
                                        if (tAttr == "s" && int.TryParse(val, out ssIdx) && ssIdx >= 0 && ssIdx < sharedStrings.Count)
                                            val = sharedStrings[ssIdx];
                                    }
                                }
                                row[cIdx] = val;
                            }
                        }
                        result.Add(row);
                    }
                }
            }
            return result;
        }

        public static List<List<string>> ExtractCsvRows(string csvPath, int maxRows, int maxCols, out string sheetTitle)
        {
            sheetTitle = Path.GetFileName(csvPath);
            List<List<string>> result = new List<List<string>>();
            using (StreamReader sr = new StreamReader(new FileStream(csvPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), Encoding.UTF8, true))
            {
                string line;
                while ((line = sr.ReadLine()) != null && result.Count < maxRows)
                {
                    string[] parts = line.Split(',');
                    List<string> row = new List<string>();
                    for (int c = 0; c < maxCols; c++)
                        row.Add(c < parts.Length ? parts[c].Trim().Trim('"') : "");
                    result.Add(row);
                }
            }
            return result;
        }

        private static int ParseExcelColIdx(string cellRef)
        {
            int col = 0;
            foreach (char ch in cellRef)
            {
                if (char.IsLetter(ch)) col = col * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
                else break;
            }
            return Math.Max(0, col - 1);
        }

        #endregion

        #region Zero-Dependency Pure-C# OLE2 (.doc / .xls) Compound Binary Parser!

        private class Ole2StreamEntry
        {
            public string Name;
            public int StartSector;
            public long Size;
            public byte Type;
        }

        private class Ole2Container
        {
            private byte[] _data;
            private int _sectorSize;
            private int _miniSectorSize;
            private int _miniCutoff;
            private List<int> _fat = new List<int>();
            private List<int> _miniFat = new List<int>();
            private byte[] _miniStreamData = new byte[0];
            public Dictionary<string, Ole2StreamEntry> Streams = new Dictionary<string, Ole2StreamEntry>(StringComparer.OrdinalIgnoreCase);

            public static Ole2Container Open(string path)
            {
                byte[] bytes;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    bytes = new byte[fs.Length];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int r = fs.Read(bytes, read, bytes.Length - read);
                        if (r <= 0) break;
                        read += r;
                    }
                }
                if (bytes.Length < 512) return null;
                if (bytes[0] != 0xD0 || bytes[1] != 0xCF || bytes[2] != 0x11 || bytes[3] != 0xE0) return null;

                Ole2Container c = new Ole2Container();
                c._data = bytes;
                c.Parse();
                return c;
            }

            private void Parse()
            {
                int secShift = BitConverter.ToUInt16(_data, 0x1E);
                int miniShift = BitConverter.ToUInt16(_data, 0x20);
                _sectorSize = (secShift >= 9 && secShift <= 16) ? (1 << secShift) : 512;
                _miniSectorSize = (miniShift >= 3 && miniShift <= 12) ? (1 << miniShift) : 64;
                int firstDirSec = BitConverter.ToInt32(_data, 0x30);
                _miniCutoff = BitConverter.ToInt32(_data, 0x38);
                int firstMiniFatSec = BitConverter.ToInt32(_data, 0x3C);
                int firstDifatSec = BitConverter.ToInt32(_data, 0x44);

                // Collect FAT sector numbers (109 inline + DIFAT chain)
                List<int> fatSectors = new List<int>();
                for (int i = 0; i < 109; i++)
                {
                    int s = BitConverter.ToInt32(_data, 0x4C + i * 4);
                    if (s >= 0) fatSectors.Add(s);
                }
                int difatSec = firstDifatSec;
                int guard = 0;
                while (difatSec >= 0 && guard++ < 256)
                {
                    int off = (difatSec + 1) * _sectorSize;
                    if (off + _sectorSize > _data.Length) break;
                    int entries = (_sectorSize / 4) - 1;
                    for (int i = 0; i < entries; i++)
                    {
                        int s = BitConverter.ToInt32(_data, off + i * 4);
                        if (s >= 0) fatSectors.Add(s);
                    }
                    difatSec = BitConverter.ToInt32(_data, off + entries * 4);
                }

                // Load FAT table
                foreach (int fs in fatSectors)
                {
                    int off = (fs + 1) * _sectorSize;
                    for (int i = 0; i + 4 <= _sectorSize && off + i + 4 <= _data.Length; i += 4)
                        _fat.Add(BitConverter.ToInt32(_data, off + i));
                }

                // Load MiniFAT table
                if (firstMiniFatSec >= 0)
                {
                    byte[] mf = ReadChain(firstMiniFatSec, -1);
                    for (int i = 0; i + 4 <= mf.Length; i += 4)
                        _miniFat.Add(BitConverter.ToInt32(mf, i));
                }

                // Load Directory entries
                byte[] dirBytes = ReadChain(firstDirSec, -1);
                Ole2StreamEntry rootEntry = null;
                for (int off = 0; off + 128 <= dirBytes.Length; off += 128)
                {
                    int nameLen = BitConverter.ToUInt16(dirBytes, off + 64);
                    byte type = dirBytes[off + 66];
                    if (type == 0 || nameLen < 2 || nameLen > 64) continue;
                    string name = Encoding.Unicode.GetString(dirBytes, off, nameLen - 2).Trim('\0');
                    int startSec = BitConverter.ToInt32(dirBytes, off + 116);
                    long size = BitConverter.ToUInt32(dirBytes, off + 120);
                    Ole2StreamEntry entry = new Ole2StreamEntry { Name = name, Type = type, StartSector = startSec, Size = size };
                    if (type == 5 && rootEntry == null) rootEntry = entry;
                    else if (type == 2 && !Streams.ContainsKey(name)) Streams[name] = entry;
                }

                if (rootEntry != null && rootEntry.StartSector >= 0 && rootEntry.Size > 0)
                {
                    _miniStreamData = ReadChain(rootEntry.StartSector, rootEntry.Size);
                }
            }

            private byte[] ReadChain(int startSec, long maxLen)
            {
                List<byte> buf = new List<byte>();
                int cur = startSec;
                HashSet<int> visited = new HashSet<int>();
                while (cur >= 0 && cur < _fat.Count && !visited.Contains(cur))
                {
                    visited.Add(cur);
                    int off = (cur + 1) * _sectorSize;
                    if (off < 0 || off >= _data.Length) break;
                    int copy = Math.Min(_sectorSize, _data.Length - off);
                    if (maxLen > 0 && buf.Count + copy > maxLen)
                        copy = (int)(maxLen - buf.Count);
                    for (int i = 0; i < copy; i++) buf.Add(_data[off + i]);
                    if (maxLen > 0 && buf.Count >= maxLen) break;
                    cur = _fat[cur];
                }
                return buf.ToArray();
            }

            public byte[] ReadStream(string name)
            {
                Ole2StreamEntry e;
                if (!Streams.TryGetValue(name, out e)) return null;
                if (e.Size < _miniCutoff && _miniStreamData.Length > 0 && _miniFat.Count > 0)
                {
                    List<byte> buf = new List<byte>();
                    int cur = e.StartSector;
                    HashSet<int> visited = new HashSet<int>();
                    while (cur >= 0 && cur < _miniFat.Count && !visited.Contains(cur))
                    {
                        visited.Add(cur);
                        int off = cur * _miniSectorSize;
                        if (off < 0 || off >= _miniStreamData.Length) break;
                        int copy = Math.Min(_miniSectorSize, _miniStreamData.Length - off);
                        if (buf.Count + copy > e.Size) copy = (int)(e.Size - buf.Count);
                        for (int i = 0; i < copy; i++) buf.Add(_miniStreamData[off + i]);
                        if (buf.Count >= e.Size) break;
                        cur = _miniFat[cur];
                    }
                    return buf.ToArray();
                }
                return ReadChain(e.StartSector, e.Size);
            }
        }

        // Extracts genuine text from legacy Word 97-2003 (.doc) via FIB + Clx Piece Table!
        public static List<string> ExtractOle2DocLines(string docPath, int maxLines)
        {
            string fullText = ExtractOle2DocFullText(docPath);
            List<string> lines = new List<string>();
            if (string.IsNullOrEmpty(fullText)) return lines;

            string[] split = fullText.Replace("\r\n", "\r").Replace('\n', '\r').Replace('\x07', ' ').Split('\r');
            foreach (string raw in split)
            {
                string clean = CleanDocTextLine(raw);
                if (clean.Length >= 2)
                {
                    lines.Add(clean);
                    if (lines.Count >= maxLines) break;
                }
            }
            return lines;
        }

        public static string ExtractOle2DocFullText(string docPath)
        {
            try
            {
                Ole2Container ole = Ole2Container.Open(docPath);
                if (ole == null) return "";
                byte[] wd = ole.ReadStream("WordDocument");
                if (wd == null || wd.Length < 512) return "";

                ushort flags = BitConverter.ToUInt16(wd, 0x0A);
                bool encrypted = (flags & 0x0100) != 0;
                if (encrypted) return "🔒 此文件已加密受密碼保護，請點擊「用原生程式開啟編輯」。";

                bool useTable1 = (flags & 0x0200) != 0;
                byte[] table = ole.ReadStream(useTable1 ? "1Table" : "0Table");

                // Read fcClx & lcbClx from FibRgFcLcb97 (Word 97+ FIB)
                if (table != null && wd.Length > 0x01AE)
                {
                    uint fcClx = BitConverter.ToUInt32(wd, 0x01A2);
                    uint lcbClx = BitConverter.ToUInt32(wd, 0x01A6);
                    int ccpText = BitConverter.ToInt32(wd, 0x004C);
                    if (lcbClx > 4 && fcClx + lcbClx <= table.Length)
                    {
                        StringBuilder sb = ParseWordClxPieces(wd, table, (int)fcClx, (int)lcbClx, ccpText);
                        if (sb.Length > 0) return sb.ToString();
                    }
                }

                // Fallback: extract longest clean text runs if Clx absent
                List<string> fb = ExtractPrintableFallbackLines(docPath, 40);
                return string.Join("\r\n", fb.ToArray());
            }
            catch { return ""; }
        }

        private static StringBuilder ParseWordClxPieces(byte[] wd, byte[] table, int fcClx, int lcbClx, int ccpText)
        {
            StringBuilder sb = new StringBuilder();
            int pos = fcClx;
            int end = fcClx + lcbClx;
            while (pos < end && table[pos] == 0x01)
            {
                if (pos + 3 > end) return sb;
                ushort cbGrpprl = BitConverter.ToUInt16(table, pos + 1);
                pos += 3 + cbGrpprl;
            }
            if (pos + 5 > end || table[pos] != 0x02) return sb;

            int lcbPcdt = BitConverter.ToInt32(table, pos + 1);
            pos += 5;
            if (lcbPcdt < 12 || pos + lcbPcdt > end) return sb;

            // PlcPcd: (n+1) CPs (4 bytes each) + n PCDs (8 bytes each) -> lcbPcdt = 4*(n+1) + 8*n = 12*n + 4
            int n = (lcbPcdt - 4) / 12;
            int cpBase = pos;
            int pcdBase = pos + (n + 1) * 4;
            int maxBodyChars = (ccpText > 0) ? ccpText : int.MaxValue;
            Encoding ansiEnc = Encoding.GetEncoding(950); // zh-TW / ASCII safe

            for (int i = 0; i < n; i++)
            {
                int cpStart = BitConverter.ToInt32(table, cpBase + i * 4);
                int cpEnd = BitConverter.ToInt32(table, cpBase + (i + 1) * 4);
                if (cpStart >= maxBodyChars) break;
                if (cpEnd > maxBodyChars) cpEnd = maxBodyChars;
                int charCount = cpEnd - cpStart;
                if (charCount <= 0) continue;

                uint fcRaw = BitConverter.ToUInt32(table, pcdBase + i * 8 + 2);
                bool compressedAnsi = (fcRaw & 0x40000000u) != 0;
                int offset = (int)(fcRaw & 0x3FFFFFFFu);

                if (compressedAnsi)
                {
                    offset /= 2;
                    if (offset >= 0 && offset < wd.Length)
                    {
                        int avail = Math.Min(charCount, wd.Length - offset);
                        // Windows-1252 compressed byte mapping
                        for (int k = 0; k < avail; k++)
                        {
                            byte b = wd[offset + k];
                            sb.Append(b < 128 ? (char)b : (ansiEnc.GetChars(new byte[] { b })[0]));
                        }
                    }
                }
                else
                {
                    if (offset >= 0 && offset + 2 <= wd.Length)
                    {
                        int byteCount = Math.Min(charCount * 2, wd.Length - offset);
                        byteCount -= (byteCount % 2);
                        sb.Append(Encoding.Unicode.GetString(wd, offset, byteCount));
                    }
                }
            }
            return sb;
        }

        private static string CleanDocTextLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            bool skipFieldResult = false;
            foreach (char c in s)
            {
                if (c == '\x13') { skipFieldResult = true; continue; }
                if (c == '\x14') { skipFieldResult = false; continue; }
                if (c == '\x15') { skipFieldResult = false; continue; }
                if (skipFieldResult) continue;
                if (c == '\t') sb.Append(' ');
                else if (c >= ' ' && c != '\x7f') sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        // Extracts genuine worksheet title & cell values from legacy Excel 97-2003 (.xls) via Pure-C# BIFF8!
        public static List<List<string>> ExtractOle2XlsRows(string xlsPath, int maxRows, int maxCols, out string sheetTitle)
        {
            sheetTitle = "";
            List<List<string>> result = new List<List<string>>();
            try
            {
                Ole2Container ole = Ole2Container.Open(xlsPath);
                if (ole == null) return result;
                byte[] wb = ole.ReadStream("Workbook") ?? ole.ReadStream("Book");
                if (wb == null || wb.Length < 16) return result;

                List<string> sst = new List<string>();
                Dictionary<int, Dictionary<int, string>> cells = new Dictionary<int, Dictionary<int, string>>();
                int bofDepth = 0;
                bool inFirstSheet = false;

                // Parse BIFF8 records sequentially
                int pos = 0;
                while (pos + 4 <= wb.Length)
                {
                    ushort recId = BitConverter.ToUInt16(wb, pos);
                    ushort recLen = BitConverter.ToUInt16(wb, pos + 2);
                    int payloadPos = pos + 4;
                    if (payloadPos + recLen > wb.Length) break;

                    if (recId == 0x0809) // BOF
                    {
                        ushort dt = (recLen >= 4) ? BitConverter.ToUInt16(wb, payloadPos + 2) : (ushort)0;
                        bofDepth++;
                        if (dt == 0x0010 && !inFirstSheet && cells.Count == 0) inFirstSheet = true;
                        else if (dt == 0x0010 && cells.Count > 0) break; // Already got Sheet 1!
                    }
                    else if (recId == 0x000A) // EOF
                    {
                        bofDepth--;
                        if (inFirstSheet) break;
                    }
                    else if (recId == 0x0085 && string.IsNullOrEmpty(sheetTitle)) // BOUNDSHEET
                    {
                        sheetTitle = ReadBiff8ShortString(wb, payloadPos + 6, payloadPos + recLen);
                    }
                    else if (recId == 0x00FC) // SST (+ immediate CONTINUE records)
                    {
                        pos = ParseBiff8Sst(wb, pos, sst);
                        continue;
                    }
                    else if (inFirstSheet)
                    {
                        if (recId == 0x00FD && recLen >= 10) // LABELSST
                        {
                            int r = BitConverter.ToUInt16(wb, payloadPos);
                            int c = BitConverter.ToUInt16(wb, payloadPos + 2);
                            int sIdx = BitConverter.ToInt32(wb, payloadPos + 6);
                            if (r < maxRows && c < maxCols && sIdx >= 0 && sIdx < sst.Count)
                                SetCell(cells, r, c, sst[sIdx]);
                        }
                        else if (recId == 0x0204 && recLen >= 8) // LABEL
                        {
                            int r = BitConverter.ToUInt16(wb, payloadPos);
                            int c = BitConverter.ToUInt16(wb, payloadPos + 2);
                            if (r < maxRows && c < maxCols)
                                SetCell(cells, r, c, ReadBiff8LongString(wb, payloadPos + 6, payloadPos + recLen));
                        }
                        else if (recId == 0x0203 && recLen >= 14) // NUMBER
                        {
                            int r = BitConverter.ToUInt16(wb, payloadPos);
                            int c = BitConverter.ToUInt16(wb, payloadPos + 2);
                            double val = BitConverter.ToDouble(wb, payloadPos + 6);
                            if (r < maxRows && c < maxCols)
                                SetCell(cells, r, c, val.ToString("G6"));
                        }
                        else if (recId == 0x027E && recLen >= 10) // RK
                        {
                            int r = BitConverter.ToUInt16(wb, payloadPos);
                            int c = BitConverter.ToUInt16(wb, payloadPos + 2);
                            uint rk = BitConverter.ToUInt32(wb, payloadPos + 6);
                            if (r < maxRows && c < maxCols)
                                SetCell(cells, r, c, DecodeRk(rk).ToString("G6"));
                        }
                        else if (recId == 0x00BD && recLen >= 12) // MULRK
                        {
                            int r = BitConverter.ToUInt16(wb, payloadPos);
                            int colFirst = BitConverter.ToUInt16(wb, payloadPos + 2);
                            int count = (recLen - 6) / 6;
                            for (int k = 0; k < count; k++)
                            {
                                int c = colFirst + k;
                                if (r < maxRows && c < maxCols && payloadPos + 4 + k * 6 + 6 <= wb.Length)
                                {
                                    uint rk = BitConverter.ToUInt32(wb, payloadPos + 4 + k * 6 + 2);
                                    SetCell(cells, r, c, DecodeRk(rk).ToString("G6"));
                                }
                            }
                        }
                    }

                    pos = payloadPos + recLen;
                }

                for (int r = 0; r < maxRows; r++)
                {
                    List<string> rowList = new List<string>(new string[maxCols]);
                    Dictionary<int, string> rowDict;
                    if (cells.TryGetValue(r, out rowDict))
                    {
                        for (int c = 0; c < maxCols; c++)
                        {
                            string v;
                            if (rowDict.TryGetValue(c, out v)) rowList[c] = v;
                        }
                    }
                    result.Add(rowList);
                }
            }
            catch { }
            return result;
        }

        private static void SetCell(Dictionary<int, Dictionary<int, string>> cells, int r, int c, string val)
        {
            Dictionary<int, string> row;
            if (!cells.TryGetValue(r, out row)) { row = new Dictionary<int, string>(); cells[r] = row; }
            row[c] = val;
        }

        private static double DecodeRk(uint rk)
        {
            double val;
            if ((rk & 0x02) != 0)
            {
                val = ((int)rk) >> 2;
            }
            else
            {
                byte[] buf = new byte[8];
                Array.Copy(BitConverter.GetBytes(rk & 0xFFFFFFFCu), 0, buf, 4, 4);
                val = BitConverter.ToDouble(buf, 0);
            }
            if ((rk & 0x01) != 0) val /= 100.0;
            return val;
        }

        private static string ReadBiff8ShortString(byte[] wb, int pos, int limit)
        {
            if (pos + 2 > limit) return "";
            int cch = wb[pos++];
            byte grbit = wb[pos++];
            bool isWide = (grbit & 0x01) != 0;
            int bytesNeeded = isWide ? cch * 2 : cch;
            if (pos + bytesNeeded > limit) bytesNeeded = Math.Max(0, limit - pos);
            return isWide
                ? Encoding.Unicode.GetString(wb, pos, bytesNeeded - (bytesNeeded % 2))
                : Encoding.Default.GetString(wb, pos, bytesNeeded);
        }

        private static string ReadBiff8LongString(byte[] wb, int pos, int limit)
        {
            if (pos + 3 > limit) return "";
            int cch = BitConverter.ToUInt16(wb, pos); pos += 2;
            byte grbit = wb[pos++];
            bool isWide = (grbit & 0x01) != 0;
            int bytesNeeded = isWide ? cch * 2 : cch;
            if (pos + bytesNeeded > limit) bytesNeeded = Math.Max(0, limit - pos);
            return isWide
                ? Encoding.Unicode.GetString(wb, pos, bytesNeeded - (bytesNeeded % 2))
                : Encoding.Default.GetString(wb, pos, bytesNeeded);
        }

        private static int ParseBiff8Sst(byte[] wb, int sstHeaderPos, List<string> sst)
        {
            // Collect SST payload + any immediately following CONTINUE (0x003C) segments cleanly
            List<int> segStarts = new List<int>();
            List<int> segEnds = new List<int>();
            int curPos = sstHeaderPos;
            while (curPos + 4 <= wb.Length)
            {
                ushort rId = BitConverter.ToUInt16(wb, curPos);
                ushort rLen = BitConverter.ToUInt16(wb, curPos + 2);
                if (curPos != sstHeaderPos && rId != 0x003C) break;
                int pStart = curPos + 4;
                int pEnd = Math.Min(wb.Length, pStart + rLen);
                segStarts.Add(pStart);
                segEnds.Add(pEnd);
                curPos = pEnd;
            }
            if (segStarts.Count == 0 || segEnds[0] - segStarts[0] < 8) return curPos;

            int segIdx = 0;
            int off = segStarts[0];
            uint cstUnique = BitConverter.ToUInt32(wb, off + 4);
            off += 8;

            Func<int, byte[]> readSpan = (count) =>
            {
                byte[] res = new byte[count];
                int got = 0;
                while (got < count && segIdx < segStarts.Count)
                {
                    int avail = segEnds[segIdx] - off;
                    if (avail <= 0) { segIdx++; if (segIdx < segStarts.Count) off = segStarts[segIdx]; continue; }
                    int take = Math.Min(count - got, avail);
                    Array.Copy(wb, off, res, got, take);
                    off += take;
                    got += take;
                }
                return res;
            };

            for (uint i = 0; i < cstUnique && i < 20000 && segIdx < segStarts.Count; i++)
            {
                byte[] hdr = readSpan(3);
                int cch = BitConverter.ToUInt16(hdr, 0);
                byte flags = hdr[2];
                bool isWide = (flags & 0x01) != 0;
                bool hasExt = (flags & 0x04) != 0;
                bool hasRich = (flags & 0x08) != 0;

                int cRun = hasRich ? BitConverter.ToUInt16(readSpan(2), 0) : 0;
                int cbExt = hasExt ? BitConverter.ToInt32(readSpan(4), 0) : 0;

                StringBuilder sb = new StringBuilder(cch);
                int charsLeft = cch;
                while (charsLeft > 0 && segIdx < segStarts.Count)
                {
                    if (off >= segEnds[segIdx])
                    {
                        segIdx++;
                        if (segIdx >= segStarts.Count) break;
                        off = segStarts[segIdx];
                        // First byte of a CONTINUE record splitting character data specifies new compression flag!
                        isWide = (wb[off++] & 0x01) != 0;
                    }
                    int bytesAvail = segEnds[segIdx] - off;
                    int charsAvail = isWide ? (bytesAvail / 2) : bytesAvail;
                    if (charsAvail <= 0) { off = segEnds[segIdx]; continue; }
                    int takeChars = Math.Min(charsLeft, charsAvail);
                    int takeBytes = isWide ? takeChars * 2 : takeChars;
                    sb.Append(isWide ? Encoding.Unicode.GetString(wb, off, takeBytes) : Encoding.Default.GetString(wb, off, takeBytes));
                    off += takeBytes;
                    charsLeft -= takeChars;
                }

                if (cRun > 0) readSpan(cRun * 4);
                if (cbExt > 0) readSpan(cbExt);
                sst.Add(sb.ToString());
            }

            return curPos;
        }

        private static List<string> ExtractPrintableFallbackLines(string path, int maxLines)
        {
            List<string> lines = new List<string>();
            try
            {
                byte[] buf = File.ReadAllBytes(path);
                StringBuilder cur = new StringBuilder();
                for (int i = 0; i + 1 < Math.Min(buf.Length, 200000); i += 2)
                {
                    char ch = (char)BitConverter.ToUInt16(buf, i);
                    if ((ch >= ' ' && ch <= '~') || (ch >= 0x4E00 && ch <= 0x9FFF))
                    {
                        cur.Append(ch);
                    }
                    else
                    {
                        if (cur.Length >= 4)
                        {
                            lines.Add(cur.ToString().Trim());
                            if (lines.Count >= maxLines) break;
                        }
                        cur.Length = 0;
                    }
                }
            }
            catch { }
            return lines;
        }

        #endregion
    }
}
