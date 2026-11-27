using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace LightView
{
    public enum AnnotateToolKind
    {
        Rectangle = 0,
        Arrow = 1,
        Freehand = 2,
        Mosaic = 3,
        Text = 4,
        Crop = 5
    }

    // Complete Screenshot/Photo Annotation, Privacy Mosaic & Aspect-Ratio Crop Studio
    public class PhotoAnnotateAndCropDialog : Form
    {
        private Bitmap _workingBmp;
        private Stack<Bitmap> _undoStack = new Stack<Bitmap>();
        private AnnotateToolKind _activeTool = AnnotateToolKind.Rectangle;
        private Color _activeColor = Color.FromArgb(239, 68, 68); // Crisp Apple Red
        private int _strokeWidth = 4;
        private int _mosaicBlockSize = 14;
        private float _cropAspectRatio = 0f; // 0 = Free, 1.777 = 16:9, 1.333 = 4:3, 1.0 = 1:1, 0.75 = 3:4

        // Canvas interaction
        private DoubleBufferedPanel _canvas;
        private RectangleF _imgDrawRect;
        private bool _isDrawing = false;
        private Point _startImgPt;
        private Point _currImgPt;
        private List<Point> _freehandPts = new List<Point>();

        // UI Controls
        private AppleButton[] _toolBtns;
        private ComboBox _cbColor;
        private ComboBox _cbStroke;
        private ComboBox _cbCropRatio;
        private Label _lblStatus;

        public string SavedFilePath { get; private set; }
        public Bitmap ResultBitmapCopy { get; private set; }

        public PhotoAnnotateAndCropDialog(Bitmap sourceBitmap, string sourceFilePath)
        {
            _workingBmp = new Bitmap(sourceBitmap);
            InitializeComponent(sourceFilePath);
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
            UpdateToolButtonHighlight();
        }

        private void InitializeComponent(string sourceFilePath)
        {
            this.Text = "✏️ 標註 · 個資馬賽克 · 自由裁切工作室 — LightView";
            this.Size = new Size(1120, 740);
            this.MinimumSize = new Size(920, 620);
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.25f);
            this.KeyPreview = true;
            this.KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.Z) { UndoLastAction(); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.C) { CopyToClipboardAction(); e.Handled = true; }
            };

            // Top Annotation Toolbar
            Panel topBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 58,
                BackColor = Color.White,
                Padding = new Padding(12, 10, 12, 10)
            };
            topBar.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(p, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
            };

            string[] toolNames = new string[] { "⬜ 紅框", "➔ 箭頭", "✏️ 畫筆", "🏁 馬賽克", "🔤 文字", "✂️ 裁切" };
            _toolBtns = new AppleButton[toolNames.Length];
            int x = 14;
            for (int i = 0; i < toolNames.Length; i++)
            {
                int idx = i;
                AppleButton b = new AppleButton
                {
                    Text = toolNames[i],
                    Location = new Point(x, 12),
                    Size = new Size(78, 34),
                    CornerRadius = 9f,
                    Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold)
                };
                b.Click += (s, e) =>
                {
                    _activeTool = (AnnotateToolKind)idx;
                    UpdateToolButtonHighlight();
                    _cbCropRatio.Visible = (_activeTool == AnnotateToolKind.Crop);
                };
                _toolBtns[i] = b;
                topBar.Controls.Add(b);
                x += 83;
            }

            x += 8;
            _cbColor = new ComboBox { Location = new Point(x, 16), Size = new Size(84, 26), DropDownStyle = ComboBoxStyle.DropDownList };
            _cbColor.Items.AddRange(new object[] { "🔴 紅色", "🟡 黃色", "🔵 蘋果藍", "🟢 綠色", "⚫ 黑色", "⚪ 白色" });
            _cbColor.SelectedIndex = 0;
            _cbColor.SelectedIndexChanged += (s, e) =>
            {
                Color[] cols = new Color[]
                {
                    Color.FromArgb(239, 68, 68),
                    Color.FromArgb(250, 204, 21),
                    Color.FromArgb(0, 122, 255),
                    Color.FromArgb(34, 197, 94),
                    Color.FromArgb(15, 23, 42),
                    Color.White
                };
                _activeColor = cols[_cbColor.SelectedIndex];
            };
            topBar.Controls.Add(_cbColor);
            x += 90;

            _cbStroke = new ComboBox { Location = new Point(x, 16), Size = new Size(76, 26), DropDownStyle = ComboBoxStyle.DropDownList };
            _cbStroke.Items.AddRange(new object[] { "細 (2px)", "中 (4px)", "粗 (7px)", "特粗 (11px)" });
            _cbStroke.SelectedIndex = 1;
            _cbStroke.SelectedIndexChanged += (s, e) =>
            {
                int[] w = new int[] { 2, 4, 7, 11 };
                int[] m = new int[] { 10, 14, 20, 28 };
                _strokeWidth = w[_cbStroke.SelectedIndex];
                _mosaicBlockSize = m[_cbStroke.SelectedIndex];
            };
            topBar.Controls.Add(_cbStroke);
            x += 82;

            _cbCropRatio = new ComboBox { Location = new Point(x, 16), Size = new Size(106, 26), DropDownStyle = ComboBoxStyle.DropDownList, Visible = false };
            _cbCropRatio.Items.AddRange(new object[] { "自由比例", "16:9 寬螢幕", "4:3 標準", "1:1 正方形", "3:4 直向", "證件照 (7:9)" });
            _cbCropRatio.SelectedIndex = 0;
            _cbCropRatio.SelectedIndexChanged += (s, e) =>
            {
                float[] ratios = new float[] { 0f, 16f / 9f, 4f / 3f, 1f, 3f / 4f, 7f / 9f };
                _cropAspectRatio = ratios[_cbCropRatio.SelectedIndex];
            };
            topBar.Controls.Add(_cbCropRatio);

            AppleButton btnUndo = new AppleButton
            {
                Text = "↩ 復原",
                Size = new Size(76, 34),
                CornerRadius = 9f,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            btnUndo.Click += (s, e) => UndoLastAction();

            AppleButton btnCopy = new AppleButton
            {
                Text = "📋 複製",
                Size = new Size(78, 34),
                CornerRadius = 9f,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            btnCopy.Click += (s, e) => CopyToClipboardAction();

            AppleButton btnSave = new AppleButton
            {
                Text = "💾 儲存圖片",
                Size = new Size(106, 34),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                CornerRadius = 9f,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            btnSave.Click += (s, e) => SaveAnnotatedImage(sourceFilePath);

            topBar.Controls.AddRange(new Control[] { btnUndo, btnCopy, btnSave });
            Action layoutTopRight = () =>
            {
                btnSave.Location = new Point(topBar.ClientSize.Width - 14 - btnSave.Width, 12);
                btnCopy.Location = new Point(btnSave.Left - 8 - btnCopy.Width, 12);
                btnUndo.Location = new Point(btnCopy.Left - 8 - btnUndo.Width, 12);
            };
            topBar.Resize += (s, e) => layoutTopRight();

            // Bottom Status Bar
            Panel botBar = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = Color.White };
            botBar.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(p, 0, 0, botBar.Width, 0);
            };
            _lblStatus = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(14, 0, 0, 0),
                ForeColor = AppleTheme.TextSecondary,
                Font = new Font("Microsoft JhengHei UI", 8.5f),
                Text = string.Format("目前尺寸：{0} × {1} px   ·   拖曳繪製標註或馬賽克打碼；按 Ctrl+Z 復原，Ctrl+C 複製直接貼到 LINE", _workingBmp.Width, _workingBmp.Height)
            };
            botBar.Controls.Add(_lblStatus);

            // Center Canvas
            _canvas = new DoubleBufferedPanel { Dock = DockStyle.Fill, BackColor = AppleTheme.BgCanvas, Cursor = Cursors.Cross };
            _canvas.Paint += Canvas_Paint;
            _canvas.MouseDown += Canvas_MouseDown;
            _canvas.MouseMove += Canvas_MouseMove;
            _canvas.MouseUp += Canvas_MouseUp;

            this.Controls.Add(_canvas);
            this.Controls.Add(botBar);
            this.Controls.Add(topBar);
            botBar.SendToBack();
            topBar.SendToBack();
            layoutTopRight();
        }

        private void UpdateToolButtonHighlight()
        {
            for (int i = 0; i < _toolBtns.Length; i++)
            {
                bool active = ((int)_activeTool == i);
                _toolBtns[i].IsPrimary = active;
                _toolBtns[i].BaseColor = active ? AppleTheme.AccentBlue : AppleTheme.BgPill;
                _toolBtns[i].HoverColor = active ? AppleTheme.AccentBlueHover : AppleTheme.BgPillHover;
                _toolBtns[i].Invalidate();
            }
        }

        private void PushUndoSnapshot()
        {
            if (_undoStack.Count >= 18)
            {
                // Keep memory bounded
                Bitmap[] arr = _undoStack.ToArray();
                _undoStack.Clear();
                for (int i = Math.Min(arr.Length - 1, 14); i >= 0; i--)
                    _undoStack.Push(arr[i]);
            }
            _undoStack.Push(new Bitmap(_workingBmp));
        }

        private void UndoLastAction()
        {
            if (_undoStack.Count == 0) return;
            Bitmap prev = _undoStack.Pop();
            _workingBmp.Dispose();
            _workingBmp = prev;
            _lblStatus.Text = string.Format("已復原一步  ·  目前尺寸：{0} × {1} px", _workingBmp.Width, _workingBmp.Height);
            _canvas.Invalidate();
        }

        private Point CanvasToImagePoint(Point pt)
        {
            if (_imgDrawRect.Width <= 1 || _imgDrawRect.Height <= 1) return Point.Empty;
            float rx = (pt.X - _imgDrawRect.X) / _imgDrawRect.Width;
            float ry = (pt.Y - _imgDrawRect.Y) / _imgDrawRect.Height;
            int ix = (int)Math.Round(Math.Max(0f, Math.Min(1f, rx)) * (_workingBmp.Width - 1));
            int iy = (int)Math.Round(Math.Max(0f, Math.Min(1f, ry)) * (_workingBmp.Height - 1));
            return new Point(ix, iy);
        }

        private PointF ImageToCanvasPoint(Point imgPt)
        {
            float cx = _imgDrawRect.X + ((float)imgPt.X / Math.Max(1, _workingBmp.Width)) * _imgDrawRect.Width;
            float cy = _imgDrawRect.Y + ((float)imgPt.Y / Math.Max(1, _workingBmp.Height)) * _imgDrawRect.Height;
            return new PointF(cx, cy);
        }

        private Rectangle MakeNormalizedRect(Point a, Point b, float aspectRatio)
        {
            int x1 = a.X, y1 = a.Y, x2 = b.X, y2 = b.Y;
            if (aspectRatio > 0.01f)
            {
                int dx = x2 - x1;
                int dy = y2 - y1;
                int w = Math.Abs(dx);
                int h = (int)Math.Round(w / aspectRatio);
                y2 = y1 + (dy >= 0 ? h : -h);
            }
            int left = Math.Max(0, Math.Min(x1, x2));
            int top = Math.Max(0, Math.Min(y1, y2));
            int right = Math.Min(_workingBmp.Width, Math.Max(x1, x2));
            int bottom = Math.Min(_workingBmp.Height, Math.Max(y1, y2));
            return new Rectangle(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
        }

        private void Canvas_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Point imgPt = CanvasToImagePoint(e.Location);

            if (_activeTool == AnnotateToolKind.Text)
            {
                string txt = PromptForText("請輸入要加在圖片上的文字標註：");
                if (!string.IsNullOrWhiteSpace(txt))
                {
                    PushUndoSnapshot();
                    float fontScale = Math.Max(18f, (_workingBmp.Width / 42f) * (_strokeWidth / 4f));
                    using (Graphics g = Graphics.FromImage(_workingBmp))
                    using (Font f = new Font("Microsoft JhengHei UI", fontScale, FontStyle.Bold))
                    using (SolidBrush shadow = new SolidBrush(Color.FromArgb(180, 0, 0, 0)))
                    using (SolidBrush fg = new SolidBrush(_activeColor))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        g.DrawString(txt, f, shadow, imgPt.X + 2, imgPt.Y + 2);
                        g.DrawString(txt, f, fg, imgPt.X, imgPt.Y);
                    }
                    _canvas.Invalidate();
                }
                return;
            }

            _isDrawing = true;
            _startImgPt = imgPt;
            _currImgPt = imgPt;
            _freehandPts.Clear();
            _freehandPts.Add(imgPt);
            _canvas.Invalidate();
        }

        private void Canvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDrawing) return;
            _currImgPt = CanvasToImagePoint(e.Location);
            if (_activeTool == AnnotateToolKind.Freehand)
                _freehandPts.Add(_currImgPt);
            _canvas.Invalidate();
        }

        private void Canvas_MouseUp(object sender, MouseEventArgs e)
        {
            if (!_isDrawing || e.Button != MouseButtons.Left) return;
            _isDrawing = false;
            _currImgPt = CanvasToImagePoint(e.Location);

            if (Math.Abs(_currImgPt.X - _startImgPt.X) < 4 && Math.Abs(_currImgPt.Y - _startImgPt.Y) < 4 && _activeTool != AnnotateToolKind.Freehand)
            {
                _canvas.Invalidate();
                return;
            }

            PushUndoSnapshot();

            float scaleStroke = Math.Max(_strokeWidth, _strokeWidth * (_workingBmp.Width / 900f));

            if (_activeTool == AnnotateToolKind.Crop)
            {
                Rectangle cropRect = MakeNormalizedRect(_startImgPt, _currImgPt, _cropAspectRatio);
                if (cropRect.Width >= 16 && cropRect.Height >= 16)
                {
                    Bitmap cropped = new Bitmap(cropRect.Width, cropRect.Height, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(cropped))
                        g.DrawImage(_workingBmp, new Rectangle(0, 0, cropRect.Width, cropRect.Height), cropRect, GraphicsUnit.Pixel);
                    _workingBmp.Dispose();
                    _workingBmp = cropped;
                    _lblStatus.Text = string.Format("✂️ 已裁切為：{0} × {1} px（可按 Ctrl+Z 復原）", _workingBmp.Width, _workingBmp.Height);
                }
            }
            else if (_activeTool == AnnotateToolKind.Mosaic)
            {
                Rectangle mRect = MakeNormalizedRect(_startImgPt, _currImgPt, 0f);
                ApplyPixelMosaic(_workingBmp, mRect, Math.Max(8, (int)(_mosaicBlockSize * Math.Max(1f, _workingBmp.Width / 1000f))));
            }
            else
            {
                using (Graphics g = Graphics.FromImage(_workingBmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    if (_activeTool == AnnotateToolKind.Rectangle)
                    {
                        Rectangle r = MakeNormalizedRect(_startImgPt, _currImgPt, 0f);
                        using (Pen p = new Pen(_activeColor, scaleStroke))
                            g.DrawRectangle(p, r);
                    }
                    else if (_activeTool == AnnotateToolKind.Arrow)
                    {
                        DrawCrispArrow(g, _startImgPt, _currImgPt, _activeColor, scaleStroke);
                    }
                    else if (_activeTool == AnnotateToolKind.Freehand && _freehandPts.Count > 1)
                    {
                        using (Pen p = new Pen(_activeColor, scaleStroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            g.DrawLines(p, _freehandPts.ToArray());
                    }
                }
            }

            _freehandPts.Clear();
            _canvas.Invalidate();
        }

        // Fast pure-C# pixelation mosaic engine for obscuring sensitive info (faces, plates, phone numbers)
        public static void ApplyPixelMosaic(Bitmap bmp, Rectangle area, int blockSize)
        {
            Rectangle r = Rectangle.Intersect(new Rectangle(0, 0, bmp.Width, bmp.Height), area);
            if (r.Width <= 0 || r.Height <= 0) return;

            int bs = Math.Max(4, blockSize);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = bd.Stride;
                byte[] buf = new byte[Math.Abs(stride) * bmp.Height];
                System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, buf, 0, buf.Length);

                for (int by = r.Top; by < r.Bottom; by += bs)
                {
                    int hLim = Math.Min(by + bs, r.Bottom);
                    for (int bx = r.Left; bx < r.Right; bx += bs)
                    {
                        int wLim = Math.Min(bx + bs, r.Right);
                        long sumB = 0, sumG = 0, sumR = 0;
                        int cnt = 0;
                        for (int y = by; y < hLim; y++)
                        {
                            int row = y * stride;
                            for (int x = bx; x < wLim; x++)
                            {
                                int idx = row + x * 4;
                                sumB += buf[idx];
                                sumG += buf[idx + 1];
                                sumR += buf[idx + 2];
                                cnt++;
                            }
                        }
                        if (cnt == 0) continue;
                        byte ab = (byte)(sumB / cnt), ag = (byte)(sumG / cnt), ar = (byte)(sumR / cnt);
                        for (int y = by; y < hLim; y++)
                        {
                            int row = y * stride;
                            for (int x = bx; x < wLim; x++)
                            {
                                int idx = row + x * 4;
                                buf[idx] = ab;
                                buf[idx + 1] = ag;
                                buf[idx + 2] = ar;
                            }
                        }
                    }
                }
                System.Runtime.InteropServices.Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        private static void DrawCrispArrow(Graphics g, PointF p1, PointF p2, Color col, float width)
        {
            using (Pen p = new Pen(col, width) { StartCap = LineCap.Round, EndCap = LineCap.Flat })
            {
                AdjustableArrowCap cap = new AdjustableArrowCap(Math.Max(4.5f, width * 1.15f), Math.Max(5.5f, width * 1.4f), true);
                p.CustomEndCap = cap;
                g.DrawLine(p, p1, p2);
            }
        }

        private void Canvas_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.Clear(AppleTheme.BgCanvas);

            int cw = _canvas.ClientSize.Width;
            int ch = _canvas.ClientSize.Height;
            float sc = Math.Min((float)(cw - 40) / _workingBmp.Width, (float)(ch - 40) / _workingBmp.Height);
            float dw = _workingBmp.Width * sc;
            float dh = _workingBmp.Height * sc;
            _imgDrawRect = new RectangleF((cw - dw) * 0.5f, (ch - dh) * 0.5f, dw, dh);

            using (SolidBrush sh = new SolidBrush(Color.FromArgb(24, 15, 23, 42)))
                g.FillRectangle(sh, _imgDrawRect.X + 4, _imgDrawRect.Y + 6, dw, dh);

            g.DrawImage(_workingBmp, _imgDrawRect);

            // Live drag preview overlay
            if (_isDrawing)
            {
                if (_activeTool == AnnotateToolKind.Freehand && _freehandPts.Count > 1)
                {
                    PointF[] pts = new PointF[_freehandPts.Count];
                    for (int i = 0; i < _freehandPts.Count; i++) pts[i] = ImageToCanvasPoint(_freehandPts[i]);
                    using (Pen p = new Pen(_activeColor, _strokeWidth) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawLines(p, pts);
                }
                else if (_activeTool == AnnotateToolKind.Arrow)
                {
                    DrawCrispArrow(g, ImageToCanvasPoint(_startImgPt), ImageToCanvasPoint(_currImgPt), _activeColor, _strokeWidth);
                }
                else
                {
                    Rectangle rImg = MakeNormalizedRect(_startImgPt, _currImgPt, _activeTool == AnnotateToolKind.Crop ? _cropAspectRatio : 0f);
                    PointF tl = ImageToCanvasPoint(new Point(rImg.Left, rImg.Top));
                    PointF br = ImageToCanvasPoint(new Point(rImg.Right, rImg.Bottom));
                    RectangleF rCan = new RectangleF(tl.X, tl.Y, Math.Max(1f, br.X - tl.X), Math.Max(1f, br.Y - tl.Y));

                    if (_activeTool == AnnotateToolKind.Mosaic)
                    {
                        using (SolidBrush mb = new SolidBrush(Color.FromArgb(95, 100, 116, 139)))
                        using (Pen mp = new Pen(Color.White, 1.5f) { DashStyle = DashStyle.Dash })
                        {
                            g.FillRectangle(mb, rCan);
                            g.DrawRectangle(mp, rCan.X, rCan.Y, rCan.Width, rCan.Height);
                        }
                    }
                    else if (_activeTool == AnnotateToolKind.Crop)
                    {
                        using (Pen cp = new Pen(AppleTheme.AccentBlue, 2f) { DashStyle = DashStyle.Dash })
                            g.DrawRectangle(cp, rCan.X, rCan.Y, rCan.Width, rCan.Height);
                    }
                    else
                    {
                        using (Pen rp = new Pen(_activeColor, _strokeWidth))
                            g.DrawRectangle(rp, rCan.X, rCan.Y, rCan.Width, rCan.Height);
                    }
                }
            }
        }

        private string PromptForText(string title)
        {
            using (Form f = new Form { Text = "輸入文字標註", Size = new Size(380, 155), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, BackColor = Color.White })
            {
                Label l = new Label { Text = title, Location = new Point(16, 14), Size = new Size(330, 22) };
                TextBox tb = new TextBox { Location = new Point(16, 40), Size = new Size(330, 26) };
                Button ok = new Button { Text = "確定加入", DialogResult = DialogResult.OK, Location = new Point(256, 78), Size = new Size(90, 30) };
                f.Controls.AddRange(new Control[] { l, tb, ok });
                f.AcceptButton = ok;
                return f.ShowDialog(this) == DialogResult.OK ? tb.Text : "";
            }
        }

        private void CopyToClipboardAction()
        {
            try
            {
                Clipboard.SetImage(_workingBmp);
                _lblStatus.Text = "📋 已將標註完成的圖片複製到剪貼簿！(可直接 Ctrl+V 貼到 LINE / Word)";
            }
            catch { }
        }

        private void SaveAnnotatedImage(string origPath)
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "儲存標註 / 裁切後的圖片";
                string baseName = string.IsNullOrEmpty(origPath) ? "LightView_標註" : (Path.GetFileNameWithoutExtension(origPath) + "_標註");
                sfd.FileName = baseName + ".png";
                sfd.Filter = "PNG 無損高畫質 (*.png)|*.png|JPG 照片 (*.jpg)|*.jpg";
                if (!string.IsNullOrEmpty(origPath))
                {
                    string dir = Path.GetDirectoryName(origPath);
                    if (Directory.Exists(dir)) sfd.InitialDirectory = dir;
                }
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    if (sfd.FileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                        ImageProcessor.SaveJpg(_workingBmp, sfd.FileName, 95);
                    else
                        _workingBmp.Save(sfd.FileName, ImageFormat.Png);

                    SavedFilePath = sfd.FileName;
                    ResultBitmapCopy = new Bitmap(_workingBmp);
                    this.DialogResult = DialogResult.OK;
                    this.Close();
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_workingBmp != null) _workingBmp.Dispose();
            while (_undoStack.Count > 0) _undoStack.Pop().Dispose();
            base.OnFormClosed(e);
        }
    }
}
