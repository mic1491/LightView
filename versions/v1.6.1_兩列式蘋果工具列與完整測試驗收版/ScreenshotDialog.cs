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

    // Smart Pixel Overlap Stitcher & Auto-Scroll Long Screenshot Engine
    public static class ScrollingStitchEngine
    {
        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, int dx, int dy, int dwData, UIntPtr dwExtraInfo);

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

        // Captures a scrolling webpage / window inside 'targetRegion' by sending mouse wheel down events and stitching overlap bands
        public static Bitmap RunAutoScrollCaptureAndStitch(Rectangle targetRegion, int maxPages)
        {
            List<Bitmap> frames = new List<Bitmap>();
            FloatingScrollCaptureBar bar = new FloatingScrollCaptureBar();
            bar.Show();
            Application.DoEvents();

            try
            {
                int centerX = targetRegion.Left + targetRegion.Width / 2;
                int centerY = targetRegion.Top + targetRegion.Height / 2;
                SetCursorPos(centerX, centerY);
                Thread.Sleep(180);

                // Frame 0
                frames.Add(CaptureRegion(targetRegion));
                bar.UpdateCount(1);

                int noMoveStreak = 0;
                for (int page = 1; page < maxPages; page++)
                {
                    if (bar.StopClicked || (Control.ModifierKeys & Keys.Escape) == Keys.Escape)
                        break;

                    // Scroll down ~4 notches (-480 wheel units)
                    SetCursorPos(centerX, centerY);
                    for (int n = 0; n < 4; n++)
                    {
                        mouse_event(MOUSEEVENTF_WHEEL, 0, 0, -120, UIntPtr.Zero);
                        Thread.Sleep(45);
                    }

                    // Wait for browser smooth scrolling to settle
                    for (int w = 0; w < 8; w++)
                    {
                        Thread.Sleep(45);
                        Application.DoEvents();
                        if (bar.StopClicked) break;
                    }

                    Bitmap nextBmp = CaptureRegion(targetRegion);
                    int shift = EstimateScrollShift(frames[frames.Count - 1], nextBmp);
                    if (shift <= 8)
                    {
                        // Page did not move (reached bottom of webpage!)
                        nextBmp.Dispose();
                        noMoveStreak++;
                        if (noMoveStreak >= 2) break;
                    }
                    else
                    {
                        noMoveStreak = 0;
                        frames.Add(nextBmp);
                        bar.UpdateCount(frames.Count);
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

        // Fast LockBits vertical template matcher to find how many pixels frame 'curr' scrolled down relative to 'prev'
        private static int EstimateScrollShift(Bitmap prev, Bitmap curr)
        {
            int w = prev.Width;
            int h = prev.Height;
            if (h < 80 || w < 80) return h / 2;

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

                // First check if the two frames are almost identical (0 scroll movement at bottom of page)
                long sameDiff = ComputeBandDiff(bPrev, bCurr, stride, w, h / 4, h / 4, h / 2);
                if (sameDiff < 3) return 0;

                // Take a reference horizontal strip near the lower-middle of 'prev' (yRef = 72% of height, stripH = 28px)
                int yRef = (int)(h * 0.72);
                int stripH = Math.Min(28, h - yRef - 4);
                if (stripH < 8) return h / 2;

                int minShift = 16;
                int maxShift = (int)(h * 0.85);
                long bestScore = long.MaxValue;
                int bestShift = (int)(h * 0.45);

                for (int shift = minShift; shift <= maxShift; shift += 2)
                {
                    int yTarget = yRef - shift;
                    if (yTarget < 4) break;
                    long score = ComputeBandDiff(bPrev, bCurr, stride, w, yRef, yTarget, stripH);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestShift = shift;
                    }
                }

                // Refine +/- 1px around bestShift
                for (int delta = -1; delta <= 1; delta += 2)
                {
                    int shift = bestShift + delta;
                    int yTarget = yRef - shift;
                    if (shift >= minShift && yTarget >= 4)
                    {
                        long score = ComputeBandDiff(bPrev, bCurr, stride, w, yRef, yTarget, stripH);
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestShift = shift;
                        }
                    }
                }

                // If best match error is too high (e.g. dynamic video or non-overlapping jump), fallback to 45% height
                if (bestScore > 38)
                    return (int)(h * 0.48);

                return bestShift;
            }
            finally
            {
                prev.UnlockBits(dPrev);
                curr.UnlockBits(dCurr);
            }
        }

        private static long ComputeBandDiff(byte[] bPrev, byte[] bCurr, int stride, int w, int yPrev, int yCurr, int bandH)
        {
            // Ignore left 10% and right 12% (to avoid scrollbars and fixed side borders)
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

        private static Bitmap StitchFramesVertically(List<Bitmap> frames)
        {
            if (frames == null || frames.Count == 0) return null;
            if (frames.Count == 1) return new Bitmap(frames[0]);

            int w = frames[0].Width;
            int h = frames[0].Height;
            List<int> shifts = new List<int>();
            int totalHeight = h;

            for (int i = 1; i < frames.Count; i++)
            {
                int sh = EstimateScrollShift(frames[i - 1], frames[i]);
                sh = Math.Max(12, Math.Min(h, sh));
                shifts.Add(sh);
                totalHeight += sh;
            }

            // Cap maximum height at 24,000px to avoid GDI+ memory limits
            totalHeight = Math.Min(24000, totalHeight);
            Bitmap longBmp = new Bitmap(w, totalHeight, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(longBmp))
            {
                g.Clear(Color.White);
                g.DrawImage(frames[0], 0, 0, w, h);

                int curY = h;
                for (int i = 1; i < frames.Count; i++)
                {
                    int sh = shifts[i - 1];
                    if (curY + sh > totalHeight)
                        sh = totalHeight - curY;
                    if (sh <= 0) break;

                    // Copy the bottom 'sh' pixels of frames[i] (from y = h - sh to h) onto curY
                    Rectangle srcRect = new Rectangle(0, h - sh, w, sh);
                    Rectangle dstRect = new Rectangle(0, curY, w, sh);
                    g.DrawImage(frames[i], dstRect, srcRect, GraphicsUnit.Pixel);
                    curY += sh;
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
                Maximum = 35,
                Value = 12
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
