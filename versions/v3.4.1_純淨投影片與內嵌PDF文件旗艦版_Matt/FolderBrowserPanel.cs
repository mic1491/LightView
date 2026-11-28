using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace LightView
{
    // macOS Finder-Style Lazy-Loading Folder Tree Browser Panel for LightView Left Sidebar
    // Features Quick Favorites (Desktop, Pictures, Downloads, Videos, Music) + All Local Drives + Instant Single-Click Album Loading!
    public class FolderBrowserPanel : Panel
    {
        private const string DUMMY_NODE_TAG = "__LV_DUMMY__";

        private Panel _favPanel;
        private TreeView _tree;
        private ContextMenuStrip _folderCtxMenu;
        private string _rightClickedFolderPath;

        public event EventHandler<string> FolderSelected;
        public event EventHandler<string> FolderDoubleClicked;
        public event EventHandler<string> SetAsScreensaverFolderRequested;

        public FolderBrowserPanel()
        {
            this.Dock = DockStyle.Fill;
            this.BackColor = AppleTheme.BgSidebar;
            this.Padding = new Padding(0, 4, 0, 0);

            BuildContextMenu();
            BuildFavoritesSection();
            BuildFolderTree();
            PopulateDrives();
        }

        private void BuildContextMenu()
        {
            _folderCtxMenu = new ContextMenuStrip
            {
                Renderer = new AppleMenuRenderer(),
                ShowImageMargin = false,
                BackColor = Color.White,
                Font = new Font("Microsoft JhengHei UI", 9.0f)
            };

            ToolStripMenuItem miOpenExp = new ToolStripMenuItem("📂  在 Windows 檔案總管中開啟") { Padding = new Padding(8, 5, 12, 5) };
            miOpenExp.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_rightClickedFolderPath) && Directory.Exists(_rightClickedFolderPath))
                {
                    try { Process.Start("explorer.exe", "\"" + _rightClickedFolderPath + "\""); } catch { }
                }
            };

            ToolStripMenuItem miSlideshow = new ToolStripMenuItem("🎞️  將此資料夾設為投影片 / 螢幕保護程式…") { Padding = new Padding(8, 5, 12, 5) };
            miSlideshow.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_rightClickedFolderPath) && SetAsScreensaverFolderRequested != null)
                    SetAsScreensaverFolderRequested(this, _rightClickedFolderPath);
            };

            ToolStripMenuItem miRefresh = new ToolStripMenuItem("🔄  重新整理此目錄樹") { Padding = new Padding(8, 5, 12, 5) };
            miRefresh.Click += (s, e) => RefreshDrives();

            _folderCtxMenu.Items.Add(miOpenExp);
            _folderCtxMenu.Items.Add(miSlideshow);
            _folderCtxMenu.Items.Add(new ToolStripSeparator());
            _folderCtxMenu.Items.Add(miRefresh);
        }

        private void BuildFavoritesSection()
        {
            _favPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 166,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 2, 0, 6)
            };

            Label lblFav = new Label
            {
                Text = "⭐ 常用快速位置",
                Location = new Point(2, 2),
                Size = new Size(210, 20),
                ForeColor = AppleTheme.TextSecondary,
                Font = new Font("Microsoft JhengHei UI", 8.25f, FontStyle.Bold)
            };
            _favPanel.Controls.Add(lblFav);

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var favs = new Tuple<string, string, AppleIconType, Color>[]
            {
                Tuple.Create("桌面 (Desktop)", Environment.GetFolderPath(Environment.SpecialFolder.Desktop), AppleIconType.DesktopMac, AppleTheme.AccentBlue),
                Tuple.Create("圖片 (Pictures)", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), AppleIconType.Photo, AppleTheme.AccentGreen),
                Tuple.Create("下載 (Downloads)", Path.Combine(userProfile, "Downloads"), AppleIconType.Folder, AppleTheme.AccentOrange),
                Tuple.Create("影片 (Videos)", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), AppleIconType.Video, Color.FromArgb(225, 29, 72)),
                Tuple.Create("音樂 (Music)", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), AppleIconType.Music, Color.FromArgb(168, 85, 247))
            };

            int y = 24;
            foreach (var f in favs)
            {
                string targetPath = f.Item2;
                AppleButton btn = new AppleButton
                {
                    Text = f.Item1,
                    IconType = f.Item3,
                    IconColor = f.Item4,
                    IsBorderless = true,
                    LeftAlignContent = true,
                    BaseColor = Color.Transparent,
                    HoverColor = AppleTheme.BgPill,
                    Location = new Point(0, y),
                    Size = new Size(224, 26),
                    CornerRadius = 7f,
                    Font = new Font("Microsoft JhengHei UI", 8.75f),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                    Tag = targetPath
                };
                btn.Click += (s, e) =>
                {
                    if (Directory.Exists(targetPath))
                    {
                        ExpandAndSelectPath(targetPath);
                        if (FolderSelected != null) FolderSelected(this, targetPath);
                    }
                };
                btn.DoubleClick += (s, e) =>
                {
                    if (Directory.Exists(targetPath))
                    {
                        ExpandAndSelectPath(targetPath);
                        if (FolderDoubleClicked != null) FolderDoubleClicked(this, targetPath);
                    }
                };
                _favPanel.Controls.Add(btn);
                y += 27;
            }
        }

        private void BuildFolderTree()
        {
            Label lblDrives = new Label
            {
                Text = "💾 本機磁碟與資料夾 (單擊看圖 / 雙擊切縮圖)",
                Dock = DockStyle.Top,
                Height = 22,
                ForeColor = AppleTheme.TextSecondary,
                Font = new Font("Microsoft JhengHei UI", 8.0f, FontStyle.Bold),
                TextAlign = ContentAlignment.BottomLeft
            };

            _tree = new TreeView
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackColor = AppleTheme.BgSidebar,
                ForeColor = AppleTheme.TextPrimary,
                Font = new Font("Microsoft JhengHei UI", 9.0f),
                ItemHeight = 24,
                ShowLines = false,
                FullRowSelect = true,
                HideSelection = false
            };

            _tree.BeforeExpand += Tree_BeforeExpand;
            _tree.NodeMouseClick += Tree_NodeMouseClick;
            _tree.NodeMouseDoubleClick += Tree_NodeMouseDoubleClick;

            this.Controls.Add(_tree);
            this.Controls.Add(lblDrives);
            this.Controls.Add(_favPanel);
        }

        public void PopulateDrives()
        {
            _tree.BeginUpdate();
            _tree.Nodes.Clear();
            try
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    if (!drive.IsReady) continue;
                    string vol = "";
                    try { vol = drive.VolumeLabel; } catch { }
                    string label = string.IsNullOrEmpty(vol)
                        ? string.Format("💿 本機磁碟 ({0})", drive.Name.TrimEnd('\\'))
                        : string.Format("💿 {0} ({1})", vol, drive.Name.TrimEnd('\\'));

                    TreeNode root = new TreeNode(label) { Tag = drive.RootDirectory.FullName };
                    root.Nodes.Add(new TreeNode("載入中…") { Tag = DUMMY_NODE_TAG });
                    _tree.Nodes.Add(root);
                }
            }
            catch { }
            _tree.EndUpdate();
        }

        public void RefreshDrives()
        {
            PopulateDrives();
        }

        // Expands the folder tree automatically down to the specified path (e.g. when clicking "圖片" or "桌面" favorite!)
        public void ExpandAndSelectPath(string targetPath)
        {
            if (string.IsNullOrEmpty(targetPath) || !Directory.Exists(targetPath)) return;
            try
            {
                string full = Path.GetFullPath(targetPath).TrimEnd('\\');
                string root = Path.GetPathRoot(full);
                TreeNode curNode = null;
                foreach (TreeNode n in _tree.Nodes)
                {
                    string nPath = (n.Tag as string) ?? "";
                    if (string.Equals(nPath.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    {
                        curNode = n;
                        break;
                    }
                }
                if (curNode == null) return;

                string rel = full.Length > root.Length ? full.Substring(root.Length) : "";
                string[] parts = rel.Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string part in parts)
                {
                    curNode.Expand();
                    TreeNode next = null;
                    foreach (TreeNode child in curNode.Nodes)
                    {
                        string cPath = (child.Tag as string) ?? "";
                        if (string.Equals(Path.GetFileName(cPath.TrimEnd('\\')), part, StringComparison.OrdinalIgnoreCase))
                        {
                            next = child;
                            break;
                        }
                    }
                    if (next == null) break;
                    curNode = next;
                }
                curNode.Expand();
                _tree.SelectedNode = curNode;
                curNode.EnsureVisible();
                // Pin the selected folder cleanly to the VERY TOP row of the TreeView so all its subfolders are immediately visible below it!
                _tree.TopNode = curNode;
            }
            catch { }
        }

        private void Tree_BeforeExpand(object sender, TreeViewCancelEventArgs e)
        {
            TreeNode node = e.Node;
            if (node == null) return;
            if (node.Nodes.Count == 1 && (node.Nodes[0].Tag as string) == DUMMY_NODE_TAG)
            {
                node.Nodes.Clear();
                string dirPath = node.Tag as string;
                if (string.IsNullOrEmpty(dirPath)) return;

                try
                {
                    string[] subDirs = Directory.GetDirectories(dirPath);
                    Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);
                    foreach (string sub in subDirs)
                    {
                        try
                        {
                            DirectoryInfo di = new DirectoryInfo(sub);
                            if ((di.Attributes & FileAttributes.Hidden) != 0 || (di.Attributes & FileAttributes.System) != 0)
                                continue;

                            TreeNode child = new TreeNode("📁 " + di.Name) { Tag = sub };
                            // Add lazy dummy node if this folder might have children
                            try
                            {
                                bool hasSub = false;
                                foreach (string _ in Directory.EnumerateDirectories(sub)) { hasSub = true; break; }
                                if (hasSub)
                                    child.Nodes.Add(new TreeNode("…") { Tag = DUMMY_NODE_TAG });
                            }
                            catch { }
                            node.Nodes.Add(child);
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }

        private void Tree_NodeMouseClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (e.Node == null) return;
            _tree.SelectedNode = e.Node;
            string path = e.Node.Tag as string;
            if (string.IsNullOrEmpty(path) || path == DUMMY_NODE_TAG) return;

            if (e.Button == MouseButtons.Right)
            {
                _rightClickedFolderPath = path;
                _folderCtxMenu.Show(_tree, e.Location);
            }
            else if (e.Button == MouseButtons.Left)
            {
                if (Directory.Exists(path) && FolderSelected != null)
                    FolderSelected(this, path);
            }
        }

        private void Tree_NodeMouseDoubleClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (e.Node == null) return;
            string path = e.Node.Tag as string;
            if (!string.IsNullOrEmpty(path) && path != DUMMY_NODE_TAG && Directory.Exists(path))
            {
                if (FolderDoubleClicked != null)
                    FolderDoubleClicked(this, path);
            }
        }

        public void ApplyTheme()
        {
            this.BackColor = AppleTheme.BgSidebar;
            _tree.BackColor = AppleTheme.BgSidebar;
            _tree.ForeColor = AppleTheme.TextPrimary;
            foreach (Control c in _favPanel.Controls)
            {
                AppleButton ab = c as AppleButton;
                if (ab != null)
                {
                    ab.ForeColor = AppleTheme.TextPrimary;
                    ab.HoverColor = AppleTheme.BgPill;
                    ab.Invalidate();
                }
                else if (c is Label)
                {
                    c.ForeColor = AppleTheme.TextSecondary;
                }
            }
            foreach (Control c in this.Controls)
            {
                if (c is Label) c.ForeColor = AppleTheme.TextSecondary;
            }
            this.Invalidate();
        }
    }
}
