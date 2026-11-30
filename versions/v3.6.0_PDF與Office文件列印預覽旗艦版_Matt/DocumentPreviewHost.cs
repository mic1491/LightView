using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Packaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows.Forms;
using System.Xml;
using Microsoft.Win32;

namespace LightView
{
    // Native Windows Explorer-grade Document Preview Host (IPreviewHandler COM Engine + Pure-C# OpenXML/CSV Fallback!)
    // Renders REAL scrollable multi-page PDF, Word (.doc/.docx), Excel (.xls/.xlsx/.csv), and PowerPoint (.ppt/.pptx) content right inside LightView!
    public class DocumentPreviewHost : Panel
    {
        private static readonly Guid PreviewHandlerIid = new Guid("8895b1c6-b41f-4c1c-a562-0d564250836f");

        private Panel _headerBar;
        private Label _lblBadge;
        private Label _lblFileName;
        private Label _lblEngineStatus;
        private AppleButton _btnPrintDoc;
        private AppleButton _btnOpenExternal;
        private AppleButton _btnBackToGrid;
        private Panel _previewSurface;

        private string _currentFilePath = "";
        private IPreviewHandler _activeHandler;
        private object _activeComObject;
        private IStream _activeComStream;
        private Control _fallbackControl;
        private bool _usingNativeHandler = false;

        public event EventHandler ReturnToGridRequested;

        public bool IsUsingNativePreviewHandler { get { return _usingNativeHandler; } }
        public string CurrentFilePath { get { return _currentFilePath; } }

        #region Win32 & Shell COM Interop (IPreviewHandler, IInitializeWithFile, IInitializeWithStream, IInitializeWithItem)

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;

            public RECT(Rectangle r)
            {
                left = r.Left;
                top = r.Top;
                right = r.Right;
                bottom = r.Bottom;
            }
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("8895b1c6-b41f-4c1c-a562-0d564250836f")]
        private interface IPreviewHandler
        {
            [PreserveSig]
            int SetWindow(IntPtr hwnd, ref RECT rect);
            [PreserveSig]
            int SetRect(ref RECT rect);
            [PreserveSig]
            int DoPreview();
            [PreserveSig]
            int Unload();
            [PreserveSig]
            int SetFocus();
            [PreserveSig]
            int QueryFocus(out IntPtr phwnd);
            [PreserveSig]
            int TranslateAccelerator(ref Message pmsg);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("b7d14566-0509-4cce-a71f-0a554233bd9b")]
        private interface IInitializeWithFile
        {
            [PreserveSig]
            int Initialize([MarshalAs(UnmanagedType.LPWStr)] string pszFilePath, uint grfMode);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f")]
        private interface IInitializeWithStream
        {
            [PreserveSig]
            int Initialize(IStream pstream, uint grfMode);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("7f73be3f-fb79-493c-a6c7-7ee14e245841")]
        private interface IInitializeWithItem
        {
            [PreserveSig]
            int Initialize([MarshalAs(UnmanagedType.IUnknown)] object psi, uint grfMode);
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateStreamOnFileEx(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszFile,
            uint grfMode,
            uint dwAttributes,
            [MarshalAs(UnmanagedType.Bool)] bool fCreate,
            IntPtr pstmTemplate,
            out IStream ppstm);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            [In, MarshalAs(UnmanagedType.LPStruct)] Guid riid,
            [Out, MarshalAs(UnmanagedType.IUnknown)] out object ppv);

        #endregion

        public DocumentPreviewHost()
        {
            this.Dock = DockStyle.Fill;
            this.BackColor = AppleTheme.BgCanvas;

            _headerBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 44,
                BackColor = AppleTheme.BgHeader,
                Padding = new Padding(12, 6, 12, 6)
            };
            _headerBar.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                    e.Graphics.DrawLine(p, 0, _headerBar.Height - 1, _headerBar.Width, _headerBar.Height - 1);
            };

            _lblBadge = new Label
            {
                Text = "DOC",
                Location = new Point(12, 9),
                Size = new Size(56, 26),
                ForeColor = Color.White,
                BackColor = AppleTheme.AccentBlue,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter
            };

