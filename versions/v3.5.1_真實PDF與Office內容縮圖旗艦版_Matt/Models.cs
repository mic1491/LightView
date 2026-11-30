using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LightView
{
    public class PhotoAdjustment
    {
        public int Brightness { get; set; } // -100 to +100
        public int Contrast { get; set; }   // -100 to +100
        public int Highlights { get; set; } // -100 to +100
        public int Shadows { get; set; }    // -100 to +100
        public int Rotation { get; set; }   // 0, 90, 180, 270

        public bool HasAdjustments
        {
            get
            {
                return Brightness != 0 || Contrast != 0 || Highlights != 0 || Shadows != 0 || (Rotation % 360) != 0;
            }
        }

        public PhotoAdjustment Clone()
        {
            return new PhotoAdjustment
            {
                Brightness = this.Brightness,
                Contrast = this.Contrast,
                Highlights = this.Highlights,
                Shadows = this.Shadows,
                Rotation = this.Rotation
            };
        }

        public void Reset()
        {
            Brightness = 0;
            Contrast = 0;
            Highlights = 0;
            Shadows = 0;
            Rotation = 0;
        }
    }

    public enum MediaItemKind
    {
        Image = 0,
        Video = 1,
        Audio = 2,
        Document = 3
    }

    public class PhotoItem
    {
        public string FilePath { get; set; }
        public string DisplayTitle { get; set; }
        public string FileName { get { return !string.IsNullOrEmpty(DisplayTitle) ? DisplayTitle : Path.GetFileName(FilePath); } }
        public long FileSize { get; set; }
        public MediaItemKind Kind { get; set; }
        public bool IsVideo { get { return Kind == MediaItemKind.Video; } }
        public bool IsAudio { get { return Kind == MediaItemKind.Audio; } }
        public bool IsDocument { get { return Kind == MediaItemKind.Document; } }
        public bool IsMedia { get { return Kind == MediaItemKind.Video || Kind == MediaItemKind.Audio; } }
        public bool IsImage { get { return Kind == MediaItemKind.Image; } }
        public PhotoAdjustment Adjustment { get; set; }
        public bool Selected { get; set; }
        public bool ExportedSinceLastEdit { get; set; }
        public Bitmap RawThumbnail { get; set; }
        public Bitmap Thumbnail { get; set; }

        public PhotoItem(string path)
        {
            FilePath = path;
            Kind = ImageProcessor.GetMediaKind(path);
            try
            {
                FileInfo fi = new FileInfo(path);
                FileSize = fi.Exists ? fi.Length : 0;
            }
            catch { FileSize = 0; }
            Adjustment = new PhotoAdjustment();
            Selected = false;
            ExportedSinceLastEdit = true;
        }

        public void EnsureThumbnailLoaded()
        {
            if (RawThumbnail != null) return;
            try
            {
                RawThumbnail = ImageProcessor.LoadFastThumbnail(FilePath, 180, 180);
                UpdateAdjustedThumbnail();
            }
            catch { }
        }

        public void UpdateAdjustedThumbnail()
        {
            if (RawThumbnail == null) return;
            try
            {
                if (IsMedia || IsDocument || !Adjustment.HasAdjustments)
                {
                    Bitmap old = Thumbnail;
                    Thumbnail = RawThumbnail;
                    if (old != null && old != RawThumbnail) old.Dispose();
                    return;
                }
                Bitmap newThumb = ImageProcessor.ApplyAdjustments(RawThumbnail, Adjustment);
                Bitmap prev = Thumbnail;
                Thumbnail = newThumb;
                if (prev != null && prev != RawThumbnail) prev.Dispose();
            }
            catch { }
        }
    }

    public enum WallpaperBgMode
    {
        BlurredGlass = 0,
        AutoGradient = 1,
        SolidBlack = 2,
        SolidWhite = 3,
        CustomColor = 4
    }

    public class WallpaperSettings
    {
        public bool IsPhoneMode { get; set; }
        public int TargetWidth { get; set; }
        public int TargetHeight { get; set; }
        public float Scale { get; set; }          // 1.0f = fit inside full canvas
        public float OffsetX { get; set; }        // normalized -1.0 to +1.0 relative to canvas width
        public float OffsetY { get; set; }        // normalized -1.0 to +1.0 relative to canvas height
        public WallpaperBgMode BgMode { get; set; }
        public int BlurStrength { get; set; }     // 5 to 60
        public int BgDarken { get; set; }         // -50 to +80 (positive = darken background)
        public Color CustomBgColor { get; set; }
        public bool DrawDropShadow { get; set; }
        public bool ShowSafeZoneOverlay { get; set; }
        public bool IsPhoneHomeScreenOverlay { get; set; } // false = Lock Screen (09:41), true = Apple Home Screen (App Icons + Dock)

        public WallpaperSettings()
        {
            IsPhoneMode = false;
            Rectangle screen = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            TargetWidth = screen.Width > 0 ? screen.Width : 1920;
            TargetHeight = screen.Height > 0 ? screen.Height : 1080;
            Scale = 1.0f;
            OffsetX = 0f;
            OffsetY = 0f;
            BgMode = WallpaperBgMode.BlurredGlass;
            BlurStrength = 28;
            BgDarken = 0; // Fresh airy glass by default
            CustomBgColor = Color.FromArgb(240, 244, 248);
            DrawDropShadow = true;
            ShowSafeZoneOverlay = true;
            IsPhoneHomeScreenOverlay = true; // Default to Apple Home Screen with icons when in phone mode
        }
    }

    public static class ImageProcessor
    {
        public static readonly string[] ImageExtensions = new string[]
        {
            ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".heif", ".hif", ".avif", ".jxl", ".ico",
            ".arw", ".cr2", ".cr3", ".nef", ".dng", ".orf", ".rw2", ".raf", ".pef", ".srw"
        };

        public static readonly string[] VideoExtensions = new string[]
        {
            ".mp4", ".mkv", ".mov", ".qt", ".avi", ".wmv", ".flv", ".webm", ".mpg", ".mpeg", ".m4v", ".3gp", ".ts", ".m2ts", ".mts", ".vob"
        };

        public static readonly string[] AudioExtensions = new string[]
        {
            ".mp3", ".wav", ".flac", ".m4a", ".aac", ".wma", ".ogg", ".ac3", ".ape", ".opus"
        };

        public static readonly string[] DocumentExtensions = new string[]
        {
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".csv", ".ppt", ".pptx"
        };

        public static readonly string[] DiscAndPlaylistExtensions = new string[]
        {
            ".iso", ".ifo", ".bdmv", ".m3u", ".m3u8", ".pls"
        };

        public static readonly string[] SupportedExtensions = new string[]
        {
            ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".heif", ".hif", ".avif", ".jxl", ".ico",
            ".arw", ".cr2", ".cr3", ".nef", ".dng", ".orf", ".rw2", ".raf", ".pef", ".srw",
            ".mp4", ".mkv", ".mov", ".qt", ".avi", ".wmv", ".flv", ".webm", ".mpg", ".mpeg", ".m4v", ".3gp", ".ts", ".m2ts", ".mts", ".vob",
            ".mp3", ".wav", ".flac", ".m4a", ".aac", ".wma", ".ogg", ".ac3", ".ape", ".opus",
            ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".csv", ".ppt", ".pptx"
        };

        public static bool IsHeicFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".heic" || ext == ".heif" || ext == ".hif";
        }

        public static MediaItemKind GetMediaKind(string path)
        {
            if (string.IsNullOrEmpty(path)) return MediaItemKind.Image;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            foreach (string v in VideoExtensions)
                if (ext == v) return MediaItemKind.Video;
            foreach (string a in AudioExtensions)
                if (ext == a) return MediaItemKind.Audio;
            foreach (string d in DocumentExtensions)
                if (ext == d) return MediaItemKind.Document;
            return MediaItemKind.Image;
        }

        public static bool IsSupportedImageFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            foreach (string s in ImageExtensions)
            {
                if (ext == s) return true;
            }
            return false;
        }

        public static bool IsSupportedFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            foreach (string s in SupportedExtensions)
            {
                if (ext == s) return true;
            }
            return false;
        }

        public static Bitmap LoadBitmapUnlocked(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            bool preferWic = (ext == ".heic" || ext == ".heif" || ext == ".hif" || ext == ".webp" || ext == ".avif" || ext == ".jxl" ||
                              ext == ".arw" || ext == ".cr2" || ext == ".cr3" || ext == ".nef" || ext == ".dng" || ext == ".orf" || ext == ".rw2" || ext == ".raf" || ext == ".pef" || ext == ".srw");

            // 1. Standard GDI+ decoder for classic formats (JPG, PNG, BMP, GIF, TIFF, ICO)
            if (!preferWic)
            {
                try
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (Image img = Image.FromStream(fs, false, false))
                    {
                        Bitmap bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.Clear(Color.Black);
                            g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height));
                        }
                        try
                        {
                            const int ExifOrientationId = 0x0112;
                            if (Array.IndexOf(img.PropertyIdList, ExifOrientationId) >= 0)
                            {
                                PropertyItem prop = img.GetPropertyItem(ExifOrientationId);
                                int val = BitConverter.ToUInt16(prop.Value, 0);
                                RotateFlipType rf = RotateFlipType.RotateNoneFlipNone;
                                if (val == 3) rf = RotateFlipType.Rotate180FlipNone;
                                else if (val == 6) rf = RotateFlipType.Rotate90FlipNone;
                                else if (val == 8) rf = RotateFlipType.Rotate270FlipNone;
                                if (rf != RotateFlipType.RotateNoneFlipNone)
                                    bmp.RotateFlip(rf);
                            }
                        }
                        catch { }
                        return bmp;
                    }
                }
                catch { }
            }

            // 2. WPF Windows Imaging Component (WIC) BitmapDecoder — natively decodes iPhone HEIC / HEIF, WebP, RAW, TIFF at full resolution!
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(
                        fs,
                        System.Windows.Media.Imaging.BitmapCreateOptions.None,
                        System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);

                    if (decoder.Frames != null && decoder.Frames.Count > 0)
                    {
                        System.Windows.Media.Imaging.BitmapSource frame = decoder.Frames[0];
                        if (frame.Format != System.Windows.Media.PixelFormats.Bgra32 &&
                            frame.Format != System.Windows.Media.PixelFormats.Pbgra32)
                        {
                            frame = new System.Windows.Media.Imaging.FormatConvertedBitmap(
                                frame, System.Windows.Media.PixelFormats.Bgra32, null, 0);
                        }

                        int w = frame.PixelWidth;
                        int h = frame.PixelHeight;
                        Bitmap wicBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                        BitmapData bData = wicBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                        try
                        {
                            frame.CopyPixels(System.Windows.Int32Rect.Empty, bData.Scan0, bData.Stride * h, bData.Stride);
                        }
                        finally
                        {
                            wicBmp.UnlockBits(bData);
                        }
                        return wicBmp;
                    }
                }
            }
            catch { }

            // 3. Windows Shell High-Resolution Image Factory (IShellItemImageFactory up to 4096px) for HEIC / WebP / RAW
            try
            {
                IShellItemImageFactory factory;
                Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                int hr = SHCreateItemFromParsingName(path, IntPtr.Zero, iid, out factory);
                if (hr == 0 && factory != null)
                {
                    IntPtr hBmp = IntPtr.Zero;
                    // 0x08 = SIIGBF_THUMBNAILONLY (ensures real image content, not generic file icon)
                    hr = factory.GetImage(new Win32Size(3840, 3840), 0x08, out hBmp);
                    Marshal.FinalReleaseComObject(factory);
                    if (hr == 0 && hBmp != IntPtr.Zero)
                    {
                        try
                        {
                            using (Bitmap shellBmp = Image.FromHbitmap(hBmp))
                            {
                                return new Bitmap(shellBmp);
                            }
                        }
                        finally
                        {
                            DeleteObject(hBmp);
                        }
                    }
                }
            }
            catch { }

            // 4. Universal HEIC / HEIF / AVIF Decoder Bridge (via local Python pillow-heif if WIC HEIF codec is absent)
            if (preferWic)
            {
                Bitmap pyBmp = TryDecodeHeicViaPythonBridge(path);
                if (pyBmp != null) return pyBmp;
            }

            throw new Exception("系統缺少此格式的解碼器 (" + ext.ToUpperInvariant() + ")，將為您啟動自動安裝解碼器。");
        }

        public static string FindPythonExecutable()
        {
            string localPy = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Programs\Python\Python315\python.exe");
            if (File.Exists(localPy)) return localPy;

            string progRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Programs\Python");
            if (Directory.Exists(progRoot))
            {
                foreach (string dir in Directory.GetDirectories(progRoot, "Python*"))
                {
                    string candidate = Path.Combine(dir, "python.exe");
                    if (File.Exists(candidate)) return candidate;
                }
            }
            return "python.exe";
        }

        private static Bitmap TryDecodeHeicViaPythonBridge(string path)
        {
            try
            {
                string pyExe = FindPythonExecutable();
                string tempPng = Path.Combine(Path.GetTempPath(), "lv_heic_" + Guid.NewGuid().ToString("N") + ".jpg");
                string script =
                    "import sys, importlib.util; from PIL import Image, ImageOps; " +
                    "importlib.util.find_spec('pillow_heif') and __import__('pillow_heif').register_heif_opener(); " +
                    "importlib.util.find_spec('pillow_avif') and __import__('pillow_avif'); " +
                    "im = ImageOps.exif_transpose(Image.open(sys.argv[1])); " +
                    "im = im.convert('RGBA') if 'A' in im.getbands() else im.convert('RGB'); " +
                    "im.save(sys.argv[2], 'PNG')";
                tempPng = Path.Combine(Path.GetTempPath(), "lv_heic_" + Guid.NewGuid().ToString("N") + ".png");

                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = pyExe,
                    Arguments = string.Format("-c \"{0}\" \"{1}\" \"{2}\"", script, path, tempPng),
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(15000);
                }

                if (File.Exists(tempPng))
                {
                    try
                    {
                        using (FileStream fs = new FileStream(tempPng, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (Image img = Image.FromStream(fs, false, false))
                        {
                            return new Bitmap(img);
                        }
                    }
                    finally
                    {
                        try { File.Delete(tempPng); } catch { }
                    }
                }
            }
            catch { }
            return null;
        }

        public static Bitmap CreateCenterCropThumbnail(Bitmap source, int tw, int th)
        {
            if (source == null) return null;
            Bitmap thumb = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(thumb))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.Bilinear;
                float scale = Math.Max((float)tw / source.Width, (float)th / source.Height);
                float dw = source.Width * scale;
                float dh = source.Height * scale;
                g.DrawImage(source, (tw - dw) * 0.5f, (th - dh) * 0.5f, dw, dh);
            }
            return thumb;
        }

        public static Bitmap CreateDisplayBitmap(Bitmap source, int maxEdge)
        {
            if (source == null) return null;
            int longEdge = Math.Max(source.Width, source.Height);
            if (longEdge <= maxEdge)
                return new Bitmap(source);

            float scale = (float)maxEdge / longEdge;
            int nw = Math.Max(1, (int)Math.Round(source.Width * scale));
            int nh = Math.Max(1, (int)Math.Round(source.Height * scale));
            Bitmap bmp = new Bitmap(nw, nh, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.DrawImage(source, 0, 0, nw, nh);
            }
            return bmp;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Win32Size
        {
            public int cx;
            public int cy;
            public Win32Size(int x, int y) { cx = x; cy = y; }
        }

        [ComImport]
        [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage([In, MarshalAs(UnmanagedType.Struct)] Win32Size size, int flags, out IntPtr phbm);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(
            [In, MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            [In, MarshalAs(UnmanagedType.LPStruct)] Guid riid,
            [Out, MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        public static Bitmap LoadFastThumbnail(string path, int tw, int th)
        {
            MediaItemKind kind = GetMediaKind(path);

            // For Audio files, render a Fresh Apple Music style Coral-Pink Squircle Thumbnail
            if (kind == MediaItemKind.Audio)
            {
                Bitmap audioThumb = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(audioThumb))
                {
                    AppleTheme.DrawSquircleBadge(
                        g,
                        new RectangleF(0, 0, tw, th),
                        Color.FromArgb(251, 113, 133),
                        Color.FromArgb(225, 29, 72),
                        AppleIconType.Music);
                }
                return audioThumb;
            }

            // 0. For Document files (PDF / Word .doc/.docx / Excel .xls/.xlsx/.csv / PowerPoint .ppt/.pptx):
            // Render REAL visual content thumbnails first (WinRT PDF page-1 rasterizer + OpenXML/OLE2 real text & spreadsheet grid cards!)
            if (kind == MediaItemKind.Document)
            {
                Bitmap realDocThumb = DocumentThumbnailEngine.RenderDocumentThumbnail(path, tw, th);
                if (realDocThumb != null) return realDocThumb;
            }

            // 1. Fastest path: Windows Shell Hardware Thumbnail Cache (<1ms per photo OR video frame!)
            // Use SIIGBF_THUMBNAILONLY (0x08) for Documents so Windows NEVER hands back a black-alpha file icon!
            try
            {
                IShellItemImageFactory factory;
                Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                int hr = SHCreateItemFromParsingName(path, IntPtr.Zero, iid, out factory);
                if (hr == 0 && factory != null)
                {
                    IntPtr hBmp = IntPtr.Zero;
                    int flags = (kind == MediaItemKind.Document) ? 0x08 : 0x01;
                    hr = factory.GetImage(new Win32Size(tw, th), flags, out hBmp);
                    Marshal.FinalReleaseComObject(factory);
                    if (hr == 0 && hBmp != IntPtr.Zero)
                    {
                        try
                        {
                            using (Bitmap shellBmp = Image.FromHbitmap(hBmp))
                            {
                                Bitmap crop = (kind == MediaItemKind.Document)
                                    ? CreateFitDocumentThumbnail(shellBmp, tw, th, path)
                                    : CreateCenterCropThumbnail(shellBmp, tw, th);
                                if (kind == MediaItemKind.Video)
                                {
                                    OverlayVideoPlayBadge(crop);
                                }
                                return crop;
                            }
                        }
                        finally
                        {
                            DeleteObject(hBmp);
                        }
                    }
                }
            }
            catch { }

            // If Document file (PDF / Word / Excel / PowerPoint) had no Windows Shell thumbnail handler, render a crisp Apple-style Document Preview Card!
            if (kind == MediaItemKind.Document)
            {
                return RenderStyledDocumentCard(path, tw, th);
            }

            // If Video file had no shell thumbnail, render a Fresh Apple TV / Cinema Indigo Squircle Thumbnail
            if (kind == MediaItemKind.Video)
            {
                Bitmap vidThumb = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(vidThumb))
                {
                    AppleTheme.DrawSquircleBadge(
                        g,
                        new RectangleF(0, 0, tw, th),
                        Color.FromArgb(99, 102, 241),
                        Color.FromArgb(67, 56, 202),
                        AppleIconType.Video);
                }
                return vidThumb;
            }

            // 2. Fallback for Images: Direct stream decode into small thumbnail without full-res intermediate bitmap
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (Image img = Image.FromStream(fs, false, false))
            {
                // Check embedded EXIF thumbnail (0x501B) first
                try
                {
                    const int ExifThumbId = 0x501B;
                    if (Array.IndexOf(img.PropertyIdList, ExifThumbId) >= 0)
                    {
                        PropertyItem prop = img.GetPropertyItem(ExifThumbId);
                        if (prop != null && prop.Value != null && prop.Value.Length > 100)
                        {
                            using (MemoryStream ms = new MemoryStream(prop.Value))
                            using (Image exThumb = Image.FromStream(ms, false, false))
                            using (Bitmap exBmp = new Bitmap(exThumb))
                            {
                                return CreateCenterCropThumbnail(exBmp, tw, th);
                            }
                        }
                    }
                }
                catch { }

                Bitmap thumb = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(thumb))
                {
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    float scale = Math.Max((float)tw / img.Width, (float)th / img.Height);
                    float dw = img.Width * scale;
                    float dh = img.Height * scale;
                    g.DrawImage(img, (tw - dw) * 0.5f, (th - dh) * 0.5f, dw, dh);
                }
                return thumb;
            }
        }

        private static void GetDocumentBadgeStyle(string path, out string tag, out Color topCol, out Color botCol)
        {
            string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            if (ext == ".pdf") { tag = "PDF"; topCol = Color.FromArgb(244, 63, 94); botCol = Color.FromArgb(220, 38, 38); }
            else if (ext == ".doc" || ext == ".docx") { tag = "WORD"; topCol = Color.FromArgb(37, 99, 235); botCol = Color.FromArgb(29, 78, 216); }
            else if (ext == ".xls" || ext == ".xlsx" || ext == ".csv") { tag = "EXCEL"; topCol = Color.FromArgb(22, 163, 74); botCol = Color.FromArgb(21, 128, 61); }
            else if (ext == ".ppt" || ext == ".pptx") { tag = "PPT"; topCol = Color.FromArgb(249, 115, 22); botCol = Color.FromArgb(234, 88, 12); }
            else { tag = "DOC"; topCol = Color.FromArgb(100, 116, 139); botCol = Color.FromArgb(71, 85, 105); }
        }

        private static Bitmap CreateFitDocumentThumbnail(Bitmap shellBmp, int tw, int th, string path)
        {
            Bitmap bmp = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.White);

                float sc = Math.Min((float)(tw - 6) / shellBmp.Width, (float)(th - 6) / shellBmp.Height);
                float dw = shellBmp.Width * sc;
                float dh = shellBmp.Height * sc;
                g.DrawImage(shellBmp, (tw - dw) * 0.5f, (th - dh) * 0.5f, dw, dh);

                using (Pen border = new Pen(Color.FromArgb(210, 220, 232), 1f))
                    g.DrawRectangle(border, 0, 0, tw - 1, th - 1);

                OverlayDocumentCornerBadge(g, tw, th, path);
            }
            return bmp;
        }

        public static Bitmap RenderStyledDocumentCard(string path, int w, int h)
        {
            string tag;
            Color c1, c2;
            GetDocumentBadgeStyle(path, out tag, out c1, out c2);

            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(Color.White);

                using (LinearGradientBrush hdr = new LinearGradientBrush(new RectangleF(0, 0, w, h * 0.36f), c1, c2, LinearGradientMode.ForwardDiagonal))
                    g.FillRectangle(hdr, 0, 0, w, h * 0.36f);

                float fontSz = Math.Max(9f, Math.Min(36f, w * 0.16f));
                using (Font f = new Font("Segoe UI", fontSz, FontStyle.Bold))
                using (SolidBrush wb = new SolidBrush(Color.White))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(tag, f, wb, new RectangleF(0, 0, w, h * 0.36f), sf);
                }

                // Subtle simulated document text lines
                float lineY = h * 0.46f;
                float lineH = Math.Max(2f, h * 0.04f);
                using (SolidBrush lb = new SolidBrush(Color.FromArgb(203, 213, 225)))
                {
                    for (int i = 0; i < 4 && lineY < h - 10; i++)
                    {
                        float lw = (i == 3) ? w * 0.52f : w * 0.74f;
                        g.FillRectangle(lb, w * 0.13f, lineY, lw, lineH);
                        lineY += lineH * 2.4f;
                    }
                }

                using (Pen border = new Pen(Color.FromArgb(203, 213, 225), 1.5f))
                    g.DrawRectangle(border, 0.5f, 0.5f, w - 1.5f, h - 1.5f);
            }
            return bmp;
        }

        private static void OverlayDocumentCornerBadge(Graphics g, int w, int h, string path)
        {
            string tag;
            Color c1, c2;
            GetDocumentBadgeStyle(path, out tag, out c1, out c2);

            float bh = Math.Max(16f, h * 0.22f);
            float bw = Math.Max(34f, w * 0.48f);
            RectangleF rect = new RectangleF(w - bw - 3f, h - bh - 3f, bw, bh);
            using (GraphicsPath gp = AppleTheme.CreateRoundedRect(rect, 4f))
            using (SolidBrush bg = new SolidBrush(c2))
            using (Font f = new Font("Segoe UI", Math.Max(6.8f, bh * 0.46f), FontStyle.Bold))
            using (SolidBrush wb = new SolidBrush(Color.White))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.FillPath(bg, gp);
                g.DrawString(tag, f, wb, rect, sf);
            }
        }

        // High-resolution document preview card (renders real PDF page-1 or crisp 520px document content card!)
        public static Bitmap LoadHighResDocumentPreview(string path)
        {
            Bitmap pageBmp = null;
            string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            if (ext == ".pdf")
            {
                pageBmp = DocumentThumbnailEngine.RenderPdfPageBitmap(path, 0, 720, 720, 720, false);
            }
            if (pageBmp == null)
            {
                pageBmp = DocumentThumbnailEngine.RenderDocumentThumbnail(path, 520, 580);
            }
            if (pageBmp == null)
            {
                try
                {
                    IShellItemImageFactory factory;
                    Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                    if (SHCreateItemFromParsingName(path, IntPtr.Zero, iid, out factory) == 0 && factory != null)
                    {
                        IntPtr hBmp = IntPtr.Zero;
                        int hr = factory.GetImage(new Win32Size(512, 512), 0x08, out hBmp);
                        Marshal.FinalReleaseComObject(factory);
                        if (hr == 0 && hBmp != IntPtr.Zero)
                        {
                            try { pageBmp = new Bitmap(Image.FromHbitmap(hBmp)); }
                            finally { DeleteObject(hBmp); }
                        }
                    }
                }
                catch { }
            }

            string tag;
            Color c1, c2;
            GetDocumentBadgeStyle(path, out tag, out c1, out c2);

            int cw = 760, ch = 820;
            Bitmap card = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(card))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(Color.White);

                // Top colored header strip
                using (LinearGradientBrush hdr = new LinearGradientBrush(new Rectangle(0, 0, cw, 68), c1, c2, LinearGradientMode.Horizontal))
                    g.FillRectangle(hdr, 0, 0, cw, 68);

                using (Font badgeF = new Font("Segoe UI", 14f, FontStyle.Bold))
                using (Font nameF = new Font("Microsoft JhengHei UI", 12.5f, FontStyle.Bold))
                using (SolidBrush wb = new SolidBrush(Color.White))
                using (StringFormat sfL = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.DrawString("[" + tag + "]  " + Path.GetFileName(path), nameF, wb, new RectangleF(22, 0, cw - 44, 68), sfL);
                }

                // Center preview image or styled large vector page
                RectangleF previewArea = new RectangleF(40, 92, cw - 80, 580);
                if (pageBmp != null)
                {
                    using (pageBmp)
                    {
                        float sc = Math.Min(previewArea.Width / pageBmp.Width, previewArea.Height / pageBmp.Height);
                        float dw = pageBmp.Width * sc;
                        float dh = pageBmp.Height * sc;
                        float dx = previewArea.X + (previewArea.Width - dw) * 0.5f;
                        float dy = previewArea.Y + (previewArea.Height - dh) * 0.5f;
                        using (SolidBrush sh = new SolidBrush(Color.FromArgb(25, 15, 23, 42)))
                            g.FillRectangle(sh, dx + 4, dy + 6, dw, dh);
                        g.DrawImage(pageBmp, dx, dy, dw, dh);
                        using (Pen bp = new Pen(Color.FromArgb(215, 224, 235), 1.2f))
                            g.DrawRectangle(bp, dx, dy, dw, dh);
                    }
                }
                else
                {
                    using (Bitmap fallbackDoc = RenderStyledDocumentCard(path, 380, 480))
                    {
                        g.DrawImage(fallbackDoc, (cw - 380) * 0.5f, 130, 380, 480);
                    }
                }

                // Bottom open prompt pill
                FileInfo fi = new FileInfo(path);
                string meta = string.Format("檔案大小：{0:F1} KB   ·   修改時間：{1:yyyy/MM/dd HH:mm}   ·   雙擊畫面或按 Enter 用系統原生軟體開啟",
                    fi.Exists ? fi.Length / 1024.0 : 0, fi.Exists ? fi.LastWriteTime : DateTime.Now);
                RectangleF footRect = new RectangleF(36, ch - 84, cw - 72, 46);
                using (GraphicsPath gp = AppleTheme.CreateRoundedRect(footRect, 12f))
                using (SolidBrush fb = new SolidBrush(Color.FromArgb(241, 245, 249)))
                using (Font ff = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(51, 65, 85)))
                using (StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.FillPath(fb, gp);
                    g.DrawString(meta, ff, tb, footRect, csf);
                }

                using (Pen outer = new Pen(Color.FromArgb(203, 213, 225), 1.5f))
                    g.DrawRectangle(outer, 0.5f, 0.5f, cw - 1.5f, ch - 1.5f);
            }
            return card;
        }

        private static void OverlayVideoPlayBadge(Bitmap bmp)
        {
            if (bmp == null) return;
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float r = Math.Min(bmp.Width, bmp.Height) * 0.24f;
                float cx = bmp.Width * 0.5f;
                float cy = bmp.Height * 0.5f;
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(180, 15, 23, 42)))
                using (SolidBrush fg = new SolidBrush(Color.White))
                {
                    g.FillEllipse(bg, cx - r, cy - r, r * 2f, r * 2f);
                    PointF[] tri = new PointF[]
                    {
                        new PointF(cx - r * 0.32f, cy - r * 0.45f),
                        new PointF(cx - r * 0.32f, cy + r * 0.45f),
                        new PointF(cx + r * 0.48f, cy)
                    };
                    g.FillPolygon(fg, tri);
                }
            }
        }

        public static Bitmap ApplyAdjustments(Bitmap source, PhotoAdjustment adj)
        {
            if (source == null) return null;
            Bitmap result = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.DrawImage(source, 0, 0, source.Width, source.Height);
            }

            if (adj == null || !adj.HasAdjustments)
                return result;

            if (adj.Brightness != 0 || adj.Contrast != 0 || adj.Highlights != 0 || adj.Shadows != 0)
            {
                // Precompute 256-entry lookup table for tone adjustments
                byte[] lut = BuildToneLut(adj.Brightness, adj.Contrast, adj.Highlights, adj.Shadows);

                Rectangle rect = new Rectangle(0, 0, result.Width, result.Height);
                BitmapData data = result.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                try
                {
                    int bytes = Math.Abs(data.Stride) * result.Height;
                    byte[] buffer = new byte[bytes];
                    Marshal.Copy(data.Scan0, buffer, 0, bytes);

                    for (int i = 0; i < bytes; i += 4)
                    {
                        buffer[i] = lut[buffer[i]];         // B
                        buffer[i + 1] = lut[buffer[i + 1]]; // G
                        buffer[i + 2] = lut[buffer[i + 2]]; // R
                    }

                    Marshal.Copy(buffer, 0, data.Scan0, bytes);
                }
                finally
                {
                    result.UnlockBits(data);
                }
            }

            int rot = ((adj.Rotation % 360) + 360) % 360;
            if (rot == 90) result.RotateFlip(RotateFlipType.Rotate90FlipNone);
            else if (rot == 180) result.RotateFlip(RotateFlipType.Rotate180FlipNone);
            else if (rot == 270) result.RotateFlip(RotateFlipType.Rotate270FlipNone);

            return result;
        }

        private static byte[] BuildToneLut(int brightness, int contrast, int highlights, int shadows)
        {
            byte[] lut = new byte[256];
            double bOffset = brightness * 1.4; // -140..+140
            double cFactor = Math.Pow((100.0 + contrast) / 100.0, 2.0);
            double sStrength = shadows / 100.0;    // -1..+1
            double hStrength = highlights / 100.0; // -1..+1

            for (int i = 0; i < 256; i++)
            {
                double x = i / 255.0;

                // Shadows affect dark regions (weight (1-x)^2)
                if (sStrength != 0)
                {
                    double shadowWeight = (1.0 - x) * (1.0 - x);
                    x += sStrength * 0.45 * shadowWeight;
                }

                // Highlights affect bright regions (weight x^2)
                if (hStrength != 0)
                {
                    double highlightWeight = x * x;
                    x += hStrength * 0.45 * highlightWeight;
                }

                // Brightness
                x += (bOffset / 255.0);

                // Contrast around 0.5
                x = (x - 0.5) * cFactor + 0.5;

                int finalVal = (int)Math.Round(x * 255.0);
                if (finalVal < 0) finalVal = 0;
                if (finalVal > 255) finalVal = 255;
                lut[i] = (byte)finalVal;
            }
            return lut;
        }

        public static void AutoExposure(Bitmap source, PhotoAdjustment adj)
        {
            if (source == null || adj == null) return;

            // Sample image luminance
            int stepX = Math.Max(1, source.Width / 100);
            int stepY = Math.Max(1, source.Height / 100);
            long sumLum = 0;
            long count = 0;
            int darkCount = 0;
            int brightCount = 0;

            Rectangle rect = new Rectangle(0, 0, source.Width, source.Height);
            BitmapData data = source.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = Math.Abs(data.Stride);
                byte[] buffer = new byte[stride * source.Height];
                Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);

                for (int y = 0; y < source.Height; y += stepY)
                {
                    int row = y * stride;
                    for (int x = 0; x < source.Width; x += stepX)
                    {
                        int idx = row + x * 4;
                        int b = buffer[idx];
                        int g = buffer[idx + 1];
                        int r = buffer[idx + 2];
                        int lum = (r * 77 + g * 150 + b * 29) >> 8;
                        sumLum += lum;
                        if (lum < 55) darkCount++;
                        if (lum > 210) brightCount++;
                        count++;
                    }
                }
            }
            finally
            {
                source.UnlockBits(data);
            }

            if (count == 0) return;
            double avgLum = (double)sumLum / count;
            double darkRatio = (double)darkCount / count;
            double brightRatio = (double)brightCount / count;

            // Target average luminance around 128
            int targetBrightness = (int)Math.Round((128.0 - avgLum) * 0.45);
            targetBrightness = Math.Max(-45, Math.Min(45, targetBrightness));

            int targetShadows = darkRatio > 0.25 ? (int)Math.Min(45, (darkRatio - 0.15) * 90) : 0;
            int targetHighlights = brightRatio > 0.20 ? -(int)Math.Min(40, (brightRatio - 0.10) * 80) : 0;
            int targetContrast = (darkRatio < 0.08 && brightRatio < 0.08) ? 15 : 8;

            adj.Brightness = targetBrightness;
            adj.Contrast = targetContrast;
            adj.Shadows = targetShadows;
            adj.Highlights = targetHighlights;
        }

        // Returns the unobstructed safe zone rectangle in target canvas coordinates
        public static RectangleF GetSafeZoneRect(int canvasWidth, int canvasHeight, bool isPhoneMode)
        {
            if (isPhoneMode)
            {
                // Phone lock screen:
                // Top ~27% is covered by status bar, lock icon, date, large clock & widgets
                // Bottom ~13% is covered by flashlight/camera buttons and home indicator
                // Side margins ~4%
                float topMargin = canvasHeight * 0.27f;
                float bottomMargin = canvasHeight * 0.13f;
                float sideMargin = canvasWidth * 0.04f;
                return new RectangleF(
                    sideMargin,
                    topMargin,
                    canvasWidth - sideMargin * 2f,
                    canvasHeight - topMargin - bottomMargin);
            }
            else
            {
                // Windows Desktop:
                // Bottom ~6% is covered by Windows Taskbar
                // Top/Sides ~3% breathing room so subject isn't clipped at screen edges
                float topMargin = canvasHeight * 0.03f;
                float bottomMargin = canvasHeight * 0.065f;
                float sideMargin = canvasWidth * 0.03f;
                return new RectangleF(
                    sideMargin,
                    topMargin,
                    canvasWidth - sideMargin * 2f,
                    canvasHeight - topMargin - bottomMargin);
            }
        }

        // Automatically calculates Scale, OffsetX, OffsetY so the entire photo is centered inside the Safe Zone
        public static void FitPhotoToSafeZone(Bitmap photo, WallpaperSettings settings)
        {
            if (photo == null || settings == null) return;
            RectangleF safe = GetSafeZoneRect(settings.TargetWidth, settings.TargetHeight, settings.IsPhoneMode);

            // Base scale (Scale = 1.0) fits the photo inside (TargetWidth, TargetHeight)
            float baseScale = Math.Min((float)settings.TargetWidth / photo.Width, (float)settings.TargetHeight / photo.Height);
            float baseW = photo.Width * baseScale;
            float baseH = photo.Height * baseScale;

            // Safe scale fits the photo inside safe.Width x safe.Height
            float safeScaleFactor = Math.Min(safe.Width / baseW, safe.Height / baseH);
            settings.Scale = safeScaleFactor;

            // Center of safe zone relative to center of canvas
            float canvasCenterX = settings.TargetWidth * 0.5f;
            float canvasCenterY = settings.TargetHeight * 0.5f;
            float safeCenterX = safe.X + safe.Width * 0.5f;
            float safeCenterY = safe.Y + safe.Height * 0.5f;

            settings.OffsetX = (safeCenterX - canvasCenterX) / settings.TargetWidth;
            settings.OffsetY = (safeCenterY - canvasCenterY) / settings.TargetHeight;
        }

        public static void FitPhotoToCoverCanvas(Bitmap photo, WallpaperSettings settings)
        {
            if (photo == null || settings == null) return;
            float fitScale = Math.Min((float)settings.TargetWidth / photo.Width, (float)settings.TargetHeight / photo.Height);
            float coverScale = Math.Max((float)settings.TargetWidth / photo.Width, (float)settings.TargetHeight / photo.Height);
            settings.Scale = coverScale / fitScale;
            settings.OffsetX = 0f;
            settings.OffsetY = 0f;
        }

        public static Bitmap RenderWallpaper(Bitmap photo, WallpaperSettings settings, bool drawSafeZoneGuide)
        {
            int cw = Math.Max(64, settings.TargetWidth);
            int ch = Math.Max(64, settings.TargetHeight);
            Bitmap canvas = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);

            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                // 1. Render Background
                if (photo != null && settings.BgMode == WallpaperBgMode.BlurredGlass)
                {
                    RenderBlurredBackground(g, photo, cw, ch, settings.BlurStrength, settings.BgDarken);
                }
                else if (photo != null && settings.BgMode == WallpaperBgMode.AutoGradient)
                {
                    Color topColor, bottomColor;
                    SampleEdgeColors(photo, out topColor, out bottomColor, settings.BgDarken);
                    using (LinearGradientBrush lgb = new LinearGradientBrush(
                        new Rectangle(0, 0, cw, ch), topColor, bottomColor, LinearGradientMode.Vertical))
                    {
                        g.FillRectangle(lgb, 0, 0, cw, ch);
                    }
                }
                else if (settings.BgMode == WallpaperBgMode.SolidWhite)
                {
                    g.Clear(Color.White);
                }
                else if (settings.BgMode == WallpaperBgMode.CustomColor)
                {
                    g.Clear(settings.CustomBgColor);
                }
                else
                {
                    g.Clear(Color.Black);
                }

                // 2. Render Foreground Photo
                if (photo != null)
                {
                    float baseScale = Math.Min((float)cw / photo.Width, (float)ch / photo.Height);
                    float finalScale = baseScale * settings.Scale;
                    float drawW = photo.Width * finalScale;
                    float drawH = photo.Height * finalScale;

                    float centerX = cw * 0.5f + settings.OffsetX * cw;
                    float centerY = ch * 0.5f + settings.OffsetY * ch;
                    float drawX = centerX - drawW * 0.5f;
                    float drawY = centerY - drawH * 0.5f;

                    RectangleF destRect = new RectangleF(drawX, drawY, drawW, drawH);

                    // Draw subtle drop shadow if foreground doesn't cover the entire canvas
                    if (settings.DrawDropShadow && (drawX > 2 || drawY > 2 || drawX + drawW < cw - 2 || drawY + drawH < ch - 2))
                    {
                        int shadowSpread = Math.Max(8, (int)(Math.Min(cw, ch) * 0.018f));
                        for (int s = shadowSpread; s >= 2; s -= Math.Max(1, shadowSpread / 6))
                        {
                            int alpha = (int)(55.0 * (1.0 - (double)s / (shadowSpread + 2)));
                            using (SolidBrush sb = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0)))
                            {
                                g.FillRectangle(sb,
                                    drawX - s * 0.6f,
                                    drawY - s * 0.4f + shadowSpread * 0.25f,
                                    drawW + s * 1.2f,
                                    drawH + s * 1.2f);
                            }
                        }
                    }

                    g.DrawImage(photo, destRect, new RectangleF(0, 0, photo.Width, photo.Height), GraphicsUnit.Pixel);
                }

                // 3. Optional Safe-Zone Overlay (Only for Interactive Preview)
                if (drawSafeZoneGuide && settings.ShowSafeZoneOverlay)
                {
                    DrawSafeZoneOverlay(g, cw, ch, settings.IsPhoneMode, settings.IsPhoneHomeScreenOverlay);
                }
            }

            return canvas;
        }

        private static void RenderBlurredBackground(Graphics g, Bitmap photo, int cw, int ch, int blurRadius, int darkenPercent)
        {
            // Downscale for fast, ultra-smooth Gaussian-like box blur
            int smallW = 240;
            int smallH = Math.Max(135, (int)Math.Round((double)ch / cw * smallW));
            using (Bitmap small = new Bitmap(smallW, smallH, PixelFormat.Format32bppArgb))
            {
                using (Graphics gs = Graphics.FromImage(small))
                {
                    gs.InterpolationMode = InterpolationMode.Bilinear;
                    float coverScale = Math.Max((float)smallW / photo.Width, (float)smallH / photo.Height) * 1.08f;
                    float w = photo.Width * coverScale;
                    float h = photo.Height * coverScale;
                    gs.DrawImage(photo, (smallW - w) * 0.5f, (smallH - h) * 0.5f, w, h);
                }

                int radius = Math.Max(2, Math.Min(35, blurRadius / 2));
                BoxBlur(small, radius, 3);

                g.DrawImage(small, new Rectangle(0, 0, cw, ch), new Rectangle(0, 0, smallW, smallH), GraphicsUnit.Pixel);
            }

            if (darkenPercent > 0)
            {
                int alpha = Math.Min(210, (int)(darkenPercent * 2.3));
                using (SolidBrush darkBrush = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0)))
                {
                    g.FillRectangle(darkBrush, 0, 0, cw, ch);
                }
            }
            else if (darkenPercent < 0)
            {
                int alpha = Math.Min(180, (int)(-darkenPercent * 2.0));
                using (SolidBrush lightBrush = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
                {
                    g.FillRectangle(lightBrush, 0, 0, cw, ch);
                }
            }
        }

        private static void BoxBlur(Bitmap bmp, int radius, int passes)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int stride = Math.Abs(data.Stride);
                byte[] src = new byte[stride * h];
                byte[] dst = new byte[stride * h];
                Marshal.Copy(data.Scan0, src, 0, src.Length);

                for (int p = 0; p < passes; p++)
                {
                    // Horizontal pass
                    for (int y = 0; y < h; y++)
                    {
                        int row = y * stride;
                        for (int x = 0; x < w; x++)
                        {
                            int rSum = 0, gSum = 0, bSum = 0, cnt = 0;
                            int x0 = Math.Max(0, x - radius);
                            int x1 = Math.Min(w - 1, x + radius);
                            for (int xi = x0; xi <= x1; xi++)
                            {
                                int idx = row + xi * 4;
                                bSum += src[idx];
                                gSum += src[idx + 1];
                                rSum += src[idx + 2];
                                cnt++;
                            }
                            int outIdx = row + x * 4;
                            dst[outIdx] = (byte)(bSum / cnt);
                            dst[outIdx + 1] = (byte)(gSum / cnt);
                            dst[outIdx + 2] = (byte)(rSum / cnt);
                            dst[outIdx + 3] = 255;
                        }
                    }

                    // Vertical pass
                    for (int x = 0; x < w; x++)
                    {
                        for (int y = 0; y < h; y++)
                        {
                            int rSum = 0, gSum = 0, bSum = 0, cnt = 0;
                            int y0 = Math.Max(0, y - radius);
                            int y1 = Math.Min(h - 1, y + radius);
                            for (int yi = y0; yi <= y1; yi++)
                            {
                                int idx = yi * stride + x * 4;
                                bSum += dst[idx];
                                gSum += dst[idx + 1];
                                rSum += dst[idx + 2];
                                cnt++;
                            }
                            int outIdx = y * stride + x * 4;
                            src[outIdx] = (byte)(bSum / cnt);
                            src[outIdx + 1] = (byte)(gSum / cnt);
                            src[outIdx + 2] = (byte)(rSum / cnt);
                            src[outIdx + 3] = 255;
                        }
                    }
                }

                Marshal.Copy(src, 0, data.Scan0, src.Length);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        private static void SampleEdgeColors(Bitmap photo, out Color topColor, out Color bottomColor, int darkenPercent)
        {
            long tr = 0, tg = 0, tb = 0, tc = 0;
            long br = 0, bg = 0, bb = 0, bc = 0;
            int stepX = Math.Max(1, photo.Width / 40);
            int topRows = Math.Max(1, photo.Height / 10);

            for (int y = 0; y < topRows; y += Math.Max(1, topRows / 5))
            {
                for (int x = 0; x < photo.Width; x += stepX)
                {
                    Color c1 = photo.GetPixel(x, y);
                    tr += c1.R; tg += c1.G; tb += c1.B; tc++;

                    Color c2 = photo.GetPixel(x, photo.Height - 1 - y);
                    br += c2.R; bg += c2.G; bb += c2.B; bc++;
                }
            }

            double factor = 1.0 - (darkenPercent / 120.0);
            factor = Math.Max(0.2, Math.Min(1.3, factor));

            topColor = Color.FromArgb(
                ClampByte((int)((tr / Math.Max(1, tc)) * factor)),
                ClampByte((int)((tg / Math.Max(1, tc)) * factor)),
                ClampByte((int)((tb / Math.Max(1, tc)) * factor)));

            bottomColor = Color.FromArgb(
                ClampByte((int)((br / Math.Max(1, bc)) * factor)),
                ClampByte((int)((bg / Math.Max(1, bc)) * factor)),
                ClampByte((int)((bb / Math.Max(1, bc)) * factor)));
        }

        private static int ClampByte(int v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return v;
        }

        private static void DrawSafeZoneOverlay(Graphics g, int cw, int ch, bool isPhoneMode, bool isPhoneHomeScreen)
        {
            RectangleF safe = GetSafeZoneRect(cw, ch, isPhoneMode);

            using (SolidBrush topBottomTint = new SolidBrush(Color.FromArgb(65, 15, 23, 42)))
            using (Pen safePen = new Pen(Color.FromArgb(245, 52, 199, 89), Math.Max(2.2f, cw * 0.003f)))
            using (StringFormat sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                safePen.DashStyle = DashStyle.Dash;

                if (isPhoneMode)
                {
                    RectangleF topBlocked = new RectangleF(0, 0, cw, safe.Top);
                    RectangleF bottomBlocked = new RectangleF(0, safe.Bottom, cw, ch - safe.Bottom);
                    g.FillRectangle(topBottomTint, topBlocked);
                    g.FillRectangle(topBottomTint, bottomBlocked);

                    // Draw iPhone Dynamic Island at top center
                    float islandW = cw * 0.28f;
                    float islandH = ch * 0.028f;
                    RectangleF islandRect = new RectangleF((cw - islandW) * 0.5f, ch * 0.015f, islandW, islandH);
                    using (GraphicsPath islPath = AppleTheme.CreateRoundedRect(islandRect, islandH * 0.5f))
                    using (SolidBrush blackBrush = new SolidBrush(Color.FromArgb(230, 15, 15, 18)))
                    {
                        g.FillPath(blackBrush, islPath);
                    }

                    if (isPhoneHomeScreen)
                    {
                        // Draw Fresh Apple iOS Home Screen App Icons (Top rows) + Frosted Glass Dock (Bottom)
                        string[] appNames = new string[] { "相片", "天氣", "行事曆", "相機", "時鐘", "地圖", "備忘錄", "設定" };
                        Color[,] appGradients = new Color[,]
                        {
                            { Color.FromArgb(255, 255, 255), Color.FromArgb(230, 244, 255) }, // Photos
                            { Color.FromArgb(56, 189, 248), Color.FromArgb(2, 132, 199) },   // Weather
                            { Color.FromArgb(255, 255, 255), Color.FromArgb(241, 245, 249) }, // Calendar
                            { Color.FromArgb(226, 232, 240), Color.FromArgb(148, 163, 184) }, // Camera
                            { Color.FromArgb(30, 41, 59), Color.FromArgb(15, 23, 42) },       // Clock
                            { Color.FromArgb(74, 222, 128), Color.FromArgb(16, 185, 129) },   // Maps
                            { Color.FromArgb(254, 240, 138), Color.FromArgb(250, 204, 21) },  // Notes
                            { Color.FromArgb(203, 213, 225), Color.FromArgb(100, 116, 139) }  // Settings
                        };
                        AppleIconType[] appIcons = new AppleIconType[]
                        {
                            AppleIconType.Sparkles, AppleIconType.MagicWand, AppleIconType.PdfDoc, AppleIconType.Photo,
                            AppleIconType.Reset, AppleIconType.Wallpaper, AppleIconType.Copy, AppleIconType.Sidebar
                        };

                        float iconSz = cw * 0.145f;
                        float colSpan = (cw - cw * 0.14f) / 4f;
                        float startX = cw * 0.07f + (colSpan - iconSz) * 0.5f;
                        float row1Y = ch * 0.068f;
                        float row2Y = ch * 0.165f;

                        using (Font lblFont = new Font("Microsoft JhengHei UI", Math.Max(8f, ch * 0.0115f), FontStyle.Bold))
                        using (SolidBrush whiteText = new SolidBrush(Color.White))
                        {
                            for (int i = 0; i < 8; i++)
                            {
                                int r = i / 4;
                                int c = i % 4;
                                float ix = startX + c * colSpan;
                                float iy = (r == 0) ? row1Y : row2Y;
                                RectangleF icRect = new RectangleF(ix, iy, iconSz, iconSz);

                                if (i == 0)
                                {
                                    using (Bitmap appBmp = AppleTheme.RenderAppIconBitmap((int)Math.Max(32, iconSz)))
                                    {
                                        g.DrawImage(appBmp, icRect);
                                    }
                                }
                                else
                                {
                                    AppleTheme.DrawSquircleBadge(g, icRect, appGradients[i, 0], appGradients[i, 1], appIcons[i]);
                                }

                                g.DrawString(appNames[i], lblFont, whiteText,
                                    new RectangleF(ix - 10, iy + iconSz + 2, iconSz + 20, ch * 0.022f), sfCenter);
                            }

                            // Bottom iOS Frosted Glass Dock
                            float dockMargin = cw * 0.055f;
                            float dockH = iconSz * 1.32f;
                            float dockY = ch - dockH - ch * 0.022f;
                            RectangleF dockRect = new RectangleF(dockMargin, dockY, cw - dockMargin * 2f, dockH);
                            using (GraphicsPath dockPath = AppleTheme.CreateRoundedRect(dockRect, dockH * 0.36f))
                            using (SolidBrush dockBrush = new SolidBrush(Color.FromArgb(145, 255, 255, 255)))
                            using (Pen dockBorder = new Pen(Color.FromArgb(160, 255, 255, 255), 1.5f))
                            {
                                g.FillPath(dockBrush, dockPath);
                                g.DrawPath(dockBorder, dockPath);
                            }

                            Color[,] dockColors = new Color[,]
                            {
                                { Color.FromArgb(74, 222, 128), Color.FromArgb(34, 197, 94) },   // Phone
                                { Color.FromArgb(56, 189, 248), Color.FromArgb(37, 99, 235) },   // Safari
                                { Color.FromArgb(52, 211, 153), Color.FromArgb(16, 185, 129) },  // Messages
                                { Color.FromArgb(251, 113, 133), Color.FromArgb(225, 29, 72) }   // Music
                            };
                            AppleIconType[] dockSyms = new AppleIconType[]
                            {
                                AppleIconType.iPhone, AppleIconType.Wallpaper, AppleIconType.Photo, AppleIconType.Sparkles
                            };
                            float dockCol = dockRect.Width / 4f;
                            float dockIconY = dockY + (dockH - iconSz) * 0.5f;
                            for (int d = 0; d < 4; d++)
                            {
                                float dx = dockRect.X + d * dockCol + (dockCol - iconSz) * 0.5f;
                                AppleTheme.DrawSquircleBadge(g, new RectangleF(dx, dockIconY, iconSz, iconSz), dockColors[d, 0], dockColors[d, 1], dockSyms[d]);
                            }
                        }
                    }
                    else
                    {
                        // Apple iOS Lock Screen Clock & Date
                        float dateFontSize = Math.Max(10f, ch * 0.016f);
                        float clockFontSize = Math.Max(24f, ch * 0.072f);
                        using (Font dateFont = new Font("Microsoft JhengHei UI", dateFontSize, FontStyle.Bold))
                        using (Font clockFont = new Font("Segoe UI", clockFontSize, FontStyle.Bold))
                        using (SolidBrush whiteBrush = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
                        {
                            g.DrawString("11月4日 星期三 · 鎖屏時間遮擋區", dateFont, whiteBrush,
                                new RectangleF(0, ch * 0.06f, cw, ch * 0.035f), sfCenter);
                            g.DrawString("09:41", clockFont, whiteBrush,
                                new RectangleF(0, ch * 0.095f, cw, ch * 0.12f), sfCenter);
                            g.DrawString("🔦 底部手電筒 / 相機快捷鈕遮擋區 📷", dateFont, whiteBrush,
                                bottomBlocked, sfCenter);
                        }
                    }

                    // Safe Zone Green Pill Banner & Frame
                    float hintFontSize = Math.Max(9f, ch * 0.014f);
                    using (Font hintFont = new Font("Microsoft JhengHei UI", hintFontSize, FontStyle.Bold))
                    using (SolidBrush pillBg = new SolidBrush(Color.FromArgb(215, 255, 255, 255)))
                    using (SolidBrush greenText = new SolidBrush(Color.FromArgb(22, 163, 74)))
                    {
                        g.DrawRectangle(safePen, safe.X, safe.Y, safe.Width, safe.Height);
                        RectangleF bannerRect = new RectangleF(safe.X + safe.Width * 0.06f, safe.Y + ch * 0.012f, safe.Width * 0.88f, ch * 0.034f);
                        using (GraphicsPath bp = AppleTheme.CreateRoundedRect(bannerRect, bannerRect.Height * 0.5f))
                        {
                            g.FillPath(pillBg, bp);
                        }
                        g.DrawString("✅ 蘋果主體安全區（置中於此框內，不被圖示或時間擋住）", hintFont, greenText, bannerRect, sfCenter);
                    }
                }
                else
                {
                    // Desktop mode: Left Apple-style desktop icon badges + Bottom frosted Dock / Taskbar
                    RectangleF bottomTaskbar = new RectangleF(0, safe.Bottom, cw, ch - safe.Bottom);
                    using (SolidBrush dockBg = new SolidBrush(Color.FromArgb(160, 255, 255, 255)))
                    {
                        g.FillRectangle(dockBg, bottomTaskbar);
                    }

                    // Draw 3 Apple-style Desktop Icons on top-left
                    float dIconSz = Math.Max(28f, ch * 0.052f);
                    for (int i = 0; i < 3; i++)
                    {
                        RectangleF ir = new RectangleF(cw * 0.018f, ch * 0.04f + i * (dIconSz * 1.55f), dIconSz, dIconSz);
                        AppleTheme.DrawSquircleBadge(g, ir,
                            i == 0 ? Color.FromArgb(56, 189, 248) : (i == 1 ? Color.FromArgb(52, 211, 153) : Color.FromArgb(251, 146, 60)),
                            i == 0 ? Color.FromArgb(37, 99, 235) : (i == 1 ? Color.FromArgb(16, 185, 129) : Color.FromArgb(234, 88, 12)),
                            i == 0 ? AppleIconType.Folder : (i == 1 ? AppleIconType.Photo : AppleIconType.PdfDoc));
                    }

                    float barFontSize = Math.Max(10f, ch * 0.018f);
                    using (Font barFont = new Font("Microsoft JhengHei UI", barFontSize, FontStyle.Bold))
                    using (SolidBrush darkText = new SolidBrush(Color.FromArgb(29, 29, 31)))
                    using (SolidBrush pillBg = new SolidBrush(Color.FromArgb(225, 255, 255, 255)))
                    using (SolidBrush greenText = new SolidBrush(Color.FromArgb(22, 163, 74)))
                    {
                        g.DrawString("⚓ 底部桌面工作列 / Dock 遮擋區", barFont, darkText, bottomTaskbar, sfCenter);
                        g.DrawRectangle(safePen, safe.X, safe.Y, safe.Width, safe.Height);

                        RectangleF bannerRect = new RectangleF(safe.X + safe.Width * 0.22f, safe.Y + ch * 0.015f, safe.Width * 0.56f, ch * 0.042f);
                        using (GraphicsPath bp = AppleTheme.CreateRoundedRect(bannerRect, bannerRect.Height * 0.5f))
                        {
                            g.FillPath(pillBg, bp);
                        }
                        g.DrawString("✅ 桌面主體安全區（綠框內完整顯示，不被底部工作列擋住）", barFont, greenText, bannerRect, sfCenter);
                    }
                }
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, string pvParam, uint fWinIni);

        private const uint SPI_SETDESKWALLPAPER = 0x0014;
        private const uint SPIF_UPDATEINIFILE = 0x01;
        private const uint SPIF_SENDWININICHANGE = 0x02;

        public static bool SetWindowsDesktopWallpaper(Bitmap renderedWallpaper, out string savedPath, out string errorMsg)
        {
            savedPath = "";
            errorMsg = "";
            try
            {
                string appData = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "LightView");
                if (!Directory.Exists(appData))
                    Directory.CreateDirectory(appData);

                savedPath = Path.Combine(appData, "LightView_Wallpaper.bmp");
                renderedWallpaper.Save(savedPath, ImageFormat.Bmp);

                // Also save a high-quality JPG copy in the same folder
                string jpgCopy = Path.Combine(appData, "LightView_Wallpaper.jpg");
                SaveJpg(renderedWallpaper, jpgCopy, 95);

                // Configure registry for Fill/Fit (WallpaperStyle=10 = Fill, Since our image matches screen aspect ratio, it fits pixel-perfectly)
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
                {
                    if (key != null)
                    {
                        key.SetValue("WallpaperStyle", "10");
                        key.SetValue("TileWallpaper", "0");
                    }
                }

                bool ok = SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, savedPath, SPIF_UPDATEINIFILE | SPIF_SENDWININICHANGE);
                if (!ok)
                {
                    errorMsg = "呼叫系統設定桌布 API 失敗。";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                return false;
            }
        }

        public static void SaveJpg(Bitmap bmp, string path, int quality)
        {
            ImageCodecInfo jpgEncoder = GetEncoder(ImageFormat.Jpeg);
            if (jpgEncoder == null)
            {
                bmp.Save(path, ImageFormat.Jpeg);
                return;
            }
            using (EncoderParameters encParams = new EncoderParameters(1))
            {
                encParams.Param[0] = new EncoderParameter(Encoder.Quality, (long)Math.Max(10, Math.Min(100, quality)));
                bmp.Save(path, jpgEncoder, encParams);
            }
        }

        public static void SaveJpgWithMaxSize(Bitmap bmp, string path, int initialQuality, int maxSizeKb)
        {
            if (maxSizeKb <= 0)
            {
                SaveJpg(bmp, path, initialQuality);
                return;
            }

            ImageCodecInfo jpgEncoder = GetEncoder(ImageFormat.Jpeg);
            long maxBytes = maxSizeKb * 1024L;
            int low = 15, high = initialQuality, bestQ = low;
            byte[] bestBytes = null;

            while (low <= high)
            {
                int mid = (low + high) / 2;
                using (MemoryStream ms = new MemoryStream())
                using (EncoderParameters encParams = new EncoderParameters(1))
                {
                    encParams.Param[0] = new EncoderParameter(Encoder.Quality, (long)mid);
                    bmp.Save(ms, jpgEncoder, encParams);
                    byte[] arr = ms.ToArray();
                    if (arr.Length <= maxBytes)
                    {
                        bestQ = mid;
                        bestBytes = arr;
                        low = mid + 5;
                    }
                    else
                    {
                        high = mid - 5;
                    }
                }
            }

            if (bestBytes != null)
            {
                File.WriteAllBytes(path, bestBytes);
            }
            else
            {
                SaveJpg(bmp, path, 15);
            }
        }

        private static ImageCodecInfo GetEncoder(ImageFormat format)
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageDecoders();
            foreach (ImageCodecInfo codec in codecs)
            {
                if (codec.FormatID == format.Guid)
                    return codec;
            }
            return null;
        }
    }
}
