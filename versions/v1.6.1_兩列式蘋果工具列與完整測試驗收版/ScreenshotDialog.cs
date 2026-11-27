using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LightView
{
    // Full-screen interactive crosshair region selector (macOS Cmd+Shift+4 / Snipaste style)
    public class RegionSelectorOverlayForm : Form
    {
        private Bitmap _screenSnapshot;
        private string _promptBannerText;
        private bool _isDragging = false;
        private Point _startPt;
        private Point _curPt;

        public Rectangle SelectedRegion { get; private set; }
        public Bitmap CroppedResult { get; private set; }

        public RegionSelectorOverlayForm(Bitmap fullScreenBmp, string promptText)
        {
            _screenSnapshot = fullScreenBmp;
            _promptBannerText = promptText;

            this.FormBorderStyle = FormBorderStyle.None;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.Manual;
            this.Bounds = Screen.PrimaryScreen.Bounds;
            this.Cursor = Cursors.Cross;
            this.KeyPreview = true;
            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _isDragging = true;
                _startPt = e.Location;
                _curPt = e.Location;
                Invalidate();
            }
            else if (e.Button == MouseButtons.Right)
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_isDragging)
            {
                _curPt = e.Location;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _isDragging)
            {
                _isDragging = false;
                _curPt = e.Location;
                Rectangle rect = GetNormalizedRect(_startPt, _curPt);
                if (rect.Width >= 20 && rect.Height >= 20)
                {
                    SelectedRegion = rect;
                    if (_screenSnapshot != null)
                    {
                        CroppedResult = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(CroppedResult))
                        {
                            g.DrawImage(_screenSnapshot, new Rectangle(0, 0, rect.Width, rect.Height), rect, GraphicsUnit.Pixel);
                        }
                    }
                    this.DialogResult = DialogResult.OK;
                    this.Close();
                }
                else
                {
                    Invalidate();
                }
            }
            base.OnMouseUp(e);
        }

        private Rectangle GetNormalizedRect(Point a, Point b)
        {
            int x = Math.Min(a.X, b.X);
            int y = Math.Min(a.Y, b.Y);
            int w = Math.Abs(a.X - b.X);
            int h = Math.Abs(a.Y - b.Y);
            return new Rectangle(x, y, w, h);
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (_screenSnapshot != null)
            {
                g.DrawImage(_screenSnapshot, 0, 0, this.Width, this.Height);
            }

            // Dim overlay
            using (SolidBrush dimBrush = new SolidBrush(Color.FromArgb(115, 15, 23, 42)))
            {
                g.FillRectangle(dimBrush, 0, 0, this.Width, this.Height);
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            if (_isDragging)
            {
                Rectangle sel = GetNormalizedRect(_startPt, _curPt);
                if (sel.Width > 2 && sel.Height > 2 && _screenSnapshot != null)
                {
                    g.DrawImage(_screenSnapshot, sel, sel, GraphicsUnit.Pixel);
                    using (Pen borderPen = new Pen(AppleTheme.AccentBlue, 2.2f))
                    {
                        g.DrawRectangle(borderPen, sel);
                    }

                    // Size badge above selection
                    string szText = string.Format("{0} × {1} px  (放開滑鼠完成框選)", sel.Width, sel.Height);
                    using (Font f = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold))
                    using (SolidBrush pillBg = new SolidBrush(Color.FromArgb(225, 15, 23, 42)))
                    using (SolidBrush whiteB = new SolidBrush(Color.White))
                    {
                        SizeF tsz = g.MeasureString(szText, f);
                        float bx = sel.X;
                        float by = sel.Y >= 36 ? (sel.Y - 32) : (sel.Bottom + 6);
                        RectangleF pill = new RectangleF(bx, by, tsz.Width + 20, 26);
                        using (GraphicsPath gp = AppleTheme.CreateRoundedRect(pill, 13f))
                        {
                            g.FillPath(pillBg, gp);
                        }
                        g.DrawString(szText, f, whiteB, new PointF(bx + 10, by + 4));
                    }
                }
            }

            // Top Instruction Pill Banner
            using (Font bannerFont = new Font("Microsoft JhengHei UI", 11f, FontStyle.Bold))
            using (SolidBrush bannerBg = new SolidBrush(Color.FromArgb(230, 0, 122, 255)))
            using (SolidBrush whiteBrush = new SolidBrush(Color.White))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                string msg = _promptBannerText ?? "✂️ 請按住滑鼠左鍵拖曳框選截圖範圍（按 Esc 或右鍵取消）";
                SizeF sz = g.MeasureString(msg, bannerFont);
                RectangleF bRect = new RectangleF((this.Width - sz.Width - 48) * 0.5f, 24, sz.Width + 48, 40);
                using (GraphicsPath gp = AppleTheme.CreateRoundedRect(bRect, 20f))
                {
                    g.FillPath(bannerBg, gp);
                }
                g.DrawString(msg, bannerFont, whiteBrush, bRect, sf);
            }
        }
    }

    // Floating Progress Pill shown during Automatic Scrolling Long Screenshot
    public class FloatingScrollCaptureBar : Form
    {
        private Label _lblStatus;
        private AppleButton _btnStop;
        public volatile bool StopClicked = false;

        public FloatingScrollCaptureBar()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.Size = new Size(360, 48);
            this.BackColor = Color.FromArgb(24, 24, 28);
            this.ForeColor = Color.White;
            this.StartPosition = FormStartPosition.Manual;

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            this.Location = new Point(wa.Right - this.Width - 20, wa.Top + 16);

            _lblStatus = new Label
            {
                Text = "📜 自動捲動擷取中 (第 1 段)…",
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(134, 239, 172),
                Location = new Point(14, 13),
                Size = new Size(218, 22)
            };

            _btnStop = new AppleButton
            {
                Text = "⏹ 完成並拼接長圖",
                Location = new Point(236, 7),
                Size = new Size(116, 34),
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold)
            };
            _btnStop.Click += (s, e) => { StopClicked = true; };

            this.Controls.Add(_lblStatus);
            this.Controls.Add(_btnStop);
        }

        public void UpdateCount(int frameCount)
        {
            _lblStatus.Text = string.Format("📜 正在捲動拼接… (已擷取 {0} 段)", frameCount);
            Application.DoEvents();
        }
    }

    // Smart Pixel Overlap Stitcher & Auto-Scroll Long Screenshot Engine (v2.0 High-Precision Multi-Band + Sticky Header/Footer Removal)
    public static class ScrollingStitchEngine
    {
        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, int dx, int dy, int dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point pt);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private const uint MOUSEEVENTF_WHEEL = 0x0800;

        public static Bitmap CaptureFullScreen()
        {
            Rectangle bounds = Screen.PrimaryScreen.Bounds;
            Bitmap bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size, CopyPixelOperation.SourceCopy);
            }
            return bmp;
        }

        public static Bitmap CaptureRegion(Rectangle region)
        {
            Bitmap bmp = new Bitmap(region.Width, region.Height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
            }
            return bmp;
        }

        // Captures a scrolling webpage / window inside 'targetRegion' by sending adaptive mouse wheel down events,
        // waiting for smooth-scrolling animations to completely stop, detecting sticky headers/footers, and seamlessly stitching.
        public static Bitmap RunAutoScrollCaptureAndStitch(Rectangle targetRegion, int maxPages)
        {
            List<Bitmap> frames = new List<Bitmap>();
            FloatingScrollCaptureBar bar = new FloatingScrollCaptureBar();
            bar.Show();
            Application.DoEvents();

            try
            {
                // Place cursor slightly left-of-center (38% width, 50% height) to avoid hovering over interactive center carousels or right scrollbars
                int scrollX = targetRegion.Left + (int)(targetRegion.Width * 0.38);
                int scrollY = targetRegion.Top + (int)(targetRegion.Height * 0.50);
                Point targetPt = new Point(scrollX, scrollY);

                SetCursorPos(scrollX, scrollY);
                try
                {
                    IntPtr hTargetWnd = WindowFromPoint(targetPt);
                    if (hTargetWnd != IntPtr.Zero)
                        SetForegroundWindow(hTargetWnd);
                }
                catch { }
                Thread.Sleep(220);

                // Frame 0
                frames.Add(CaptureRegion(targetRegion));
                bar.UpdateCount(1);

                // Adaptive wheel step: aim to scroll ~42% of the selected region height per step so >= 50% overlaps!
                // 1 wheel notch (-120) typically scrolls ~100-120px in modern browsers.
                int desiredScrollPx = Math.Max(140, (int)(targetRegion.Height * 0.42));
                int wheelNotches = Math.Max(1, Math.Min(4, (int)Math.Round(desiredScrollPx / 115.0)));

                int noMoveStreak = 0;
                int maxScrollSteps = Math.Max(maxPages * 2, 24);

                for (int step = 1; step < maxScrollSteps; step++)
                {
                    if (bar.StopClicked || (Control.ModifierKeys & Keys.Escape) == Keys.Escape)
                        break;

                    SetCursorPos(scrollX, scrollY);
                    for (int n = 0; n < wheelNotches; n++)
                    {
                        mouse_event(MOUSEEVENTF_WHEEL, 0, 0, -120, UIntPtr.Zero);
                        Thread.Sleep(35);
                    }

                    // Wait for browser CSS/JS smooth-scrolling animation to completely stop!
                    // We poll every 90ms and stop as soon as two consecutive captures have near-zero difference.
                    Bitmap settledBmp = WaitAndCaptureSettledFrame(targetRegion, bar);
                    if (bar.StopClicked)
                    {
                        settledBmp.Dispose();
                        break;
                    }

                    int stickyTop, stickyBot;
                    int shift = EstimateScrollShiftAndStickyBounds(frames[frames.Count - 1], settledBmp, out stickyTop, out stickyBot);

                    if (shift <= 4)
                    {
                        // Page did not move (reached bottom of webpage!)
                        settledBmp.Dispose();
                        noMoveStreak++;
                        if (noMoveStreak >= 2) break;
                    }
                    else
                    {
                        noMoveStreak = 0;
                        frames.Add(settledBmp);
                        bar.UpdateCount(frames.Count);

                        // Dynamically adjust wheelNotches if the browser scrolled too far (> 72% of height) or too little (< 18% of height)
                        if (shift > targetRegion.Height * 0.72 && wheelNotches > 1)
                            wheelNotches--;
                        else if (shift < targetRegion.Height * 0.18 && wheelNotches < 5)
                            wheelNotches++;
                    }
                }

                return StitchFramesVertically(frames);
            }
            finally
            {
                bar.Close();
                bar.Dispose();
                foreach (Bitmap f in frames) f.Dispose();
            }
        }

        private static Bitmap WaitAndCaptureSettledFrame(Rectangle targetRegion, FloatingScrollCaptureBar bar)
        {
            // Initial wait for smooth scroll animation to start & progress
            for (int i = 0; i < 6; i++)
            {
                Thread.Sleep(45);
                Application.DoEvents();
                if (bar != null && bar.StopClicked) return CaptureRegion(targetRegion);
            }

            Bitmap prevCheck = CaptureRegion(targetRegion);
            for (int attempt = 0; attempt < 6; attempt++)
            {
                Thread.Sleep(85);
                Application.DoEvents();
                Bitmap currCheck = CaptureRegion(targetRegion);
                if (AreFramesIdentical(prevCheck, currCheck))
                {
                    prevCheck.Dispose();
                    return currCheck;
                }
                prevCheck.Dispose();
                prevCheck = currCheck;
            }
            return prevCheck;
        }

        private static bool AreFramesIdentical(Bitmap a, Bitmap b)
        {
            int w = a.Width;
            int h = a.Height;
            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData da = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            BitmapData db = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                int stride = Math.Abs(da.Stride);
                byte[] ba = new byte[stride * h];
                byte[] bb = new byte[stride * h];
                Marshal.Copy(da.Scan0, ba, 0, ba.Length);
                Marshal.Copy(db.Scan0, bb, 0, bb.Length);

                long diff = ComputeBandDiff(ba, bb, stride, w, h / 5, h / 5, (h * 3) / 5);
                return diff <= 1;
            }
            finally
            {
                a.UnlockBits(da);
                b.UnlockBits(db);
            }
        }

        // High-precision multi-band horizontal edge/texture template matcher with automatic Sticky Header & Sticky Footer exclusion!
        public static int EstimateScrollShiftAndStickyBounds(Bitmap prev, Bitmap curr, out int stickyTopRows, out int stickyBottomRows)
        {
            stickyTopRows = 0;
            stickyBottomRows = 0;

            int w = prev.Width;
            int h = prev.Height;
            if (h < 60 || w < 60) return h / 2;

            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData dPrev = prev.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            BitmapData dCurr = curr.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);

            try
            {
                int stride = Math.Abs(dPrev.Stride);
                byte[] bPrev = new byte[stride * h];
                byte[] bCurr = new byte[stride * h];
                Marshal.Copy(dPrev.Scan0, bPrev, 0, bPrev.Length);
                Marshal.Copy(dCurr.Scan0, bCurr, 0, bCurr.Length);

                // Ignore left 8% and right 12% (to exclude scrollbars and window borders)
                int x0 = Math.Max(2, (int)(w * 0.08));
                int x1 = Math.Min(w - 2, (int)(w * 0.88));
                if (x1 <= x0 + 8) { x0 = 0; x1 = w; }

                // 1. Precompute per-row horizontal texture/detail energy in 'prev' and 1-to-1 row difference between 'prev' and 'curr'
                int[] rowEnergyPrev = new int[h];
                int[] rowSameDiff = new int[h];

                for (int y = 0; y < h; y++)
                {
                    int rowOffset = y * stride;
                    long energySum = 0;
                    long diffSum = 0;
                    int samples = 0;

                    for (int x = x0; x < x1 - 2; x += 2)
                    {
                        int idx = rowOffset + x * 3;
                        int idxNext = idx + 6; // 2px right

                        // Horizontal gradient (text/image edges have high gradient; solid white/gray backgrounds have 0 gradient)
                        energySum += Math.Abs(bPrev[idx] - bPrev[idxNext])
                                   + Math.Abs(bPrev[idx + 1] - bPrev[idxNext + 1])
                                   + Math.Abs(bPrev[idx + 2] - bPrev[idxNext + 2]);

                        diffSum += Math.Abs(bPrev[idx] - bCurr[idx])
                                 + Math.Abs(bPrev[idx + 1] - bCurr[idx + 1])
                                 + Math.Abs(bPrev[idx + 2] - bCurr[idx + 2]);
                        samples += 3;
                    }

                    rowEnergyPrev[y] = samples > 0 ? (int)(energySum / samples) : 0;
                    rowSameDiff[y] = samples > 0 ? (int)(diffSum / samples) : 0;
                }

                // 2. Check if the entire frame is unchanged (scroll reached the very bottom)
                long midDiffSum = 0;
                int midCount = 0;
                for (int y = h / 5; y < (h * 4) / 5; y++)
                {
                    midDiffSum += rowSameDiff[y];
                    midCount++;
                }
                if (midCount > 0 && (midDiffSum / midCount) <= 1)
                {
                    // Also verify no high-energy row changed
                    bool anyHighEnergyChanged = false;
                    for (int y = h / 6; y < (h * 5) / 6; y++)
                    {
                        if (rowEnergyPrev[y] >= 4 && rowSameDiff[y] > 3)
                        {
                            anyHighEnergyChanged = true;
                            break;
                        }
                    }
                    if (!anyHighEnergyChanged)
                        return 0;
                }

                // 3. Detect Sticky Header & Sticky Footer accurately!
                // First find the coarse scroll shift so we can verify whether a row matches yPrev == yCurr (static sticky bar, shift=0)
                // OR matches yPrev == yCurr + shift (scrolling webpage content)!
                int prelimMinShift = 10;
                int prelimMaxShift = (int)(h * 0.78);
                int prelimBestShift = (int)(h * 0.42);
                long prelimBestScore = long.MaxValue;
                int midStart = (int)(h * 0.18);
                int midEnd = (int)(h * 0.82);

                for (int shift = prelimMinShift; shift <= prelimMaxShift; shift += 2)
                {
                    long weightedDiffSum = 0;
                    long weightSum = 0;
                    for (int yCurr = midStart; yCurr < midEnd - shift; yCurr += 2)
                    {
                        int yPrev = yCurr + shift;
                        int energy = rowEnergyPrev[yPrev];
                        if (energy < 2) continue;
                        int rowWeight = energy * energy;
                        long rowDiff = ComputeSingleRowDiffFast(bPrev, bCurr, stride, x0, x1, yPrev, yCurr);
                        weightedDiffSum += rowDiff * rowWeight;
                        weightSum += rowWeight;
                    }
                    if (weightSum > 0)
                    {
                        long score = (weightedDiffSum * 100) / weightSum;
                        if (score < prelimBestScore)
                        {
                            prelimBestScore = score;
                            prelimBestShift = shift;
                        }
                    }
                }

                // Now detect Sticky Header: top rows up to 28% height where static match (shift=0) is tight AND moved content hasn't started
                int maxStickyTop = (int)(h * 0.28);
                int lastStaticContentTop = 0;
                for (int y = 0; y < maxStickyTop; y++)
                {
                    if (rowEnergyPrev[y] >= 2 && rowSameDiff[y] > 4)
                    {
                        // A textured row at 'y' changed -> scrolling content definitely started at or before 'y'!
                        break;
                    }
                    // Also check if 'curr' row y has newly scrolled-in textured content
                    int yMovedFrom = y + prelimBestShift;
                    if (yMovedFrom < h && rowEnergyPrev[yMovedFrom] >= 3)
                    {
                        long movedDiff = ComputeSingleRowDiffFast(bPrev, bCurr, stride, x0, x1, yMovedFrom, y) / 100;
                        if (movedDiff + 4 < rowSameDiff[y])
                        {
                            // Row y in curr matches scrolled content from y + shift better than static row y!
                            break;
                        }
                    }
                    if (rowSameDiff[y] <= 2 && rowEnergyPrev[y] >= 1)
                    {
                        lastStaticContentTop = y + 1;
                    }
                }
                // Include solid bottom border/padding of the sticky header right below its text (only if color matches the sticky header background, not page background)
                if (lastStaticContentTop > 0)
                {
                    int refRow = (lastStaticContentTop - 1) * stride + x0 * 3;
                    byte hdrB = bPrev[refRow], hdrG = bPrev[refRow + 1], hdrR = bPrev[refRow + 2];
                    while (lastStaticContentTop < maxStickyTop && rowSameDiff[lastStaticContentTop] <= 2)
                    {
                        int curRow = lastStaticContentTop * stride + x0 * 3;
                        int colorDist = Math.Abs(bPrev[curRow] - hdrB) + Math.Abs(bPrev[curRow + 1] - hdrG) + Math.Abs(bPrev[curRow + 2] - hdrR);
                        if (colorDist <= 18)
                            lastStaticContentTop++;
                        else
                            break;
                    }
                }
                stickyTopRows = lastStaticContentTop;

                // Detect Sticky Footer: bottom rows up to 22% height
                int maxStickyBot = (int)(h * 0.22);
                int lastStaticContentBot = 0;
                for (int y = h - 1; y >= h - maxStickyBot; y--)
                {
                    if (rowEnergyPrev[y] >= 2 && rowSameDiff[y] > 4)
                    {
                        break;
                    }
                    if (rowSameDiff[y] <= 2 && rowEnergyPrev[y] >= 1)
                    {
                        lastStaticContentBot = h - y;
                    }
                }
                if (lastStaticContentBot > 0)
                {
                    int topOfFooter = h - lastStaticContentBot;
                    int refRow = topOfFooter * stride + x0 * 3;
                    byte ftrB = bPrev[refRow], ftrG = bPrev[refRow + 1], ftrR = bPrev[refRow + 2];
                    while (lastStaticContentBot < maxStickyBot && rowSameDiff[h - 1 - lastStaticContentBot] <= 2)
                    {
                        int curRow = (h - 1 - lastStaticContentBot) * stride + x0 * 3;
                        int colorDist = Math.Abs(bPrev[curRow] - ftrB) + Math.Abs(bPrev[curRow + 1] - ftrG) + Math.Abs(bPrev[curRow + 2] - ftrR);
                        if (colorDist <= 18)
                            lastStaticContentBot++;
                        else
                            break;
                    }
                }
                stickyBottomRows = lastStaticContentBot;

                int validTop = Math.Min(h / 3, stickyTopRows + 2);
                int validBottom = Math.Max((h * 2) / 3, h - stickyBottomRows - 2);
                int validHeight = validBottom - validTop;
                if (validHeight < 40)
                {
                    stickyTopRows = 0;
                    stickyBottomRows = 0;
                    validTop = 4;
                    validBottom = h - 4;
                    validHeight = validBottom - validTop;
                }

                // 4. Full Overlap Window Texture-Only Correlation!
                // CRITICAL: Only evaluate rows that actually contain visual edges/text (rowEnergyPrev[yPrev] >= 2)!
                // Blank background rows (rowEnergyPrev == 0) match everything with diff=0 and dilute unique text/image differences!
                int minShift = 10;
                int maxShift = (int)(validHeight * 0.86);
                if (maxShift <= minShift) return validHeight / 2;

                long bestScore = long.MaxValue;
                int bestShift = (int)(validHeight * 0.42);

                // Coarse search (step = 1px across all candidate shifts using textured rows only)
                for (int shift = minShift; shift <= maxShift; shift++)
                {
                    long weightedDiffSum = 0;
                    long weightSum = 0;
                    int overlapStartCurr = validTop;
                    int overlapEndCurr = validBottom - shift;

                    for (int yCurr = overlapStartCurr; yCurr < overlapEndCurr; yCurr += 2)
                    {
                        int yPrev = yCurr + shift;
                        int energy = rowEnergyPrev[yPrev];
                        if (energy < 2) continue; // Skip blank background rows!

                        int rowWeight = energy * energy; // Strongly weight sharp text/image lines!
                        long rowDiff = ComputeSingleRowDiffFast(bPrev, bCurr, stride, x0, x1, yPrev, yCurr);
                        weightedDiffSum += rowDiff * rowWeight;
                        weightSum += rowWeight;
                    }

                    if (weightSum > 0)
                    {
                        long score = (weightedDiffSum * 100) / weightSum;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestShift = shift;
                        }
                    }
                }

                // Fine 1px refinement around bestShift (+/- 3px) checking every textured row and every 2px horizontally
                int fineMin = Math.Max(minShift, bestShift - 3);
                int fineMax = Math.Min(maxShift, bestShift + 3);
                bestScore = long.MaxValue;
                for (int shift = fineMin; shift <= fineMax; shift++)
                {
                    long weightedDiffSum = 0;
                    long weightSum = 0;
                    int overlapStartCurr = validTop;
                    int overlapEndCurr = validBottom - shift;

                    for (int yCurr = overlapStartCurr; yCurr < overlapEndCurr; yCurr++)
                    {
                        int yPrev = yCurr + shift;
                        int energy = rowEnergyPrev[yPrev];
                        if (energy < 2) continue;

                        int rowWeight = energy * energy;
                        long rowDiff = ComputeSingleRowDiffExact(bPrev, bCurr, stride, x0, x1, yPrev, yCurr);
                        weightedDiffSum += rowDiff * rowWeight;
                        weightSum += rowWeight;
                    }

                    if (weightSum > 0)
                    {
                        long score = (weightedDiffSum * 100) / weightSum;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestShift = shift;
                        }
                    }
                }

                return bestShift;
            }
            finally
            {
                prev.UnlockBits(dPrev);
                curr.UnlockBits(dCurr);
            }
        }

        private static long ComputeSingleRowDiffFast(byte[] bPrev, byte[] bCurr, int stride, int x0, int x1, int yPrev, int yCurr)
        {
            long sumDiff = 0;
            long count = 0;
            int rowP = yPrev * stride;
            int rowC = yCurr * stride;
            for (int x = x0; x < x1; x += 4)
            {
                int idxP = rowP + x * 3;
                int idxC = rowC + x * 3;
                sumDiff += Math.Abs(bPrev[idxP] - bCurr[idxC])
                         + Math.Abs(bPrev[idxP + 1] - bCurr[idxC + 1])
                         + Math.Abs(bPrev[idxP + 2] - bCurr[idxC + 2]);
                count += 3;
            }
            return count > 0 ? (sumDiff * 100 / count) : long.MaxValue;
        }

        private static long ComputeSingleRowDiffExact(byte[] bPrev, byte[] bCurr, int stride, int x0, int x1, int yPrev, int yCurr)
        {
            long sumDiff = 0;
            long count = 0;
            int rowP = yPrev * stride;
            int rowC = yCurr * stride;
            for (int x = x0; x < x1; x += 2)
            {
                int idxP = rowP + x * 3;
                int idxC = rowC + x * 3;
                sumDiff += Math.Abs(bPrev[idxP] - bCurr[idxC])
                         + Math.Abs(bPrev[idxP + 1] - bCurr[idxC + 1])
                         + Math.Abs(bPrev[idxP + 2] - bCurr[idxC + 2]);
                count += 3;
            }
            return count > 0 ? (sumDiff * 100 / count) : long.MaxValue;
        }

        private static long ComputeBandDiff(byte[] bPrev, byte[] bCurr, int stride, int w, int yPrev, int yCurr, int bandH)
        {
            int x0 = (int)(w * 0.10);
            int x1 = (int)(w * 0.88);
            long sumDiff = 0;
            long count = 0;

            for (int dy = 0; dy < bandH; dy += 2)
            {
                int rowP = (yPrev + dy) * stride;
                int rowC = (yCurr + dy) * stride;
                for (int x = x0; x < x1; x += 4)
                {
                    int idxP = rowP + x * 3;
                    int idxC = rowC + x * 3;
                    sumDiff += Math.Abs(bPrev[idxP] - bCurr[idxC])
                             + Math.Abs(bPrev[idxP + 1] - bCurr[idxC + 1])
                             + Math.Abs(bPrev[idxP + 2] - bCurr[idxC + 2]);
                    count += 3;
                }
            }
            return count > 0 ? (sumDiff / count) : long.MaxValue;
        }

        // Seamlessly stitches captured frames vertically while removing duplicate sticky headers and sticky footers from intermediate frames!
        public static Bitmap StitchFramesVertically(List<Bitmap> frames)
        {
            if (frames == null || frames.Count == 0) return null;
            if (frames.Count == 1) return new Bitmap(frames[0]);

            int w = frames[0].Width;
            int h = frames[0].Height;
            List<int> shifts = new List<int>();
            List<int> stickyBotList = new List<int>();

            int maxStickyBottom = 0;
            for (int i = 1; i < frames.Count; i++)
            {
                int stTop, stBot;
                int sh = EstimateScrollShiftAndStickyBounds(frames[i - 1], frames[i], out stTop, out stBot);
                sh = Math.Max(8, Math.Min(h - stTop - stBot, sh));
                shifts.Add(sh);
                stickyBotList.Add(stBot);
                if (stBot > maxStickyBottom) maxStickyBottom = stBot;
            }

            // Frame 0 contributes its top + scrollable content (excluding sticky bottom bar if there are subsequent frames)
            int firstFrameUsableH = h - stickyBotList[0];
            int totalHeight = firstFrameUsableH;
            for (int i = 0; i < shifts.Count; i++)
            {
                totalHeight += shifts[i];
            }
            // Add the sticky bottom bar once at the very end of the stitched long image
            int finalFooterH = stickyBotList[stickyBotList.Count - 1];
            totalHeight += finalFooterH;

            // Cap maximum height at 30,000px to avoid GDI+ memory limits
            totalHeight = Math.Min(30000, Math.Max(h, totalHeight));
            Bitmap longBmp = new Bitmap(w, totalHeight, PixelFormat.Format24bppRgb);

            using (Graphics g = Graphics.FromImage(longBmp))
            {
                g.Clear(Color.White);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;

                // 1. Draw Frame 0 (from y=0 to firstFrameUsableH)
                g.DrawImage(
                    frames[0],
                    new Rectangle(0, 0, w, firstFrameUsableH),
                    new Rectangle(0, 0, w, firstFrameUsableH),
                    GraphicsUnit.Pixel);

                int curY = firstFrameUsableH;

                // 2. For each subsequent frame i, the newly revealed content sits right above its sticky bottom bar:
                //    y_source_end = h - stickyBotList[i - 1]
                //    y_source_start = y_source_end - shifts[i - 1]
                for (int i = 1; i < frames.Count; i++)
                {
                    int sh = shifts[i - 1];
                    int stBot = stickyBotList[i - 1];
                    int srcEnd = h - stBot;
                    int srcStart = Math.Max(0, srcEnd - sh);
                    int actualCopyH = srcEnd - srcStart;

                    if (curY + actualCopyH > totalHeight)
                        actualCopyH = totalHeight - curY;
                    if (actualCopyH <= 0) break;

                    Rectangle srcRect = new Rectangle(0, srcStart, w, actualCopyH);
                    Rectangle dstRect = new Rectangle(0, curY, w, actualCopyH);
                    g.DrawImage(frames[i], dstRect, srcRect, GraphicsUnit.Pixel);
                    curY += actualCopyH;
                }

                // 3. Draw the final sticky footer (if any) at the bottom of the last frame
                if (finalFooterH > 0 && curY + finalFooterH <= totalHeight)
                {
                    Bitmap lastFrame = frames[frames.Count - 1];
                    g.DrawImage(
                        lastFrame,
                        new Rectangle(0, curY, w, finalFooterH),
                        new Rectangle(0, h - finalFooterH, w, finalFooterH),
                        GraphicsUnit.Pixel);
                }
            }
            return longBmp;
        }
    }

    // Fresh Apple Screenshot & Web Scrolling Long-Screenshot Center Dialog
    public class ScreenshotCenterDialog : Form
    {
        private Form _ownerMainForm;
        private NumericUpDown _numMaxPages;
        private CheckBox _chkCopyToClipboard;
        private TextBox _txtWebUrl;
        private Point _savedDlgLoc;
        private Point _savedOwnerLoc;
        private FormWindowState _savedOwnerState;

        public string SavedScreenshotPath { get; private set; }

        public ScreenshotCenterDialog(Form ownerMainForm)
        {
            _ownerMainForm = ownerMainForm;
            InitializeComponent();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
        }

        private void InitializeComponent()
        {
            this.Text = "✂️ 螢幕截圖 & 網頁捲動長截圖中心";
            this.Size = new Size(580, 495);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.5f);

            int y = 18;

            Label lblTitle = new Label
            {
                Text = "✂️ 蘋果風格螢幕截圖 & 網頁自動捲動長截圖",
                Font = new Font("Microsoft JhengHei UI", 12.5f, FontStyle.Bold),
                ForeColor = AppleTheme.TextPrimary,
                Location = new Point(22, y),
                Size = new Size(520, 28)
            };
            this.Controls.Add(lblTitle);
            y += 34;

            _chkCopyToClipboard = new CheckBox
            {
                Text = "📋 截圖完成後自動複製到系統剪貼簿 (可直接 Ctrl+V 貼到 LINE / Word)，並載入 LightView",
                Location = new Point(24, y),
                Size = new Size(525, 24),
                Checked = true,
                ForeColor = Color.FromArgb(22, 163, 74),
                Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold)
            };
            this.Controls.Add(_chkCopyToClipboard);
            y += 34;

            // Mode 1: Region Crosshair Screenshot
            AppleButton btnRegion = new AppleButton
            {
                Text = "✂️ 區域框選截圖 (類似 Mac Cmd+Shift+4，拖曳框選任意範圍)",
                IconType = AppleIconType.Photo,
                Location = new Point(22, y),
                Size = new Size(520, 44),
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                IsPrimary = true,
                CornerRadius = 11f,
                Font = new Font("Microsoft JhengHei UI", 10f, FontStyle.Bold)
            };
            btnRegion.Click += (s, e) => RunRegionCapture();
            this.Controls.Add(btnRegion);
            y += 54;

            // Mode 2: Full Screen Capture
            AppleButton btnFull = new AppleButton
            {
                Text = "🖥️ 全螢幕快速截圖 (自動隱藏本視窗，一鍵截取完整桌面)",
                IconType = AppleIconType.DesktopMac,
                Location = new Point(22, y),
                Size = new Size(520, 42),
                CornerRadius = 11f,
                Font = new Font("Microsoft JhengHei UI", 9.75f, FontStyle.Bold)
            };
            btnFull.Click += (s, e) => RunFullScreenCapture();
            this.Controls.Add(btnFull);
            y += 54;

            // Mode 3: Scrolling Long Screenshot (Browser / Document Window)
            Panel scrollCard = new Panel
            {
                Location = new Point(22, y),
                Size = new Size(520, 128),
                BackColor = Color.White
            };
            scrollCard.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, scrollCard.Width - 1, scrollCard.Height - 1);
                }
            };

            Label lblScrollTitle = new Label
            {
                Text = "📜 網頁 / 視窗「自動捲動長截圖」(智慧像素重疊無縫拼接)",
                Font = new Font("Microsoft JhengHei UI", 9.75f, FontStyle.Bold),
                ForeColor = Color.FromArgb(3, 105, 161),
                Location = new Point(14, 10),
                Size = new Size(490, 22)
            };
            Label lblScrollDesc = new Label
            {
                Text = "使用方法：先打開瀏覽器網頁或長文件，點擊下方按鈕後「框選網頁中間會捲動的內容區」，程式會自動向下捲動並無縫拼接成一張完整長圖！",
                Font = new Font("Microsoft JhengHei UI", 8.25f),
                ForeColor = AppleTheme.TextSecondary,
                Location = new Point(14, 34),
                Size = new Size(490, 34)
            };
            Label lblMaxP = new Label
            {
                Text = "最多捲動頁數：",
                Location = new Point(14, 80),
                Size = new Size(98, 22),
                Font = new Font("Microsoft JhengHei UI", 8.75f)
            };
            _numMaxPages = new NumericUpDown
            {
                Location = new Point(114, 77),
                Size = new Size(58, 26),
                Minimum = 2,
                Maximum = 50,
                Value = 20
            };

            AppleButton btnStartScroll = new AppleButton
            {
                Text = "📜 框選網頁區域並開始自動捲動長截圖",
                IconType = AppleIconType.Sparkles,
                Location = new Point(186, 72),
                Size = new Size(318, 42),
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                IsPrimary = true,
                CornerRadius = 10f,
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold)
            };
            btnStartScroll.Click += (s, e) => RunScrollingLongCapture();

            scrollCard.Controls.Add(lblScrollTitle);
            scrollCard.Controls.Add(lblScrollDesc);
            scrollCard.Controls.Add(lblMaxP);
            scrollCard.Controls.Add(_numMaxPages);
            scrollCard.Controls.Add(btnStartScroll);
            this.Controls.Add(scrollCard);
            y += 140;

            // Mode 4: Direct URL Web Long Screenshot
            Label lblUrl = new Label
            {
                Text = "🌐 或直接貼上網址開啟網頁並啟動長截圖：",
                Location = new Point(22, y),
                Size = new Size(320, 20),
                Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold)
            };
            this.Controls.Add(lblUrl);
            y += 22;

            _txtWebUrl = new TextBox
            {
                Location = new Point(22, y),
                Size = new Size(372, 26),
                Text = "https://"
            };
            AppleButton btnUrlGo = new AppleButton
            {
                Text = "開啟網頁並長截圖",
                Location = new Point(402, y - 2),
                Size = new Size(140, 30),
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold)
            };
            btnUrlGo.Click += (s, e) =>
            {
                string u = _txtWebUrl.Text.Trim();
                if (u.StartsWith("http://") || u.StartsWith("https://"))
                {
                    try { Process.Start(u); } catch { }
                    Thread.Sleep(1200);
                    RunScrollingLongCapture();
                }
            };
            this.Controls.Add(_txtWebUrl);
            this.Controls.Add(btnUrlGo);
        }

        private void HideWindowsBeforeCapture()
        {
            // Move off-screen with Opacity = 0.0 instead of Minimized/Hide so modal ShowDialog() never receives SW_PARENTCLOSING!
            _savedDlgLoc = this.Location;
            this.Opacity = 0.0;
            this.Location = new Point(-20000, -20000);

            if (_ownerMainForm != null && !_ownerMainForm.IsDisposed)
            {
                _savedOwnerState = _ownerMainForm.WindowState;
                if (_ownerMainForm.WindowState == FormWindowState.Maximized)
                    _ownerMainForm.WindowState = FormWindowState.Normal;
                _savedOwnerLoc = _ownerMainForm.Location;
                _ownerMainForm.Opacity = 0.0;
                _ownerMainForm.Location = new Point(-20000, -20000);
            }
            Application.DoEvents();
            Thread.Sleep(220);
        }

        private void RestoreWindowsAfterCapture()
        {
            if (_ownerMainForm != null && !_ownerMainForm.IsDisposed)
            {
                _ownerMainForm.Location = _savedOwnerLoc;
                if (_savedOwnerState == FormWindowState.Maximized)
                    _ownerMainForm.WindowState = FormWindowState.Maximized;
                _ownerMainForm.Opacity = 1.0;
                _ownerMainForm.BringToFront();
            }
            if (!this.IsDisposed)
            {
                this.Location = _savedDlgLoc;
                this.Opacity = 1.0;
                this.BringToFront();
            }
        }

        private void SaveAndFinishCapture(Bitmap bmp, string prefix)
        {
            if (bmp == null)
            {
                RestoreWindowsAfterCapture();
                return;
            }

            try
            {
                if (_chkCopyToClipboard.Checked)
                {
                    try { Clipboard.SetImage(bmp); } catch { }
                }

                string picDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                    "LightView_截圖");
                if (!Directory.Exists(picDir))
                    Directory.CreateDirectory(picDir);

                string outPath = Path.Combine(picDir, string.Format("{0}_{1}.png", prefix, DateTime.Now.ToString("yyyyMMdd_HHmmss")));
                bmp.Save(outPath, ImageFormat.Png);
                SavedScreenshotPath = outPath;

                RestoreWindowsAfterCapture();
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            finally
            {
                bmp.Dispose();
            }
        }

        private void RunFullScreenCapture()
        {
            HideWindowsBeforeCapture();
            Bitmap fullBmp = ScrollingStitchEngine.CaptureFullScreen();
            SaveAndFinishCapture(fullBmp, "全螢幕截圖");
        }

        private void RunRegionCapture()
        {
            HideWindowsBeforeCapture();
            using (Bitmap fullBmp = ScrollingStitchEngine.CaptureFullScreen())
            using (RegionSelectorOverlayForm overlay = new RegionSelectorOverlayForm(
                fullBmp,
                "✂️ 區域截圖：請按住滑鼠左鍵拖曳框選要截圖的範圍（放開即完成，按 Esc 取消）"))
            {
                if (overlay.ShowDialog() == DialogResult.OK && overlay.CroppedResult != null)
                {
                    SaveAndFinishCapture(new Bitmap(overlay.CroppedResult), "區域截圖");
                }
                else
                {
                    RestoreWindowsAfterCapture();
                    this.Show();
                }
            }
        }

        private void RunScrollingLongCapture()
        {
            int maxPages = (int)_numMaxPages.Value;
            HideWindowsBeforeCapture();

            Rectangle targetRect = Rectangle.Empty;
            using (Bitmap fullBmp = ScrollingStitchEngine.CaptureFullScreen())
            using (RegionSelectorOverlayForm overlay = new RegionSelectorOverlayForm(
                fullBmp,
                "📜 網頁捲動長截圖：請框選「網頁或視窗中間會捲動的內容區域」（避開頂部固定工具列）"))
            {
                if (overlay.ShowDialog() == DialogResult.OK)
                {
                    targetRect = overlay.SelectedRegion;
                }
            }

            if (targetRect.Width < 40 || targetRect.Height < 40)
            {
                RestoreWindowsAfterCapture();
                this.Show();
                return;
            }

            // Wait 200ms for overlay to disappear completely before capturing Frame 0
            Application.DoEvents();
            Thread.Sleep(220);

            Bitmap stitchedLongBmp = ScrollingStitchEngine.RunAutoScrollCaptureAndStitch(targetRect, maxPages);
            SaveAndFinishCapture(stitchedLongBmp, "網頁捲動長截圖");
        }
    }
}