            _lblFileName = new Label
            {
                Text = "",
                Location = new Point(78, 5),
                Size = new Size(420, 18),
                ForeColor = AppleTheme.TextPrimary,
                Font = new Font("Microsoft JhengHei UI", 9.25f, FontStyle.Bold),
                AutoEllipsis = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            _lblEngineStatus = new Label
            {
                Text = "原生文件內容預覽模式",
                Location = new Point(78, 23),
                Size = new Size(420, 16),
                ForeColor = AppleTheme.TextSecondary,
                Font = new Font("Microsoft JhengHei UI", 7.75f),
                AutoEllipsis = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            _btnPrintDoc = new AppleButton
            {
                Text = "🖨️ 列印此文件",
                Size = new Size(118, 30),
                CornerRadius = 8f,
                IsPrimary = true,
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                Font = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _btnPrintDoc.Click += (s, e) => OpenPrintDialogForCurrentDocument();

            _btnOpenExternal = new AppleButton
            {
                Text = "🚀 原生程式開啟",
                Size = new Size(124, 30),
                CornerRadius = 8f,
                IsPrimary = true,
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                Font = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _btnOpenExternal.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_currentFilePath) && File.Exists(_currentFilePath))
                {
                    try { Process.Start(_currentFilePath); } catch { }
                }
            };

            _btnBackToGrid = new AppleButton
            {
                Text = "⊞ 返回縮圖牆",
                Size = new Size(104, 30),
                CornerRadius = 8f,
                Font = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _btnBackToGrid.Click += (s, e) =>
            {
                if (ReturnToGridRequested != null) ReturnToGridRequested(this, EventArgs.Empty);
            };

            _headerBar.Controls.Add(_lblBadge);
            _headerBar.Controls.Add(_lblFileName);
            _headerBar.Controls.Add(_lblEngineStatus);
            _headerBar.Controls.Add(_btnPrintDoc);
            _headerBar.Controls.Add(_btnOpenExternal);
            _headerBar.Controls.Add(_btnBackToGrid);
            _headerBar.Resize += (s, e) => LayoutHeaderButtons();

            _previewSurface = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White
            };
            _previewSurface.Resize += (s, e) => ResizeNativePreview();

            this.Controls.Add(_previewSurface);
            this.Controls.Add(_headerBar);
            _headerBar.SendToBack();
            _previewSurface.BringToFront();

            LayoutHeaderButtons();
        }

        public void OpenPrintDialogForCurrentDocument()
        {
            if (string.IsNullOrEmpty(_currentFilePath) || !File.Exists(_currentFilePath)) return;
            using (DocumentPrintDialog dlg = new DocumentPrintDialog(_currentFilePath))
            {
                dlg.ShowDialog(this.FindForm());
            }
        }

        private void LayoutHeaderButtons()
        {
            if (_headerBar == null || _btnBackToGrid == null || _btnOpenExternal == null || _btnPrintDoc == null) return;
            int w = _headerBar.ClientSize.Width;
            _btnBackToGrid.Location = new Point(w - _btnBackToGrid.Width - 12, 7);
            _btnOpenExternal.Location = new Point(_btnBackToGrid.Left - _btnOpenExternal.Width - 8, 7);
            _btnPrintDoc.Location = new Point(_btnOpenExternal.Left - _btnPrintDoc.Width - 8, 7);
            int textW = Math.Max(100, _btnPrintDoc.Left - 88);
            _lblFileName.Width = textW;
            _lblEngineStatus.Width = textW;
        }

        public void ApplyTheme()
        {
            this.BackColor = AppleTheme.BgCanvas;
            _headerBar.BackColor = AppleTheme.BgHeader;
            _lblFileName.ForeColor = AppleTheme.TextPrimary;
            _lblEngineStatus.ForeColor = AppleTheme.TextSecondary;
            _btnBackToGrid.BaseColor = AppleTheme.BgPill;
            _btnBackToGrid.HoverColor = AppleTheme.BgPillHover;
            _btnBackToGrid.ForeColor = AppleTheme.TextPrimary;
            _btnBackToGrid.Invalidate();
            _headerBar.Invalidate();
        }

        private static readonly Guid EdgePdfPreviewHandlerClsid = new Guid("3A84F9C2-6164-485C-A7D9-4B27F8AC009E");

        public static Guid FindPreviewHandlerClsid(string filePath)
        {
            List<Guid> list = FindPreviewHandlerClsids(filePath);
            return list.Count > 0 ? list[0] : Guid.Empty;
        }

