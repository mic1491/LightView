using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace LightView
{
    // Describes one customizable toolbar tool that can live either pinned on the Top Toolbar or inside the "更多工具 ▾" Popover
    public class ToolbarToolDef
    {
        public string Id { get; set; }
        public string ShortLabel { get; set; }
        public string MenuLabel { get; set; }
        public string Tooltip { get; set; }
        public AppleIconType IconType { get; set; }
        public Color IconColor { get; set; }
        public int ButtonWidth { get; set; }
        public Action ExecuteAction { get; set; }

        public override string ToString()
        {
            return MenuLabel;
        }
    }

    // Persists user's custom pinned toolbar order to %AppData%\LightView\toolbar_v2.cfg
    public static class ToolbarConfigManager
    {
        public static readonly string[] DefaultPinnedIds = new string[]
        {
            "tone",
            "wallpaper",
            "screenshot",
            "record"
        };

        private static string GetConfigPath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LightView");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return Path.Combine(dir, "toolbar_v2.cfg");
        }

        public static List<string> LoadPinnedToolIds(Dictionary<string, ToolbarToolDef> validDefs)
        {
            try
            {
                string path = GetConfigPath();
                if (File.Exists(path))
                {
                    string content = File.ReadAllText(path).Trim();
                    List<string> list = new List<string>();
                    if (!string.IsNullOrEmpty(content))
                    {
                        foreach (string raw in content.Split(new char[] { ',', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string id = raw.Trim();
                            if (validDefs.ContainsKey(id) && !list.Contains(id))
                                list.Add(id);
                        }
                    }
                    // Note: empty file means user intentionally unpinned everything to keep ultra-minimal bar
                    return list;
                }
            }
            catch { }

            List<string> def = new List<string>();
            foreach (string id in DefaultPinnedIds)
                if (validDefs.ContainsKey(id)) def.Add(id);
            return def;
        }

        public static void SavePinnedToolIds(List<string> pinnedIds)
        {
            try
            {
                string path = GetConfigPath();
                File.WriteAllText(path, string.Join(",", pinnedIds.ToArray()));
            }
            catch { }
        }
    }

    // macOS-Style Drag-and-Drop Customize Toolbar Dialog
    // Users can drag items freely from "更多工具 (可用項目)" into "頂部工具列 (已釘選)" or drag up/down to reorder!
    public class CustomizeToolbarDialog : Form
    {
        private Dictionary<string, ToolbarToolDef> _allDefs;
        private List<string> _orderedAllIds;
        private ListBox _lbPinned;
        private ListBox _lbAvailable;
        private Point _dragStartPoint;
        private ListBox _dragSourceBox;
        private string _dragItemId;
        private Action<List<string>> _liveApplyCallback;

        public List<string> ResultPinnedIds { get; private set; }

        public CustomizeToolbarDialog(
            Dictionary<string, ToolbarToolDef> allDefs,
            List<string> orderedAllIds,
            List<string> currentPinnedIds,
            Action<List<string>> liveApplyCallback)
        {
            _allDefs = allDefs;
            _orderedAllIds = orderedAllIds;
            _liveApplyCallback = liveApplyCallback;
            ResultPinnedIds = new List<string>(currentPinnedIds);

            InitializeComponent();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
            PopulateLists(currentPinnedIds);
        }

        private void InitializeComponent()
        {
            this.Text = "⚙️ 自訂頂部工具列 (自由拖曳釘選與排序)";
            this.Size = new Size(720, 500);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.25f);

            Label lblTitle = new Label
            {
                Text = "✨ 自訂您的專屬蘋果單列工具列",
                Font = new Font("Microsoft JhengHei UI", 12.5f, FontStyle.Bold),
                ForeColor = AppleTheme.TextPrimary,
                Location = new Point(22, 16),
                Size = new Size(460, 26)
            };
            Label lblHint = new Label
            {
                Text = "💡 像 macOS 一樣直接「拖曳」右邊功能到左邊即可釘選到頂部選單列；上下拖曳可調順序（即時生效並自動記憶）",
                Font = new Font("Microsoft JhengHei UI", 8.5f),
                ForeColor = AppleTheme.TextSecondary,
                Location = new Point(22, 44),
                Size = new Size(660, 22)
            };
            this.Controls.Add(lblTitle);
            this.Controls.Add(lblHint);

            // Left Column: Pinned on Top Toolbar
            Label lblLeft = new Label
            {
                Text = "📌 已釘選在頂部工具列 (可上下拖曳排序)",
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold),
                ForeColor = AppleTheme.AccentBlue,
                Location = new Point(22, 74),
                Size = new Size(290, 22)
            };
            _lbPinned = CreateAppleDragListBox(new Point(22, 100), new Size(295, 290));
            _lbPinned.DoubleClick += (s, e) => MoveSelectedPinnedToAvailable();
            this.Controls.Add(lblLeft);
            this.Controls.Add(_lbPinned);

            // Middle Transfer & Order Buttons
            int midX = 327;
            AppleButton btnAdd = new AppleButton
            {
                Text = "◀ 釘選",
                Location = new Point(midX, 152),
                Size = new Size(66, 32),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                Font = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold)
            };
            btnAdd.Click += (s, e) => MoveSelectedAvailableToPinned();

            AppleButton btnRemove = new AppleButton
            {
                Text = "移出 ▶",
                Location = new Point(midX, 192),
                Size = new Size(66, 32),
                Font = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold)
            };
            btnRemove.Click += (s, e) => MoveSelectedPinnedToAvailable();

            AppleButton btnUp = new AppleButton
            {
                Text = "▲ 上移",
                Location = new Point(midX, 248),
                Size = new Size(66, 30),
                Font = new Font("Microsoft JhengHei UI", 8.25f)
            };
            btnUp.Click += (s, e) => MovePinnedOrder(-1);

            AppleButton btnDown = new AppleButton
            {
                Text = "▼ 下移",
                Location = new Point(midX, 286),
                Size = new Size(66, 30),
                Font = new Font("Microsoft JhengHei UI", 8.25f)
            };
            btnDown.Click += (s, e) => MovePinnedOrder(1);

            this.Controls.Add(btnAdd);
            this.Controls.Add(btnRemove);
            this.Controls.Add(btnUp);
            this.Controls.Add(btnDown);

            // Right Column: Available in "更多工具 ▾"
            Label lblRight = new Label
            {
                Text = "🧰 收納在「更多工具 ▾」(拖到左邊即釘選)",
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(71, 85, 105),
                Location = new Point(403, 74),
                Size = new Size(295, 22)
            };
            _lbAvailable = CreateAppleDragListBox(new Point(403, 100), new Size(295, 290));
            _lbAvailable.DoubleClick += (s, e) => MoveSelectedAvailableToPinned();
            this.Controls.Add(lblRight);
            this.Controls.Add(_lbAvailable);

            // Bottom Action Bar
            AppleButton btnReset = new AppleButton
            {
                Text = "↺ 恢復預設精簡配置",
                Location = new Point(22, 408),
                Size = new Size(165, 36),
                Font = new Font("Microsoft JhengHei UI", 9.0f)
            };
            btnReset.Click += (s, e) =>
            {
                List<string> def = new List<string>(ToolbarConfigManager.DefaultPinnedIds);
                PopulateLists(def);
                SyncAndLiveApply();
            };

            AppleButton btnDone = new AppleButton
            {
                Text = "✓ 完成並儲存設定",
                Location = new Point(542, 408),
                Size = new Size(156, 36),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                Font = new Font("Microsoft JhengHei UI", 9.25f, FontStyle.Bold)
            };
            btnDone.Click += (s, e) =>
            {
                SyncAndLiveApply();
                this.DialogResult = DialogResult.OK;
                this.Close();
            };

            this.Controls.Add(btnReset);
            this.Controls.Add(btnDone);
        }

        private ListBox CreateAppleDragListBox(Point loc, Size sz)
        {
            ListBox lb = new ListBox
            {
                Location = loc,
                Size = sz,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 36,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.White,
                AllowDrop = true
            };
            lb.DrawItem += DragListBox_DrawItem;
            lb.MouseDown += DragListBox_MouseDown;
            lb.MouseMove += DragListBox_MouseMove;
            lb.DragOver += DragListBox_DragOver;
            lb.DragDrop += DragListBox_DragDrop;
            return lb;
        }

        private void DragListBox_DrawItem(object sender, DrawItemEventArgs e)
        {
            ListBox lb = (ListBox)sender;
            if (e.Index < 0 || e.Index >= lb.Items.Count) return;

            ToolbarToolDef def = lb.Items[e.Index] as ToolbarToolDef;
            if (def == null) return;

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (SolidBrush bg = new SolidBrush(Color.White))
            {
                g.FillRectangle(bg, e.Bounds);
            }

            RectangleF card = new RectangleF(e.Bounds.X + 4, e.Bounds.Y + 2, e.Bounds.Width - 8, e.Bounds.Height - 4);
            using (GraphicsPath gp = AppleTheme.CreateRoundedRect(card, 8f))
            using (SolidBrush cardBg = new SolidBrush(selected ? Color.FromArgb(232, 242, 255) : Color.FromArgb(248, 250, 252)))
            using (Pen cardPen = new Pen(selected ? AppleTheme.AccentBlue : Color.FromArgb(226, 232, 240), selected ? 1.4f : 1f))
            {
                g.FillPath(cardBg, gp);
                g.DrawPath(cardPen, gp);
            }

            // Drag handle dots (⋮⋮)
            using (SolidBrush dotB = new SolidBrush(Color.FromArgb(170, 148, 163, 184)))
            {
                float dx = card.X + 8;
                float dy = card.Y + 9;
                for (int r = 0; r < 3; r++)
                {
                    g.FillEllipse(dotB, dx, dy + r * 5, 2.5f, 2.5f);
                    g.FillEllipse(dotB, dx + 4.5f, dy + r * 5, 2.5f, 2.5f);
                }
            }

            // SF Symbol vector icon
            RectangleF iconRect = new RectangleF(card.X + 20, card.Y + (card.Height - 17) * 0.5f, 17, 17);
            AppleTheme.DrawSymbol(g, def.IconType, iconRect, def.IconColor);

            // Title text
            using (Font f = new Font("Microsoft JhengHei UI", 9.0f, selected ? FontStyle.Bold : FontStyle.Regular))
            using (SolidBrush tb = new SolidBrush(AppleTheme.TextPrimary))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
            {
                RectangleF textRect = new RectangleF(card.X + 44, card.Y, card.Width - 50, card.Height);
                g.DrawString(def.ShortLabel + " — " + def.Tooltip.Split('（', '(')[0].Trim(), f, tb, textRect, sf);
            }
        }

        private void DragListBox_MouseDown(object sender, MouseEventArgs e)
        {
            ListBox lb = (ListBox)sender;
            int idx = lb.IndexFromPoint(e.Location);
            if (idx >= 0 && idx < lb.Items.Count)
            {
                lb.SelectedIndex = idx;
                ToolbarToolDef def = lb.Items[idx] as ToolbarToolDef;
                if (def != null)
                {
                    _dragStartPoint = e.Location;
                    _dragSourceBox = lb;
                    _dragItemId = def.Id;
                }
            }
            else
            {
                _dragItemId = null;
            }
        }

        private void DragListBox_MouseMove(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && !string.IsNullOrEmpty(_dragItemId) && _dragSourceBox == sender)
            {
                if (Math.Abs(e.X - _dragStartPoint.X) > 4 || Math.Abs(e.Y - _dragStartPoint.Y) > 4)
                {
                    string payload = _dragItemId;
                    _dragItemId = null;
                    _dragSourceBox.DoDragDrop(payload, DragDropEffects.Move);
                }
            }
        }

        private void DragListBox_DragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(typeof(string)))
                e.Effect = DragDropEffects.Move;
            else
                e.Effect = DragDropEffects.None;
        }

        private void DragListBox_DragDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(typeof(string))) return;
            string toolId = e.Data.GetData(typeof(string)) as string;
            if (string.IsNullOrEmpty(toolId) || !_allDefs.ContainsKey(toolId)) return;

            ListBox targetBox = (ListBox)sender;
            Point pt = targetBox.PointToClient(new Point(e.X, e.Y));
            int dropIdx = targetBox.IndexFromPoint(pt);

            List<string> pinned = GetCurrentPinnedIdsFromUI();

            if (targetBox == _lbPinned)
            {
                int oldIdx = pinned.IndexOf(toolId);
                if (oldIdx >= 0) pinned.RemoveAt(oldIdx);

                if (dropIdx < 0 || dropIdx > pinned.Count)
                    pinned.Add(toolId);
                else
                    pinned.Insert(dropIdx, toolId);
            }
            else
            {
                // Dropped onto Available list -> unpin from Top Toolbar!
                pinned.Remove(toolId);
            }

            PopulateLists(pinned);
            SyncAndLiveApply();
        }

        private void MoveSelectedAvailableToPinned()
        {
            ToolbarToolDef def = _lbAvailable.SelectedItem as ToolbarToolDef;
            if (def == null) return;
            List<string> pinned = GetCurrentPinnedIdsFromUI();
            if (!pinned.Contains(def.Id))
            {
                pinned.Add(def.Id);
                PopulateLists(pinned);
                _lbPinned.SelectedIndex = _lbPinned.Items.Count - 1;
                SyncAndLiveApply();
            }
        }

        private void MoveSelectedPinnedToAvailable()
        {
            ToolbarToolDef def = _lbPinned.SelectedItem as ToolbarToolDef;
            if (def == null) return;
            List<string> pinned = GetCurrentPinnedIdsFromUI();
            pinned.Remove(def.Id);
            PopulateLists(pinned);
            SyncAndLiveApply();
        }

        private void MovePinnedOrder(int delta)
        {
            int idx = _lbPinned.SelectedIndex;
            List<string> pinned = GetCurrentPinnedIdsFromUI();
            if (idx < 0 || idx >= pinned.Count) return;
            int target = idx + delta;
            if (target < 0 || target >= pinned.Count) return;

            string id = pinned[idx];
            pinned.RemoveAt(idx);
            pinned.Insert(target, id);
            PopulateLists(pinned);
            _lbPinned.SelectedIndex = target;
            SyncAndLiveApply();
        }

        private void PopulateLists(List<string> pinnedIds)
        {
            _lbPinned.Items.Clear();
            _lbAvailable.Items.Clear();

            foreach (string id in pinnedIds)
            {
                if (_allDefs.ContainsKey(id))
                    _lbPinned.Items.Add(_allDefs[id]);
            }

            foreach (string id in _orderedAllIds)
            {
                if (!pinnedIds.Contains(id) && _allDefs.ContainsKey(id))
                    _lbAvailable.Items.Add(_allDefs[id]);
            }
        }

        private List<string> GetCurrentPinnedIdsFromUI()
        {
            List<string> ids = new List<string>();
            foreach (object obj in _lbPinned.Items)
            {
                ToolbarToolDef def = obj as ToolbarToolDef;
                if (def != null) ids.Add(def.Id);
            }
            return ids;
        }

        private void SyncAndLiveApply()
        {
            ResultPinnedIds = GetCurrentPinnedIdsFromUI();
            ToolbarConfigManager.SavePinnedToolIds(ResultPinnedIds);
            if (_liveApplyCallback != null)
                _liveApplyCallback(ResultPinnedIds);
        }
    }
}
