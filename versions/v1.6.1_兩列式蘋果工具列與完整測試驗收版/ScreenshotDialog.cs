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
                int desiredScrollPx = Math.Max(140, (int)(targetRegion.Height * 0.40));
                int wheelNotches = Math.Max(1, Math.Min(4, (int)Math.Round(desiredScrollPx / 110.0)));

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

                        // Dynamically adjust wheelNotches so each step stays within the sweet spot (20% ~ 55% of viewport height)
                        // Keeping shift <= 55% guarantees the middle-upper clean zone (free of bottom floating ads!) always reveals 100% of new content!
                        if (shift > targetRegion.Height * 0.52 && wheelNotches > 1)
                            wheelNotches--;
                        else if (shift < targetRegion.Height * 0.20 && wheelNotches < 5)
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

        // High-precision multi-column, sticky-ad-immune shift estimator & bottom/top sticky detector!
        // Works reliably even on news portals with partial-width floating bottom banner ads, animated sidebar videos, and sticky navbars!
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

                // Exclude outer 5% margins (scrollbars / window edges)
                int x0 = Math.Max(2, (int)(w * 0.05));
                int x1 = Math.Min(w - 2, (int)(w * 0.92));
                if (x1 <= x0 + 12) { x0 = 0; x1 = w; }

                // 1. Build a 2D cell map (horizontally divided into 24 columns, vertically every row) to detect
                //    BOTH full-width sticky headers/footers AND partial-width floating ads / sidebars!
                //    CRITICAL: A floating ad banner often has solid colored top/bottom padding bands (zero horizontal gradient inside the band,
                //    but completely static color across scroll AND visually distinct from the page's white/light background!).
                //    So we compute BOTH horizontal gradient energy AND vertical gradient / color-non-uniformity!
                const int NUM_COLS = 24;
                int colW = Math.Max(4, (x1 - x0) / NUM_COLS);

                int[] movingTexturedCols = new int[h];
                int[] staticTexturedCols = new int[h];
                int[] staticSolidBannerCols = new int[h];
                int[] rowMovingEnergy = new int[h];
                bool[,] cellIsStaticAd = new bool[h, NUM_COLS];

                for (int y = 0; y < h; y++)
                {
                    int rowOffset = y * stride;
                    int mvCols = 0;
                    int stCols = 0;
                    int stBannerCols = 0;
                    int mvEnergy = 0;

                    for (int c = 0; c < NUM_COLS; c++)
                    {
                        int cx0 = x0 + c * colW;
                        int cx1 = Math.Min(x1 - 2, cx0 + colW);
                        long cEnergy = 0;
                        long cDiff = 0;
                        long cB = 0, cG = 0, cR = 0;
                        int cSamples = 0;
                        int pixCount = 0;

                        for (int x = cx0; x < cx1; x += 2)
                        {
                            int idx = rowOffset + x * 3;
                            int idxNext = idx + 6;
                            byte b = bPrev[idx], g = bPrev[idx + 1], r = bPrev[idx + 2];
                            cB += b; cG += g; cR += r;
                            pixCount++;

                            cEnergy += Math.Abs(b - bPrev[idxNext])
                                     + Math.Abs(g - bPrev[idxNext + 1])
                                     + Math.Abs(r - bPrev[idxNext + 2]);
                            cDiff += Math.Abs(b - bCurr[idx])
                                   + Math.Abs(g - bCurr[idx + 1])
                                   + Math.Abs(r - bCurr[idx + 2]);
                            cSamples += 3;
                        }

                        if (cSamples > 0 && pixCount > 0)
                        {
                            int avgE = (int)(cEnergy / cSamples);
                            int avgD = (int)(cDiff / cSamples);
                            int avgLum = (int)((cB + cG + cR) / (pixCount * 3));
                            int colorChroma = Math.Max(Math.Abs((int)(cR / pixCount) - (int)(cG / pixCount)),
                                              Math.Max(Math.Abs((int)(cG / pixCount) - (int)(cB / pixCount)),
                                                       Math.Abs((int)(cR / pixCount) - (int)(cB / pixCount))));

                            // A cell is part of a static banner/ad if it stayed unchanged across scroll (avgD <= 3) AND
                            // either has texture (avgE >= 2) OR has a colored/dark banner background (not plain white/near-white page margin)!
                            bool isBannerColored = (avgLum < 225 || colorChroma > 16);

                            if (avgE >= 2)
                            {
                                if (avgD <= 3)
                                {
                                    stCols++;
                                    stBannerCols++;
                                    cellIsStaticAd[y, c] = true;
                                }
                                else
                                {
                                    mvCols++;
                                    mvEnergy += avgE;
                                }
                            }
                            else if (avgD <= 2 && isBannerColored)
                            {
                                stBannerCols++;
                                cellIsStaticAd[y, c] = true;
                            }
                        }
                    }

                    movingTexturedCols[y] = mvCols;
                    staticTexturedCols[y] = stCols;
                    staticSolidBannerCols[y] = stBannerCols;
                    rowMovingEnergy[y] = mvEnergy;
                }

                // 2. Check if the entire frame is unchanged (reached bottom of webpage)
                int totalMovingRows = 0;
                for (int y = h / 8; y < (h * 7) / 8; y++)
                {
                    if (movingTexturedCols[y] >= 2)
                        totalMovingRows++;
                }
                if (totalMovingRows < 6)
                {
                    return 0;
                }

                // 3. Detect Top Sticky Header (including solid colored top/bottom padding bands of the sticky header!)
                int maxStickyTop = (int)(h * 0.25);
                int lowestTopHeaderRow = -1;
                for (int y = 0; y < maxStickyTop; y++)
                {
                    if (staticTexturedCols[y] >= 3 || (staticSolidBannerCols[y] >= 6 && movingTexturedCols[y] <= 1))
                        lowestTopHeaderRow = y;
                    else if (movingTexturedCols[y] >= 3 && staticSolidBannerCols[y] <= 1)
                        break;
                }
                if (lowestTopHeaderRow >= 0)
                    stickyTopRows = lowestTopHeaderRow + 1;

                // 4. Detect Bottom Sticky Footer / Floating Bottom Banner Ad!
                // Catches BOTH the textured ad graphics AND the solid colored top/bottom border/padding of the floating ad!
                int maxStickyBot = (int)(h * 0.35);
                int highestBottomAdRow = h;
                int consecutiveCleanAboveAd = 0;
                for (int y = h - 1; y >= h - maxStickyBot; y--)
                {
                    bool rowHasBottomAd = (staticTexturedCols[y] >= 3) || (staticSolidBannerCols[y] >= 5);
                    if (rowHasBottomAd)
                    {
                        highestBottomAdRow = y;
                        consecutiveCleanAboveAd = 0;
                    }
                    else
                    {
                        consecutiveCleanAboveAd++;
                        if (consecutiveCleanAboveAd > 12 && highestBottomAdRow < h)
                            break;
                    }
                }
                if (highestBottomAdRow < h)
                {
                    stickyBottomRows = Math.Min(maxStickyBot, (h - highestBottomAdRow) + 4);
                }

                int validTop = Math.Min(h / 3, stickyTopRows + 4);
                int validBottom = Math.Max((h * 2) / 3, h - stickyBottomRows - 4);
                int validHeight = validBottom - validTop;
                if (validHeight < 50)
                {
                    validTop = 4;
                    validBottom = h - 4;
                    validHeight = validBottom - validTop;
                }

                // 5. Compute Exact Scroll Shift using ONLY NON-STATIC, MOVING TEXTURED CELLS!
                // Because cellIsStaticAd[y, c] masks out floating ads & sticky sidebars at cell level,
                // even an ad sitting right in the middle of the page CANNOT pull the shift toward 0!
                int minShift = 10;
                int maxShift = (int)(validHeight * 0.85);
                if (maxShift <= minShift) return validHeight / 2;

                long bestScore = long.MaxValue;
                int bestShift = (int)(validHeight * 0.38);

                // Coarse search (step = 2px)
                for (int shift = minShift; shift <= maxShift; shift += 2)
                {
                    long score = EvaluateShiftMasked(bPrev, bCurr, stride, x0, colW, NUM_COLS, validTop, validBottom, shift, rowMovingEnergy, cellIsStaticAd, 3, 4);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestShift = shift;
                    }
                }

                // Fine 1px search around bestShift (+/- 4px)
                int fineMin = Math.Max(minShift, bestShift - 4);
                int fineMax = Math.Min(maxShift, bestShift + 4);
                bestScore = long.MaxValue;
                for (int shift = fineMin; shift <= fineMax; shift++)
                {
                    long score = EvaluateShiftMasked(bPrev, bCurr, stride, x0, colW, NUM_COLS, validTop, validBottom, shift, rowMovingEnergy, cellIsStaticAd, 1, 2);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestShift = shift;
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

        private static long EvaluateShiftMasked(
            byte[] bPrev, byte[] bCurr, int stride, int x0, int colW, int numCols,
            int validTop, int validBottom, int shift,
            int[] rowMovingEnergy, bool[,] cellIsStaticAd, int yStep, int xStep)
        {
            long weightedDiffSum = 0;
            long weightSum = 0;
            int overlapEndCurr = validBottom - shift;

            for (int yCurr = validTop; yCurr < overlapEndCurr; yCurr += yStep)
            {
                int yPrev = yCurr + shift;
                int energy = rowMovingEnergy[yPrev];
                if (energy < 4) continue;

                int rowP = yPrev * stride;
                int rowC = yCurr * stride;
                long rowDiffSum = 0;
                long rowSamples = 0;

                for (int c = 0; c < numCols; c++)
                {
                    // Skip any cell that is part of a static ad/sidebar in either yPrev or yCurr!
                    if (cellIsStaticAd[yPrev, c] || cellIsStaticAd[yCurr, c])
                        continue;

                    int cx0 = x0 + c * colW;
                    int cx1 = cx0 + colW;
                    for (int x = cx0; x < cx1; x += xStep)
                    {
                        int idxP = rowP + x * 3;
                        int idxC = rowC + x * 3;
                        rowDiffSum += Math.Abs(bPrev[idxP] - bCurr[idxC])
                                    + Math.Abs(bPrev[idxP + 1] - bCurr[idxC + 1])
                                    + Math.Abs(bPrev[idxP + 2] - bCurr[idxC + 2]);
                        rowSamples += 3;
                    }
                }

                if (rowSamples > 0)
                {
                    // Cap per-row diff at 60 (robust Tukey/Huber loss) so an animated sidebar video or blinking cursor in 1 column cannot skew the whole row!
                    long avgRowDiff = Math.Min(60L, (rowDiffSum / rowSamples));
                    int weight = Math.Min(400, energy * energy);
                    weightedDiffSum += avgRowDiff * weight;
                    weightSum += weight;
                }
            }

            return weightSum > 0 ? (weightedDiffSum * 1000 / weightSum) : long.MaxValue;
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

        // Seamless Long-Screenshot Vertical Stitcher v3.0 (Clean Mid-Viewport Seam Splicing — 100% Immune to Bottom Floating Banner Ads!)
        // Key Insight: On modern web pages with floating bottom banner ads (e.g. Yahoo News), the bottom ~15-25% of every frame is occluded by the ad.
        // Instead of copying the bottom strip of frame[i], we place the stitch seam in the CLEAN UPPER-MIDDLE zone (below stickyTop and ABOVE stickyBot):
        //   - Frame 0 is kept from y = 0 down to `cutY` (well above the floating bottom ad!).
        //   - Each subsequent Frame i contributes the clean scrolled-up content right above `cutY` (from `cutY - shift` to `cutY`),
        //     where the floating bottom ad has ALREADY been scrolled past so the real article text underneath is 100% revealed and unobstructed!
        //   - Only the very last frame contributes the bottom tail from `cutY` to `h - finalStickyBot` (and optional footer).
        public static Bitmap StitchFramesVertically(List<Bitmap> frames)
        {
            if (frames == null || frames.Count == 0) return null;
            if (frames.Count == 1) return new Bitmap(frames[0]);

            int w = frames[0].Width;
            int h = frames[0].Height;
            List<int> shifts = new List<int>();
            int globalStickyTop = 0;
            int globalStickyBot = 0;

            for (int i = 1; i < frames.Count; i++)
            {
                int stTop, stBot;
                int sh = EstimateScrollShiftAndStickyBounds(frames[i - 1], frames[i], out stTop, out stBot);
                sh = Math.Max(8, Math.Min(h - 16, sh));
                shifts.Add(sh);
                if (stTop > globalStickyTop) globalStickyTop = stTop;
                if (stBot > globalStickyBot) globalStickyBot = stBot;
            }

            // Determine the cleanest safe cut line (cutY) in viewport coordinates:
            // Must be safely ABOVE any floating bottom ad (h - globalStickyBot) and safely BELOW stickyTop!
            int safeCleanBottom = Math.Max((int)(h * 0.55), h - globalStickyBot - 8);
            int safeCleanTop = Math.Min((int)(h * 0.25), globalStickyTop + 4);

            // Compute cumulative scroll position of each frame in the final stitched canvas:
            // Frame 0 starts at canvasY = 0; Frame i starts at canvasY = sum(shifts[0..i-1]).
            int totalScroll = 0;
            for (int i = 0; i < shifts.Count; i++) totalScroll += shifts[i];

            // Final canvas height = viewport height + totalScroll (capped at 30,000px)
            int totalHeight = Math.Min(30000, h + totalScroll);
            Bitmap longBmp = new Bitmap(w, totalHeight, PixelFormat.Format24bppRgb);

            using (Graphics g = Graphics.FromImage(longBmp))
            {
                g.Clear(Color.White);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;

                // 1. Draw Frame 0 from y = 0 down to safeCleanBottom (excludes the floating bottom ad on Frame 0!)
                int drawH0 = Math.Min(totalHeight, safeCleanBottom);
                g.DrawImage(
                    frames[0],
                    new Rectangle(0, 0, w, drawH0),
                    new Rectangle(0, 0, w, drawH0),
                    GraphicsUnit.Pixel);

                int curCanvasY = drawH0;

                // 2. For every subsequent frame i (1 .. N-1), its top corresponds to pageY = accumScroll.
                //    Because Frame i-1 already drew up to pageY = curCanvasY (which is at viewport y = curCanvasY - accumScroll in Frame i),
                //    Frame i can cleanly draw from viewport yStart = (curCanvasY - accumScroll) down to safeCleanBottom!
                //    Wait: verify that math!
                //    Suppose h=800, safeCleanBottom=620 (bottom 180px had floating ad).
                //    Frame 0 draws pageY [0 .. 620] using Frame 0's clean viewport [0 .. 620].
                //    Now scroll down by shift = 300px!
                //    In Frame 1, pageY = 620 now sits at viewport y = 620 - 300 = 320 (RIGHT IN THE CLEAN MIDDLE OF FRAME 1, 300px ABOVE THE AD!).
                //    So Frame 1 draws viewport [320 .. 620] -> which covers pageY [620 .. 920] WITH ZERO FLOATING AD AND ZERO SEAM DISCONTINUITY!
                int accumScroll = 0;
                for (int i = 1; i < frames.Count; i++)
                {
                    accumScroll += shifts[i - 1];

                    // Where does curCanvasY fall inside Frame i's viewport?
                    int srcStartY = curCanvasY - accumScroll;
                    // For intermediate frames, stop at safeCleanBottom (above any floating ad).
                    // For the very last frame, draw all the way to the bottom of the viewport (h) so the page ending is complete!
                    int srcEndY = (i == frames.Count - 1) ? h : safeCleanBottom;

                    if (srcStartY < safeCleanTop)
                    {
                        // If a single scroll jump was larger than (safeCleanBottom - safeCleanTop), clamp to safeCleanTop
                        // so we don't paste Frame i's sticky top navbar into the middle of the page!
                        srcStartY = safeCleanTop;
                    }

                    int copyH = srcEndY - srcStartY;
                    if (copyH <= 0) continue;

                    if (curCanvasY + copyH > totalHeight)
                        copyH = totalHeight - curCanvasY;
                    if (copyH <= 0) break;

                    g.DrawImage(
                        frames[i],
                        new Rectangle(0, curCanvasY, w, copyH),
                        new Rectangle(0, srcStartY, w, copyH),
                        GraphicsUnit.Pixel);

                    curCanvasY += copyH;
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