        public static List<Guid> FindPreviewHandlerClsids(string filePath)
        {
            List<Guid> results = new List<Guid>();
            if (string.IsNullOrEmpty(filePath)) return results;
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            if (string.IsNullOrEmpty(ext)) return results;

            Action<string> addGuidStr = (gs) =>
            {
                Guid g;
                if (!string.IsNullOrEmpty(gs) && Guid.TryParse(gs.Trim(), out g) && g != Guid.Empty && !results.Contains(g))
                    results.Add(g);
            };

            // For PDF: prioritize Windows 10/11 built-in Microsoft Edge PDF Preview Handler (Chromium engine: multi-page scroll, zoom, no Adobe sandbox E_FAIL!)
            if (ext == ".pdf")
            {
                try
                {
                    using (RegistryKey kEdge = Registry.ClassesRoot.OpenSubKey(@"CLSID\{3A84F9C2-6164-485C-A7D9-4B27F8AC009E}"))
                    {
                        if (kEdge != null) results.Add(EdgePdfPreviewHandlerClsid);
                    }
                }
                catch { }
            }

            string shellExSub = @"ShellEx\{8895b1c6-b41f-4c1c-a562-0d564250836f}";
            try
            {
                // 1. Direct extension registration: HKCR\.ext\ShellEx\{8895b1c6-...}
                using (RegistryKey k = Registry.ClassesRoot.OpenSubKey(ext + "\\" + shellExSub))
                {
                    if (k != null) addGuidStr(k.GetValue(null) as string);
                }

                // 2. ProgId registration: HKCR\<ProgId>\ShellEx\{8895b1c6-...}
                using (RegistryKey kExt = Registry.ClassesRoot.OpenSubKey(ext))
                {
                    string progId = (kExt != null) ? kExt.GetValue(null) as string : null;
                    if (!string.IsNullOrEmpty(progId))
                    {
                        using (RegistryKey kProg = Registry.ClassesRoot.OpenSubKey(progId + "\\" + shellExSub))
                        {
                            if (kProg != null) addGuidStr(kProg.GetValue(null) as string);
                        }
                    }
                }

                // 3. SystemFileAssociations registration
                using (RegistryKey kSys = Registry.ClassesRoot.OpenSubKey(@"SystemFileAssociations\" + ext + "\\" + shellExSub))
                {
                    if (kSys != null) addGuidStr(kSys.GetValue(null) as string);
                }
            }
            catch { }

            return results;
        }

        public void OpenDocument(string filePath)
        {
            UnloadPreview();
            _currentFilePath = filePath ?? "";
            if (string.IsNullOrEmpty(_currentFilePath) || !File.Exists(_currentFilePath))
                return;

            string ext = Path.GetExtension(_currentFilePath).ToLowerInvariant();
            UpdateHeaderBadgeAndMeta(_currentFilePath, ext);

            // Force handle creation so SetWindow has a real HWND
            if (!_previewSurface.IsHandleCreated)
                _previewSurface.CreateControl();

            // Tier 1: Native Windows Shell IPreviewHandler (Acrobat DC / Word / Excel / PowerPoint real multi-page/sheet live viewer!)
            if (ext != ".csv" && TryLoadNativePreviewHandler(_currentFilePath))
            {
                _usingNativeHandler = true;
                _lblEngineStatus.Text = "✨ Windows 原生文件閱讀引擎（支援多頁捲動 / 表格工作表 / 投影片預覽 · 按 Esc 返回縮圖牆）";
                return;
            }

            // Tier 2: Built-in Zero-Dependency Pure-C# Document / Spreadsheet / Presentation Reader Fallback!
            _usingNativeHandler = false;
            LoadPureCSharpFallbackViewer(_currentFilePath, ext);
        }

        private void UpdateHeaderBadgeAndMeta(string filePath, string ext)
        {
            string tag = "DOC";
            Color badgeCol = Color.FromArgb(71, 85, 105);
            if (ext == ".pdf") { tag = "PDF"; badgeCol = Color.FromArgb(220, 38, 38); }
            else if (ext == ".doc" || ext == ".docx") { tag = "WORD"; badgeCol = Color.FromArgb(29, 78, 216); }
            else if (ext == ".xls" || ext == ".xlsx") { tag = "EXCEL"; badgeCol = Color.FromArgb(21, 128, 61); }
            else if (ext == ".csv") { tag = "CSV"; badgeCol = Color.FromArgb(16, 185, 129); }
            else if (ext == ".ppt" || ext == ".pptx") { tag = "PPT"; badgeCol = Color.FromArgb(234, 88, 12); }

            _lblBadge.Text = tag;
            _lblBadge.BackColor = badgeCol;

            string sizeStr = "";
            try
            {
                long len = new FileInfo(filePath).Length;
                double kb = len / 1024.0;
                sizeStr = kb >= 1024.0 ? string.Format("  ({0:F2} MB)", kb / 1024.0) : string.Format("  ({0:F0} KB)", kb);
            }
            catch { }

            _lblFileName.Text = Path.GetFileName(filePath) + sizeStr;
        }

        private bool TryLoadNativePreviewHandler(string filePath)
        {
            List<Guid> clsids = FindPreviewHandlerClsids(filePath);
            if (clsids.Count == 0) return false;

            foreach (Guid clsid in clsids)
            {
                if (TryLoadSpecificPreviewHandler(clsid, filePath))
                    return true;
            }
            return false;
        }

        private bool TryLoadSpecificPreviewHandler(Guid clsid, string filePath)
        {
            if (clsid == Guid.Empty) return false;

            object comObj = null;
            IStream comStream = null;
            try
            {
                Type comType = Type.GetTypeFromCLSID(clsid, true);
                comObj = Activator.CreateInstance(comType);
                if (comObj == null) return false;

                bool initialized = false;
                const uint STGM_READ = 0x00000000;
                const uint STGM_SHARE_DENY_NONE = 0x00000040;

                // 1. Try IInitializeWithFile (supported by Word, Excel, PowerPoint, Acrobat)
                IInitializeWithFile initFile = comObj as IInitializeWithFile;
                if (initFile != null)
                {
                    if (initFile.Initialize(filePath, STGM_READ) == 0)
                        initialized = true;
                }

                // 2. Try IInitializeWithStream using native Win32 SHCreateStreamOnFileEx (safe across prevhost.exe COM surrogate!)
                if (!initialized)
                {
                    IInitializeWithStream initStream = comObj as IInitializeWithStream;
                    if (initStream != null)
                    {
                        if (SHCreateStreamOnFileEx(filePath, STGM_READ | STGM_SHARE_DENY_NONE, 0, false, IntPtr.Zero, out comStream) == 0 && comStream != null)
                        {
                            if (initStream.Initialize(comStream, STGM_READ) == 0)
                                initialized = true;
                        }
                    }
                }

                // 3. Try IInitializeWithItem (IShellItem)
                if (!initialized)
                {
                    IInitializeWithItem initItem = comObj as IInitializeWithItem;
                    if (initItem != null)
                    {
                        Guid shellItemIid = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
                        object shellItem;
                        if (SHCreateItemFromParsingName(filePath, IntPtr.Zero, shellItemIid, out shellItem) == 0 && shellItem != null)
                        {
                            try
                            {
                                if (initItem.Initialize(shellItem, STGM_READ) == 0)
                                    initialized = true;
                            }
                            finally
                            {
                                try { Marshal.FinalReleaseComObject(shellItem); } catch { }
                            }
                        }
                    }
                }

                if (!initialized)
                {
                    ReleaseComObjects(comObj, comStream);
                    return false;
                }

                IPreviewHandler handler = comObj as IPreviewHandler;
                if (handler == null)
                {
                    ReleaseComObjects(comObj, comStream);
                    return false;
                }

                RECT r = new RECT(_previewSurface.ClientRectangle);
                if (r.right <= 0) r.right = 800;
                if (r.bottom <= 0) r.bottom = 600;

                int hrWin = handler.SetWindow(_previewSurface.Handle, ref r);
                if (hrWin != 0)
                {
                    ReleaseComObjects(comObj, comStream);
                    return false;
                }

                handler.SetRect(ref r);
                int hrPrev = handler.DoPreview();
                if (hrPrev != 0)
                {
                    try { handler.Unload(); } catch { }
                    ReleaseComObjects(comObj, comStream);
                    return false;
                }

                _activeComObject = comObj;
                _activeHandler = handler;
                _activeComStream = comStream;
                return true;
            }
            catch
            {
                ReleaseComObjects(comObj, comStream);
                return false;
            }
        }

        private void ResizeNativePreview()
        {
            if (_activeHandler != null && _previewSurface != null && _previewSurface.IsHandleCreated)
            {
                try
                {
                    RECT r = new RECT(_previewSurface.ClientRectangle);
                    _activeHandler.SetRect(ref r);
                }
                catch { }
            }
        }

        public void UnloadPreview()
        {
            _usingNativeHandler = false;

            if (_activeHandler != null)
            {
                try { _activeHandler.Unload(); } catch { }
                _activeHandler = null;
            }
            ReleaseComObjects(_activeComObject, _activeComStream);
            _activeComObject = null;
            _activeComStream = null;

            if (_fallbackControl != null)
            {
                try
                {
                    _previewSurface.Controls.Remove(_fallbackControl);
                    _fallbackControl.Dispose();
                }
                catch { }
                _fallbackControl = null;
            }
        }

        private static void ReleaseComObjects(object comObj, IStream comStream)
        {
            if (comObj != null)
            {
                try { Marshal.FinalReleaseComObject(comObj); } catch { }
            }
            if (comStream != null)
            {
                try { Marshal.FinalReleaseComObject(comStream); } catch { }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UnloadPreview();
            }
            base.Dispose(disposing);
        }

        #region Tier 2: Built-in Zero-Dependency Pure-C# OpenXML / CSV Content Reader Fallback

        private void LoadPureCSharpFallbackViewer(string filePath, string ext)
        {
            try
            {
                if (ext == ".csv")
                {
                    _lblEngineStatus.Text = "📊 內建極速試算表閱讀器（支援捲動瀏覽 · 可隨時點右側用 Excel 開啟編輯）";
                    _fallbackControl = BuildCsvGridControl(filePath);
                }
                else if (ext == ".xlsx" || ext == ".xls")
                {
                    if (ext == ".xlsx" && IsZipMagic(filePath))
                    {
                        _lblEngineStatus.Text = "📊 內建免安裝 Excel (.xlsx) 試算表閱讀器（支援多分頁表格內容檢視）";
                        _fallbackControl = BuildXlsxTabControl(filePath);
                    }
                    else
                    {
                        string sheetName;
                        List<List<string>> rows = DocumentThumbnailEngine.ExtractOle2XlsRows(filePath, 400, 30, out sheetName);
                        _lblEngineStatus.Text = "📊 內建免安裝 Excel (.xls) 二進位試算表閱讀器";
                        _fallbackControl = BuildRowsGridControl(rows, sheetName);
                    }
                }
                else if (ext == ".docx" || ext == ".doc")
                {
                    if (ext == ".docx" && IsZipMagic(filePath))
                    {
                        _lblEngineStatus.Text = "📝 內建免安裝 Word (.docx) 文件內容閱讀器（提取完整段落與表格文字）";
                        _fallbackControl = BuildRichTextControl(ExtractDocxPlainText(filePath));
                    }
                    else
                    {
                        _lblEngineStatus.Text = "📝 內建免安裝 Word (.doc) 文件內容閱讀器";
                        _fallbackControl = BuildRichTextControl(DocumentThumbnailEngine.ExtractOle2DocFullText(filePath));
                    }
                }
                else if (ext == ".pptx")
                {
                    _lblEngineStatus.Text = "📽️ 內建免安裝 PowerPoint (.pptx) 投影片內容閱讀器（逐頁顯示簡報文字）";
                    _fallbackControl = BuildRichTextControl(ExtractPptxPlainText(filePath));
                }
                else
                {
                    _lblEngineStatus.Text = "📄 高解析度首頁預覽（點擊右上角「🚀 用原生程式開啟編輯」檢視完整內容）";
                    _fallbackControl = BuildImageCardFallbackControl(filePath);
                }

                if (_fallbackControl != null)
                {
                    _fallbackControl.Dock = DockStyle.Fill;
                    _previewSurface.Controls.Add(_fallbackControl);
                    _fallbackControl.BringToFront();
                }
            }
            catch (Exception ex)
            {
                _lblEngineStatus.Text = "⚠️ 無法直接解析此文件內容，請點擊右上角以原生程式開啟";
                _fallbackControl = BuildRichTextControl("無法內嵌預覽此檔案：\r\n" + filePath + "\r\n\r\n原因：" + ex.Message + "\r\n\r\n請點擊右上角「🚀 用原生程式開啟編輯」。");
                _fallbackControl.Dock = DockStyle.Fill;
                _previewSurface.Controls.Add(_fallbackControl);
            }
        }

        private static bool IsZipMagic(string path)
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

        private static Control BuildRowsGridControl(List<List<string>> rows, string sheetTitle)
        {
            if (rows == null || rows.Count == 0)
                return BuildRichTextControl("（無法從此 Excel 檔案讀取表格資料，請點右上角「用原生程式開啟編輯」）");

            int maxCol = 0;
            foreach (List<string> r in rows) if (r != null && r.Count > maxCol) maxCol = r.Count;
            if (maxCol == 0)
                return BuildRichTextControl("（此工作表無資料）");

            DataGridView dgv = CreateStyledGrid();
            for (int c = 0; c < maxCol; c++)
                dgv.Columns.Add("c" + c, GetExcelColumnName(c));

            for (int r = 0; r < rows.Count; r++)
            {
                object[] vals = new object[maxCol];
                for (int c = 0; c < maxCol; c++)
                    vals[c] = (rows[r] != null && c < rows[r].Count) ? (rows[r][c] ?? "") : "";
                int idx = dgv.Rows.Add(vals);
                dgv.Rows[idx].HeaderCell.Value = (r + 1).ToString();
            }
            return dgv;
        }

        private static Control BuildImageCardFallbackControl(string filePath)
        {
            PictureBox pic = new PictureBox
            {
                BackColor = Color.FromArgb(245, 247, 250),
                SizeMode = PictureBoxSizeMode.Zoom,
                Image = ImageProcessor.LoadHighResDocumentPreview(filePath)
            };
            return pic;
        }

        private static RichTextBox BuildRichTextControl(string content)
        {
            RichTextBox rtb = new RichTextBox
            {
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(30, 41, 59),
                Font = new Font("Microsoft JhengHei UI", 11.0f),
                WordWrap = true,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                Text = string.IsNullOrEmpty(content) ? "（此文件內沒有可讀取的文字內容，請點右上角用原生程式開啟）" : content
            };
            rtb.SelectAll();
            rtb.SelectionIndent = 24;
            rtb.SelectionRightIndent = 24;
            rtb.Select(0, 0);
            return rtb;
        }

        private static DataGridView CreateStyledGrid()
        {
            DataGridView dgv = new DataGridView
            {
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToOrderColumns = false,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                GridColor = Color.FromArgb(226, 232, 240),
                RowHeadersWidth = 48,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
                Font = new Font("Microsoft JhengHei UI", 9.25f)
            };
            dgv.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(241, 245, 249);
            dgv.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(30, 41, 59);
            dgv.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold);
            dgv.EnableHeadersVisualStyles = false;
            return dgv;
        }

        public static string ExtractDocxPlainText(string docxPath)
        {
            StringBuilder sb = new StringBuilder();
            using (FileStream fs = new FileStream(docxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (Package pkg = Package.Open(fs, FileMode.Open, FileAccess.Read))
            {
                Uri docUri = new Uri("/word/document.xml", UriKind.Relative);
                if (!pkg.PartExists(docUri)) return "";
                PackagePart part = pkg.GetPart(docUri);
                XmlDocument xml = new XmlDocument();
                using (Stream ps = part.GetStream(FileMode.Open, FileAccess.Read))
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
                        if (texts != null)
                        {
                            foreach (XmlNode t in texts)
                                line.Append(t.InnerText);
                        }
                        if (line.Length > 0)
                            sb.AppendLine(line.ToString());
                        else
                            sb.AppendLine();
                    }
                }
            }
            return sb.ToString().Trim();
        }

        public static string ExtractPptxPlainText(string pptxPath)
        {
            StringBuilder sb = new StringBuilder();
            using (FileStream fs = new FileStream(pptxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (Package pkg = Package.Open(fs, FileMode.Open, FileAccess.Read))
            {
                List<PackagePart> slides = new List<PackagePart>();
                foreach (PackagePart part in pkg.GetParts())
                {
                    string u = part.Uri.ToString().ToLowerInvariant();
                    if (u.StartsWith("/ppt/slides/slide") && u.EndsWith(".xml"))
                        slides.Add(part);
                }

                slides.Sort((a, b) => ExtractSlideNumber(a.Uri.ToString()).CompareTo(ExtractSlideNumber(b.Uri.ToString())));

                int idx = 1;
                foreach (PackagePart slidePart in slides)
                {
                    sb.AppendLine(string.Format("══════════  第 {0} 頁投影片  ══════════", idx++));
                    XmlDocument xml = new XmlDocument();
                    using (Stream ps = slidePart.GetStream(FileMode.Open, FileAccess.Read))
                        xml.Load(ps);

                    XmlNamespaceManager nsmgr = new XmlNamespaceManager(xml.NameTable);
                    nsmgr.AddNamespace("a", "http://schemas.openxmlformats.org/drawingml/2006/main");

                    XmlNodeList paragraphs = xml.SelectNodes("//a:p", nsmgr);
                    if (paragraphs != null)
                    {
                        foreach (XmlNode p in paragraphs)
                        {
                            StringBuilder line = new StringBuilder();
                            XmlNodeList texts = p.SelectNodes(".//a:t", nsmgr);
                            if (texts != null)
                            {
                                foreach (XmlNode t in texts)
                                    line.Append(t.InnerText);
                            }
                            if (line.Length > 0)
                                sb.AppendLine("  " + line.ToString());
                        }
                    }
                    sb.AppendLine();
                }
            }
            return sb.ToString().Trim();
        }

        private static int ExtractSlideNumber(string uriStr)
        {
            string digits = "";
            foreach (char ch in uriStr)
                if (char.IsDigit(ch)) digits += ch;
            int n;
            return int.TryParse(digits, out n) ? n : 9999;
        }

        private static Control BuildCsvGridControl(string csvPath)
        {
            DataGridView dgv = CreateStyledGrid();
            string[] lines = File.ReadAllLines(csvPath, Encoding.UTF8);
            List<string[]> rows = new List<string[]>();
            int maxCols = 0;
            int limit = Math.Min(lines.Length, 1000);

            for (int i = 0; i < limit; i++)
            {
                string[] cols = ParseCsvLine(lines[i]);
                if (cols.Length > maxCols) maxCols = cols.Length;
                rows.Add(cols);
            }

            if (maxCols == 0) return BuildRichTextControl("（空的 CSV 檔案）");

            for (int c = 0; c < maxCols; c++)
            {
                string hdr = (rows.Count > 0 && c < rows[0].Length && !string.IsNullOrEmpty(rows[0][c]))
                    ? rows[0][c]
                    : GetExcelColumnName(c);
                dgv.Columns.Add("col" + c, hdr);
            }

            for (int r = 1; r < rows.Count; r++)
            {
                object[] vals = new object[maxCols];
                for (int c = 0; c < maxCols; c++)
                    vals[c] = (c < rows[r].Length) ? rows[r][c] : "";
                int rowIdx = dgv.Rows.Add(vals);
                dgv.Rows[rowIdx].HeaderCell.Value = (r + 1).ToString();
            }
            return dgv;
        }

        private static string[] ParseCsvLine(string line)
        {
            List<string> res = new List<string>();
            StringBuilder cur = new StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"')
                {
                    if (inQuotes && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                    else inQuotes = !inQuotes;
                }
                else if (c == ',' && !inQuotes)
                {
                    res.Add(cur.ToString());
                    cur.Length = 0;
                }
                else cur.Append(c);
            }
            res.Add(cur.ToString());
            return res.ToArray();
        }

        private static Control BuildXlsxTabControl(string xlsxPath)
        {
            TabControl tabs = new TabControl { Font = new Font("Microsoft JhengHei UI", 9.0f) };

            using (FileStream fs = new FileStream(xlsxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (Package pkg = Package.Open(fs, FileMode.Open, FileAccess.Read))
            {
                // 1. Read shared strings table
                List<string> sharedStrings = new List<string>();
                Uri ssUri = new Uri("/xl/sharedStrings.xml", UriKind.Relative);
                if (pkg.PartExists(ssUri))
                {
                    XmlDocument ssXml = new XmlDocument();
                    using (Stream s = pkg.GetPart(ssUri).GetStream(FileMode.Open, FileAccess.Read))
                        ssXml.Load(s);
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

                // 2. Collect worksheet parts
                List<PackagePart> sheets = new List<PackagePart>();
                foreach (PackagePart p in pkg.GetParts())
                {
                    string u = p.Uri.ToString().ToLowerInvariant();
                    if (u.StartsWith("/xl/worksheets/sheet") && u.EndsWith(".xml"))
                        sheets.Add(p);
                }
                sheets.Sort((a, b) => ExtractSlideNumber(a.Uri.ToString()).CompareTo(ExtractSlideNumber(b.Uri.ToString())));

                int sheetNum = 1;
                foreach (PackagePart sp in sheets)
                {
                    TabPage tp = new TabPage("工作表 " + sheetNum++);
                    DataGridView dgv = CreateStyledGrid();
                    dgv.Dock = DockStyle.Fill;

                    XmlDocument sx = new XmlDocument();
                    using (Stream s = sp.GetStream(FileMode.Open, FileAccess.Read))
                        sx.Load(s);
                    XmlNamespaceManager ns = new XmlNamespaceManager(sx.NameTable);
                    ns.AddNamespace("x", "http://schemas.openxmlformats.org/spreadsheetml/2006/main");

                    XmlNodeList rowNodes = sx.SelectNodes("//x:sheetData/x:row", ns);
                    List<Dictionary<int, string>> parsedRows = new List<Dictionary<int, string>>();
                    int maxCol = 0;

                    if (rowNodes != null)
                    {
                        int rCount = 0;
                        foreach (XmlNode rn in rowNodes)
                        {
                            if (++rCount > 500) break;
                            Dictionary<int, string> rowMap = new Dictionary<int, string>();
                            int autoCol = 0;
                            XmlNodeList cells = rn.SelectNodes("x:c", ns);
                            if (cells != null)
                            {
                                foreach (XmlNode cn in cells)
                                {
                                    string rAttr = (cn.Attributes != null && cn.Attributes["r"] != null) ? cn.Attributes["r"].Value : "";
                                    int colIdx = string.IsNullOrEmpty(rAttr) ? autoCol : ParseExcelColIndex(rAttr);
                                    autoCol = colIdx + 1;
                                    if (colIdx + 1 > maxCol) maxCol = colIdx + 1;

                                    string tAttr = (cn.Attributes != null && cn.Attributes["t"] != null) ? cn.Attributes["t"].Value : "";
                                    string val = "";
                                    if (tAttr == "inlineStr")
                                    {
                                        XmlNode isNode = cn.SelectSingleNode("x:is", ns);
                                        if (isNode != null) val = isNode.InnerText;
                                    }
                                    else
                                    {
                                        XmlNode vNode = cn.SelectSingleNode("x:v", ns);
                                        if (vNode != null)
                                        {
                                            val = vNode.InnerText;
                                            int ssIdx;
                                            if (tAttr == "s" && int.TryParse(val, out ssIdx) && ssIdx >= 0 && ssIdx < sharedStrings.Count)
                                                val = sharedStrings[ssIdx];
                                        }
                                    }
                                    rowMap[colIdx] = val;
                                }
                            }
                            parsedRows.Add(rowMap);
                        }
                    }

                    maxCol = Math.Min(maxCol, 40);
                    for (int c = 0; c < maxCol; c++)
                        dgv.Columns.Add("c" + c, GetExcelColumnName(c));

                    for (int r = 0; r < parsedRows.Count; r++)
                    {
                        object[] vals = new object[maxCol];
                        for (int c = 0; c < maxCol; c++)
                        {
                            string v;
                            vals[c] = parsedRows[r].TryGetValue(c, out v) ? v : "";
                        }
                        int idx = dgv.Rows.Add(vals);
                        dgv.Rows[idx].HeaderCell.Value = (r + 1).ToString();
                    }

                    tp.Controls.Add(dgv);
                    tabs.TabPages.Add(tp);
                }
            }

            if (tabs.TabPages.Count == 0)
                return BuildRichTextControl("（此 Excel 檔案沒有可讀取的工作表資料）");

            return tabs;
        }

        private static int ParseExcelColIndex(string cellRef)
        {
            int col = 0;
            foreach (char ch in cellRef)
            {
                if (char.IsLetter(ch))
                    col = col * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
                else break;
            }
            return Math.Max(0, col - 1);
        }

        private static string GetExcelColumnName(int colIdx)
        {
            string name = "";
            int n = colIdx + 1;
            while (n > 0)
            {
                int rem = (n - 1) % 26;
                name = (char)('A' + rem) + name;
                n = (n - 1) / 26;
            }
            return name;
        }

        #endregion
    }
}
