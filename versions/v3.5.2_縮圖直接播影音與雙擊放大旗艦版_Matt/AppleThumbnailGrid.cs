using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace LightView
{
    // Zero-Flicker Virtualized Apple Photos / ACDSee Style Thumbnail Grid Wall
    // Displays Photos, Videos, Audio, PDF, Word, Excel, PowerPoint in crisp large cards with multi-select & instant double-click open!
    public class AppleThumbnailGrid : Control
    {
        private List<PhotoItem> _items = new List<PhotoItem>();
        private int _currentIndex = -1;
        private int _playingIndex = -1;
        private int _anchorIndex = -1;
        private int _hoveredIndex = -1;
        private int _thumbSize = 156;
        private int _cellPad = 14;
        private int _labelH = 34;
        private int _cols = 4;
        private VScrollBar _vScroll;
        private string _toastText = "";

        public string ToastText
        {
            get { return _toastText; }
            set { _toastText = value ?? ""; Invalidate(); }
        }

        private static readonly Font LabelFont = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Regular);
        private static readonly Font LabelBoldFont = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold);
        private static readonly Font EmptyFont = new Font("Microsoft JhengHei UI", 11.5f, FontStyle.Bold);

        public event EventHandler<int> ItemSelected;
        public event EventHandler<int> ItemDoubleClicked;
        public event EventHandler SelectionChanged;
        public event EventHandler ViewportChanged;

        public int ThumbSize
        {
            get { return _thumbSize; }
            set
            {
                _thumbSize = Math.Max(96, Math.Min(260, value));
                RecalcLayout();
                Invalidate();
            }
        }

        public int PlayingIndex
        {
            get { return _playingIndex; }
            set
            {
                if (_playingIndex != value)
                {
                    _playingIndex = value;
                    Invalidate();
                }
            }
        }

        public bool TryGetThumbnailImageRect(int index, out Rectangle rect)
        {
            rect = Rectangle.Empty;
            if (index < 0 || index >= _items.Count) return false;

            int cellW = GetCellWidth();
            int cellH = GetCellHeight();
            int stepX = cellW + _cellPad;
            int stepY = cellH + _cellPad;

            int contentW = _cols * cellW + (_cols - 1) * _cellPad;
            int availW = this.ClientSize.Width - (_vScroll.Visible ? _vScroll.Width : 0);
            int startX = Math.Max(_cellPad, (availW - contentW) / 2);

            int row = index / _cols;
            int col = index % _cols;
            int scrollY = _vScroll.Visible ? _vScroll.Value : 0;

            int cx = startX + col * stepX;
            int cy = _cellPad + row * stepY - scrollY;
            rect = new Rectangle(cx + 9, cy + 8, _thumbSize, _thumbSize);

            // Check whether the thumbnail image box is meaningfully visible within the viewport
            return rect.Bottom > 12 && rect.Top < this.ClientSize.Height - 12;
        }

        public int CurrentIndex
        {
            get { return _currentIndex; }
            set
            {
                if (_currentIndex != value)
                {
                    _currentIndex = value;
                    EnsureVisible(_currentIndex);
                    Invalidate();
                }
            }
        }

        public int FirstVisibleIndex
        {
            get
            {
                if (_items.Count == 0) return 0;
                int rowH = GetCellHeight() + _cellPad;
                int firstRow = Math.Max(0, _vScroll.Value / Math.Max(1, rowH));
                return Math.Min(_items.Count - 1, firstRow * _cols);
            }
        }

        public int LastVisibleIndex
        {
            get
            {
                if (_items.Count == 0) return -1;
                int rowH = GetCellHeight() + _cellPad;
                int lastRow = (_vScroll.Value + this.ClientSize.Height) / Math.Max(1, rowH) + 1;
                return Math.Min(_items.Count - 1, (lastRow + 1) * _cols - 1);
            }
        }

        public AppleThumbnailGrid()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.BackColor = AppleTheme.BgCanvas;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Cursor = Cursors.Default;

            _vScroll = new VScrollBar
            {
                Dock = DockStyle.Right,
                Visible = false
            };
            _vScroll.Scroll += (s, e) =>
            {
                Invalidate();
                if (ViewportChanged != null) ViewportChanged(this, EventArgs.Empty);
            };
            this.Controls.Add(_vScroll);
        }

        private int GetCellWidth() { return _thumbSize + 18; }
        private int GetCellHeight() { return _thumbSize + _labelH + 14; }

        public void SetItems(List<PhotoItem> items, int currentIndex)
        {
            _items = items ?? new List<PhotoItem>();
            _currentIndex = currentIndex;
            _anchorIndex = currentIndex;
            _hoveredIndex = -1;
            _vScroll.Value = 0;
            RecalcLayout();
            Invalidate();
            if (ViewportChanged != null) ViewportChanged(this, EventArgs.Empty);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RecalcLayout();
            if (ViewportChanged != null) ViewportChanged(this, EventArgs.Empty);
        }

        private void RecalcLayout()
        {
            int availW = Math.Max(160, this.ClientSize.Width - (_vScroll.Visible ? _vScroll.Width : 18) - _cellPad * 2);
            int cellW = GetCellWidth();
            _cols = Math.Max(1, (availW + _cellPad) / (cellW + _cellPad));

            int totalRows = (_items.Count + _cols - 1) / _cols;
            int rowH = GetCellHeight() + _cellPad;
            int totalH = _cellPad + totalRows * rowH;
            int clientH = Math.Max(1, this.ClientSize.Height);

            if (totalH > clientH)
            {
                _vScroll.Visible = true;
                _vScroll.Minimum = 0;
                _vScroll.Maximum = totalH;
                _vScroll.LargeChange = clientH;
                _vScroll.SmallChange = Math.Max(40, rowH / 2);
                int maxVal = Math.Max(0, _vScroll.Maximum - _vScroll.LargeChange + 1);
                if (_vScroll.Value > maxVal) _vScroll.Value = maxVal;
            }
            else
            {
                _vScroll.Visible = false;
                _vScroll.Value = 0;
            }
        }

        public void EnsureVisible(int index)
        {
            if (index < 0 || index >= _items.Count || !_vScroll.Visible) return;
            int row = index / _cols;
            int rowH = GetCellHeight() + _cellPad;
            int itemTop = _cellPad + row * rowH;
            int itemBot = itemTop + GetCellHeight();

            int maxVal = Math.Max(0, _vScroll.Maximum - _vScroll.LargeChange + 1);
            if (itemTop < _vScroll.Value)
                _vScroll.Value = Math.Max(0, itemTop - _cellPad);
            else if (itemBot > _vScroll.Value + this.ClientSize.Height)
                _vScroll.Value = Math.Min(maxVal, itemBot - this.ClientSize.Height + _cellPad);
        }

        private int HitTestIndex(Point pt)
        {
            if (_items.Count == 0) return -1;
            int cellW = GetCellWidth();
            int cellH = GetCellHeight();
            int stepX = cellW + _cellPad;
            int stepY = cellH + _cellPad;

            int contentW = _cols * cellW + (_cols - 1) * _cellPad;
            int availW = this.ClientSize.Width - (_vScroll.Visible ? _vScroll.Width : 0);
            int startX = Math.Max(_cellPad, (availW - contentW) / 2);

            int relX = pt.X - startX;
            int relY = pt.Y + _vScroll.Value - _cellPad;
            if (relX < 0 || relY < 0) return -1;

            int col = relX / stepX;
            int row = relY / stepY;
            if (col < 0 || col >= _cols) return -1;
            if ((relX % stepX) > cellW || (relY % stepY) > cellH) return -1;

            int idx = row * _cols + col;
            return (idx >= 0 && idx < _items.Count) ? idx : -1;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_vScroll.Visible)
            {
                int delta = (e.Delta > 0) ? -96 : 96;
                int maxVal = Math.Max(0, _vScroll.Maximum - _vScroll.LargeChange + 1);
                int next = Math.Max(0, Math.Min(maxVal, _vScroll.Value + delta));
                if (next != _vScroll.Value)
                {
                    _vScroll.Value = next;
                    Invalidate();
                    if (ViewportChanged != null) ViewportChanged(this, EventArgs.Empty);
                }
            }
            base.OnMouseWheel(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = HitTestIndex(e.Location);
            if (idx != _hoveredIndex)
            {
                _hoveredIndex = idx;
                this.Cursor = (idx >= 0) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hoveredIndex != -1)
            {
                _hoveredIndex = -1;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int idx = HitTestIndex(e.Location);
            if (idx >= 0 && idx < _items.Count)
            {
                bool ctrl = (Control.ModifierKeys & Keys.Control) == Keys.Control;
                bool shift = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;

                if (shift && _anchorIndex >= 0 && _anchorIndex < _items.Count)
                {
                    int lo = Math.Min(_anchorIndex, idx);
                    int hi = Math.Max(_anchorIndex, idx);
                    for (int i = 0; i < _items.Count; i++)
                        _items[i].Selected = (i >= lo && i <= hi);
                }
                else if (ctrl)
                {
                    _items[idx].Selected = !_items[idx].Selected;
                    _anchorIndex = idx;
                }
                else
                {
                    for (int i = 0; i < _items.Count; i++)
                        _items[i].Selected = (i == idx);
                    _anchorIndex = idx;
                }

                _currentIndex = idx;
                Invalidate();
                if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
                if (ItemSelected != null) ItemSelected(this, idx);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int idx = HitTestIndex(e.Location);
                if (idx >= 0 && idx < _items.Count && ItemDoubleClicked != null)
                {
                    ItemDoubleClicked(this, idx);
                }
            }
            base.OnMouseDoubleClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(AppleTheme.BgCanvas);

            if (_items == null || _items.Count == 0)
            {
                using (SolidBrush sb = new SolidBrush(AppleTheme.TextSecondary))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString("📂 此資料夾內沒有可預覽的圖片、影片、音樂或 PDF/Office 文件\n請點選左側其他資料夾瀏覽", EmptyFont, sb, this.ClientRectangle, sf);
                }
                return;
            }

            int cellW = GetCellWidth();
            int cellH = GetCellHeight();
            int stepX = cellW + _cellPad;
            int stepY = cellH + _cellPad;

            int contentW = _cols * cellW + (_cols - 1) * _cellPad;
            int availW = this.ClientSize.Width - (_vScroll.Visible ? _vScroll.Width : 0);
            int startX = Math.Max(_cellPad, (availW - contentW) / 2);

            int scrollY = _vScroll.Visible ? _vScroll.Value : 0;
            int firstRow = Math.Max(0, (scrollY - _cellPad) / stepY);
            int lastRow = Math.Min((_items.Count - 1) / _cols, (scrollY + this.ClientSize.Height) / stepY + 1);

            Color cardBgNormal = AppleTheme.IsDarkMode ? Color.FromArgb(38, 40, 46) : Color.White;
            Color cardBgHover = AppleTheme.IsDarkMode ? Color.FromArgb(48, 52, 62) : Color.FromArgb(248, 251, 255);
            Color cardBgSel = AppleTheme.IsDarkMode ? Color.FromArgb(30, 58, 105) : Color.FromArgb(232, 242, 255);

            for (int r = firstRow; r <= lastRow; r++)
            {
                int cy = _cellPad + r * stepY - scrollY;
                for (int c = 0; c < _cols; c++)
                {
                    int idx = r * _cols + c;
                    if (idx >= _items.Count) break;

                    PhotoItem item = _items[idx];
                    int cx = startX + c * stepX;
                    RectangleF cardRect = new RectangleF(cx, cy, cellW, cellH);

                    bool isCur = (idx == _currentIndex);
                    bool isPlaying = (idx == _playingIndex);
                    bool isSel = item.Selected;
                    bool isHov = (idx == _hoveredIndex);

                    // Soft ambient card shadow
                    using (GraphicsPath shPath = AppleTheme.CreateRoundedRect(new RectangleF(cx + 1, cy + (isHov ? 4 : 2), cellW - 2, cellH), 12f))
                    using (SolidBrush shB = new SolidBrush(Color.FromArgb(isHov ? 26 : 12, 15, 23, 42)))
                        g.FillPath(shB, shPath);

                    // Card body
                    Color borderCol = isPlaying ? Color.FromArgb(225, 29, 72) : ((isSel || isCur) ? AppleTheme.AccentBlue : AppleTheme.BorderSubtle);
                    float borderW = (isPlaying || isSel || isCur) ? 2.2f : 1.0f;
                    using (GraphicsPath cp = AppleTheme.CreateRoundedRect(cardRect, 12f))
                    using (SolidBrush cb = new SolidBrush(isSel ? cardBgSel : (isHov ? cardBgHover : cardBgNormal)))
                    using (Pen bp = new Pen(borderCol, borderW))
                    {
                        g.FillPath(cb, cp);
                        g.DrawPath(bp, cp);
                    }

                    // Thumbnail image area
                    RectangleF imgBox = new RectangleF(cx + 9, cy + 8, _thumbSize, _thumbSize);
                    Bitmap thumb = item.Thumbnail ?? item.RawThumbnail;
                    if (thumb != null)
                    {
                        float sc = Math.Min(imgBox.Width / thumb.Width, imgBox.Height / thumb.Height);
                        float dw = thumb.Width * sc;
                        float dh = thumb.Height * sc;
                        float dx = imgBox.X + (imgBox.Width - dw) * 0.5f;
                        float dy = imgBox.Y + (imgBox.Height - dh) * 0.5f;
                        g.DrawImage(thumb, dx, dy, dw, dh);
                    }
                    else
                    {
                        using (GraphicsPath ph = AppleTheme.CreateRoundedRect(imgBox, 8f))
                        using (SolidBrush pb = new SolidBrush(AppleTheme.BgPill))
                            g.FillPath(pb, ph);
                    }

                    // Active playing badge for Audio / Video right inside the thumbnail grid!
                    if (isPlaying)
                    {
                        RectangleF playBadge = new RectangleF(imgBox.X + 6, imgBox.Y + 6, 72, 20);
                        using (GraphicsPath pgp = AppleTheme.CreateRoundedRect(playBadge, 10f))
                        using (SolidBrush pbg = new SolidBrush(Color.FromArgb(230, 225, 29, 72)))
                        using (Font pf = new Font("Microsoft JhengHei UI", 7.25f, FontStyle.Bold))
                        using (StringFormat psf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        {
                            g.FillPath(pbg, pgp);
                            g.DrawString(item.IsAudio ? "🔊 播放中" : "▶ 播放中", pf, Brushes.White, playBadge, psf);
                        }
                    }

                    // Selection badge checkmark (when multi-selected)
                    if (isSel)
                    {
                        RectangleF ck = new RectangleF(cx + cellW - 26, cy + 10, 18, 18);
                        using (SolidBrush ckB = new SolidBrush(AppleTheme.AccentBlue))
                        using (Pen ckP = new Pen(Color.White, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        {
                            g.FillEllipse(ckB, ck);
                            g.DrawLines(ckP, new PointF[]
                            {
                                new PointF(ck.X + 4.5f, ck.Y + 9.2f),
                                new PointF(ck.X + 8.0f, ck.Y + 12.6f),
                                new PointF(ck.X + 13.8f, ck.Y + 6.0f)
                            });
                        }
                    }

                    // File name label
                    RectangleF textRect = new RectangleF(cx + 6, cy + _thumbSize + 12, cellW - 12, _labelH);
                    using (SolidBrush tb = new SolidBrush(isSel ? AppleTheme.AccentBlue : AppleTheme.TextPrimary))
                    using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    {
                        g.DrawString(item.FileName, isSel ? LabelBoldFont : LabelFont, tb, textRect, sf);
                    }
                }
            }

            if (!string.IsNullOrEmpty(_toastText))
            {
                using (Font tf = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold))
                {
                    SizeF sz = g.MeasureString(_toastText, tf);
                    float cxCenter = (this.ClientSize.Width - (_vScroll.Visible ? _vScroll.Width : 0)) * 0.5f;
                    RectangleF pill = new RectangleF(
                        cxCenter - sz.Width * 0.5f - 18f,
                        this.ClientSize.Height - sz.Height - 28f,
                        sz.Width + 36f,
                        sz.Height + 14f);
                    using (GraphicsPath pp = AppleTheme.CreateRoundedRect(pill, pill.Height * 0.5f))
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(232, AppleTheme.AccentBlue)))
                    using (SolidBrush fg = new SolidBrush(Color.White))
                    using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    {
                        g.FillPath(bg, pp);
                        g.DrawString(_toastText, tf, fg, pill, sf);
                    }
                }
            }
        }
    }
}
