using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace LightView
{
    public enum AppleIconType
    {
        None = 0,
        Photo,
        Folder,
        ChevronLeft,
        ChevronRight,
        RotateLeft,
        RotateRight,
        MagicWand,
        Wallpaper,
        ExportShare,
        PdfDoc,
        Printer,
        Sidebar,
        Fullscreen,
        Sparkles,
        DesktopMac,
        iPhone,
        Reset,
        Copy,
        Paste,
        Trash,
        Video,
        Music,
        Disc,
        Play,
        Pause,
        Volume,
        LinkAssoc
    }

    public static class AppleTheme
    {
        public static bool IsDarkMode { get; private set; }

        // Dynamic Fresh Apple Light Mode / macOS Midnight Dark Mode Palette
        public static Color BgWindow = Color.FromArgb(245, 245, 247);      // #F5F5F7 Apple System Gray 6 (Light)
        public static Color BgHeader = Color.FromArgb(255, 255, 255);      // #FFFFFF Pure Frosted White
        public static Color BgSidebar = Color.FromArgb(250, 251, 253);     // #FAFBFD Airy Sidebar White
        public static Color BgCanvas = Color.FromArgb(240, 244, 248);      // #F0F4F8 Soft Sky-Gray Canvas
        public static Color BgCard = Color.FromArgb(255, 255, 255);        // #FFFFFF Pure White Card
        public static Color BgPill = Color.FromArgb(238, 242, 246);        // #EEF2F6 Soft Pill Button
        public static Color BgPillHover = Color.FromArgb(224, 232, 242);   // #E0E8F2 Hover Pill
        public static Color BorderSubtle = Color.FromArgb(226, 232, 240);  // #E2E8F0 Crisp Hairline Divider
        public static Color TextPrimary = Color.FromArgb(29, 29, 31);      // #1D1D1F Apple Deep Charcoal
        public static Color TextSecondary = Color.FromArgb(134, 134, 139); // #86868B Apple Cool Gray
        public static readonly Color AccentBlue = Color.FromArgb(0, 122, 255);      // #007AFF Apple System Blue
        public static readonly Color AccentBlueHover = Color.FromArgb(0, 106, 224);
        public static readonly Color AccentGreen = Color.FromArgb(40, 199, 111);    // #28C76F Fresh Mint Green
        public static readonly Color AccentGreenHover = Color.FromArgb(32, 178, 98);
        public static readonly Color AccentTeal = Color.FromArgb(48, 176, 199);     // #30B0C7 Fresh Sky Teal
        public static readonly Color AccentOrange = Color.FromArgb(255, 149, 0);    // #FF9500 Apple Warm Orange
        public static readonly Color AccentPink = Color.FromArgb(255, 55, 95);      // #FF375F Apple Coral Pink

        public static void SetTheme(bool dark)
        {
            IsDarkMode = dark;
            if (dark)
            {
                BgWindow = Color.FromArgb(28, 28, 30);
                BgHeader = Color.FromArgb(36, 36, 40);
                BgSidebar = Color.FromArgb(30, 30, 34);
                BgCanvas = Color.FromArgb(18, 18, 21);
                BgCard = Color.FromArgb(44, 44, 48);
                BgPill = Color.FromArgb(52, 52, 58);
                BgPillHover = Color.FromArgb(68, 68, 76);
                BorderSubtle = Color.FromArgb(62, 62, 70);
                TextPrimary = Color.FromArgb(245, 245, 247);
                TextSecondary = Color.FromArgb(161, 161, 170);
            }
            else
            {
                BgWindow = Color.FromArgb(245, 245, 247);
                BgHeader = Color.FromArgb(255, 255, 255);
                BgSidebar = Color.FromArgb(250, 251, 253);
                BgCanvas = Color.FromArgb(240, 244, 248);
                BgCard = Color.FromArgb(255, 255, 255);
                BgPill = Color.FromArgb(238, 242, 246);
                BgPillHover = Color.FromArgb(224, 232, 242);
                BorderSubtle = Color.FromArgb(226, 232, 240);
                TextPrimary = Color.FromArgb(29, 29, 31);
                TextSecondary = Color.FromArgb(134, 134, 139);
            }
        }

        public static bool LoadSavedDarkModePreference()
        {
            try
            {
                string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LightView", "theme.cfg");
                if (File.Exists(p))
                {
                    bool d = File.ReadAllText(p).Trim() == "dark";
                    SetTheme(d);
                    return d;
                }
            }
            catch { }
            return false;
        }

        public static void SaveDarkModePreference(bool dark)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LightView");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "theme.cfg"), dark ? "dark" : "light");
            }
            catch { }
        }

        public static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0f || rect.Width <= 0f || rect.Height <= 0f)
            {
                path.AddRectangle(rect);
                return path;
            }
            float d = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // Renders the Fresh Apple iOS/macOS Photos Style App Icon (Glossy White Squircle + 8 Translucent Pastel Petals)
        public static Bitmap RenderAppIconBitmap(int size)
        {
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                float pad = size * 0.045f;
                RectangleF sqRect = new RectangleF(pad, pad, size - pad * 2f, size - pad * 2f);
                float cornerRadius = sqRect.Width * 0.228f; // Apple squircle curvature

                // Subtle soft drop shadow for the icon
                if (size >= 48)
                {
                    RectangleF shadowRect = new RectangleF(sqRect.X, sqRect.Y + size * 0.02f, sqRect.Width, sqRect.Height);
                    using (GraphicsPath sp = CreateRoundedRect(shadowRect, cornerRadius))
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(32, 0, 40, 80)))
                    {
                        g.FillPath(sb, sp);
                    }
                }

                using (GraphicsPath sqPath = CreateRoundedRect(sqRect, cornerRadius))
                {
                    // Fresh airy pearl-white to ice-blue gradient base
                    using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                        sqRect,
                        Color.FromArgb(255, 255, 255),
                        Color.FromArgb(232, 244, 255),
                        LinearGradientMode.ForwardDiagonal))
                    {
                        g.FillPath(bgBrush, sqPath);
                    }

                    g.SetClip(sqPath);

                    // Soft mint-sky aura in bottom half
                    RectangleF auraRect = new RectangleF(sqRect.X - size * 0.1f, sqRect.Y + size * 0.35f, sqRect.Width * 1.2f, sqRect.Height * 0.8f);
                    using (LinearGradientBrush auraBrush = new LinearGradientBrush(
                        auraRect,
                        Color.FromArgb(0, 224, 247, 250),
                        Color.FromArgb(120, 186, 230, 253),
                        LinearGradientMode.Vertical))
                    {
                        g.FillEllipse(auraBrush, auraRect);
                    }

                    // Iconic Apple Photos 8-petal flower in fresh vibrant colors
                    float cx = size * 0.5f;
                    float cy = size * 0.5f;
                    float petalL = size * 0.255f;
                    float petalW = size * 0.155f;

                    Color[] petalColors = new Color[]
                    {
                        Color.FromArgb(205, 255, 149, 0),   // Top: Warm Sun Orange
                        Color.FromArgb(205, 255, 204, 0),   // Top-Right: Fresh Lemon Yellow
                        Color.FromArgb(205, 52, 199, 89),   // Right: Apple Mint Green
                        Color.FromArgb(205, 0, 199, 190),   // Bottom-Right: Aqua Teal
                        Color.FromArgb(205, 0, 122, 255),   // Bottom: Apple Sky Blue
                        Color.FromArgb(205, 88, 86, 214),   // Bottom-Left: Periwinkle Indigo
                        Color.FromArgb(205, 175, 82, 222),  // Left: Soft Lavender Purple
                        Color.FromArgb(205, 255, 45, 85)    // Top-Left: Rose Pink
                    };

                    for (int i = 0; i < 8; i++)
                    {
                        GraphicsState st = g.Save();
                        g.TranslateTransform(cx, cy);
                        g.RotateTransform(i * 45f);
                        RectangleF pRect = new RectangleF(-petalW * 0.5f, -petalL * 1.06f, petalW, petalL);
                        using (GraphicsPath pPath = CreateRoundedRect(pRect, petalW * 0.5f))
                        using (SolidBrush pb = new SolidBrush(petalColors[i]))
                        {
                            g.FillPath(pb, pPath);
                        }
                        g.Restore(st);
                    }

                    // Crisp white center pearl
                    float centerR = size * 0.085f;
                    using (SolidBrush centerBrush = new SolidBrush(Color.FromArgb(245, 255, 255, 255)))
                    {
                        g.FillEllipse(centerBrush, cx - centerR, cy - centerR, centerR * 2f, centerR * 2f);
                    }

                    g.ResetClip();

                    // Crisp silver-blue squircle border
                    using (Pen borderPen = new Pen(Color.FromArgb(160, 203, 213, 225), Math.Max(1f, size * 0.016f)))
                    {
                        g.DrawPath(borderPen, sqPath);
                    }
                }
            }
            return bmp;
        }

        public static Icon CreateRuntimeAppIcon()
        {
            using (Bitmap bmp = RenderAppIconBitmap(64))
            {
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        public static void SaveMultiResIcoFile(string icoPath)
        {
            int[] sizes = new int[] { 256, 64, 48, 32, 16 };
            byte[][] pngBuffers = new byte[sizes.Length][];

            for (int i = 0; i < sizes.Length; i++)
            {
                using (Bitmap bmp = RenderAppIconBitmap(sizes[i]))
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    pngBuffers[i] = ms.ToArray();
                }
            }

            using (FileStream fs = new FileStream(icoPath, FileMode.Create, FileAccess.Write))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                bw.Write((ushort)0);
                bw.Write((ushort)1);
                bw.Write((ushort)sizes.Length);

                int dataOffset = 6 + sizes.Length * 16;
                for (int i = 0; i < sizes.Length; i++)
                {
                    int s = sizes[i];
                    bw.Write((byte)(s >= 256 ? 0 : s));
                    bw.Write((byte)(s >= 256 ? 0 : s));
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)32);
                    bw.Write((uint)pngBuffers[i].Length);
                    bw.Write((uint)dataOffset);
                    dataOffset += pngBuffers[i].Length;
                }

                for (int i = 0; i < sizes.Length; i++)
                {
                    bw.Write(pngBuffers[i]);
                }
            }
        }

        // Draws a colored Apple Squircle badge with white SF Symbol inside (used on the Fresh Home Screen & headers)
        public static void DrawSquircleBadge(Graphics g, RectangleF rect, Color topColor, Color bottomColor, AppleIconType icon)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Soft ambient shadow under squircle badge
            RectangleF shRect = new RectangleF(rect.X + 1, rect.Y + 3, rect.Width - 2, rect.Height);
            using (GraphicsPath sp = CreateRoundedRect(shRect, rect.Width * 0.24f))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(35, bottomColor.R / 2, bottomColor.G / 2, bottomColor.B / 2)))
            {
                g.FillPath(sb, sp);
            }

            using (GraphicsPath path = CreateRoundedRect(rect, rect.Width * 0.24f))
            using (LinearGradientBrush lgb = new LinearGradientBrush(rect, topColor, bottomColor, LinearGradientMode.Vertical))
            {
                g.FillPath(lgb, path);
            }

            float iconPad = rect.Width * 0.22f;
            RectangleF iconRect = new RectangleF(rect.X + iconPad, rect.Y + iconPad, rect.Width - iconPad * 2f, rect.Height - iconPad * 2f);
            DrawSymbol(g, icon, iconRect, Color.White);

            g.SmoothingMode = old;
        }

        // Draws crisp Apple SF Symbols-inspired vector icons
        public static void DrawSymbol(Graphics g, AppleIconType icon, RectangleF bounds, Color color)
        {
            if (icon == AppleIconType.None) return;

            SmoothingMode oldSm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float cx = bounds.X + bounds.Width * 0.5f;
            float cy = bounds.Y + bounds.Height * 0.5f;
            float s = Math.Min(bounds.Width, bounds.Height);
            float r = s * 0.40f;

            using (Pen p = new Pen(color, Math.Max(1.65f, s * 0.11f)))
            using (SolidBrush b = new SolidBrush(color))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;

                switch (icon)
                {
                    case AppleIconType.Photo:
                        {
                            RectangleF rect = new RectangleF(cx - r, cy - r * 0.78f, r * 2f, r * 1.56f);
                            using (GraphicsPath gp = CreateRoundedRect(rect, r * 0.25f))
                                g.DrawPath(p, gp);
                            g.FillEllipse(b, cx - r * 0.55f, cy - r * 0.42f, r * 0.36f, r * 0.36f);
                            PointF[] mtn = new PointF[]
                            {
                                new PointF(rect.Left + r * 0.2f, rect.Bottom - r * 0.15f),
                                new PointF(cx - r * 0.1f, cy + r * 0.05f),
                                new PointF(cx + r * 0.25f, cy + r * 0.35f),
                                new PointF(cx + r * 0.55f, cy - r * 0.05f),
                                new PointF(rect.Right - r * 0.15f, rect.Bottom - r * 0.15f)
                            };
                            g.DrawLines(p, mtn);
                            break;
                        }
                    case AppleIconType.Folder:
                        {
                            RectangleF body = new RectangleF(cx - r, cy - r * 0.55f, r * 2f, r * 1.35f);
                            using (GraphicsPath gp = CreateRoundedRect(body, r * 0.22f))
                                g.DrawPath(p, gp);
                            g.DrawLine(p, cx - r * 0.85f, cy - r * 0.55f, cx - r * 0.85f, cy - r * 0.78f);
                            g.DrawLine(p, cx - r * 0.85f, cy - r * 0.78f, cx - r * 0.15f, cy - r * 0.78f);
                            g.DrawLine(p, cx - r * 0.15f, cy - r * 0.78f, cx + r * 0.05f, cy - r * 0.55f);
                            break;
                        }
                    case AppleIconType.ChevronLeft:
                        {
                            g.DrawLines(p, new PointF[]
                            {
                                new PointF(cx + r * 0.3f, cy - r * 0.65f),
                                new PointF(cx - r * 0.35f, cy),
                                new PointF(cx + r * 0.3f, cy + r * 0.65f)
                            });
                            break;
                        }
                    case AppleIconType.ChevronRight:
                        {
                            g.DrawLines(p, new PointF[]
                            {
                                new PointF(cx - r * 0.3f, cy - r * 0.65f),
                                new PointF(cx + r * 0.35f, cy),
                                new PointF(cx - r * 0.3f, cy + r * 0.65f)
                            });
                            break;
                        }
                    case AppleIconType.RotateLeft:
                        {
                            g.DrawArc(p, cx - r * 0.75f, cy - r * 0.75f, r * 1.5f, r * 1.5f, -60, 270);
                            g.DrawLines(p, new PointF[]
                            {
                                new PointF(cx + r * 0.05f, cy - r * 0.95f),
                                new PointF(cx + r * 0.38f, cy - r * 0.65f),
                                new PointF(cx + r * 0.05f, cy - r * 0.35f)
                            });
                            break;
                        }
                    case AppleIconType.RotateRight:
                        {
                            g.DrawArc(p, cx - r * 0.75f, cy - r * 0.75f, r * 1.5f, r * 1.5f, -120, -270);
                            g.DrawLines(p, new PointF[]
                            {
                                new PointF(cx - r * 0.05f, cy - r * 0.95f),
                                new PointF(cx - r * 0.38f, cy - r * 0.65f),
                                new PointF(cx - r * 0.05f, cy - r * 0.35f)
                            });
                            break;
                        }
                    case AppleIconType.MagicWand:
                    case AppleIconType.Sparkles:
                        {
                            PointF[] star = new PointF[]
                            {
                                new PointF(cx, cy - r * 0.9f),
                                new PointF(cx + r * 0.24f, cy - r * 0.24f),
                                new PointF(cx + r * 0.9f, cy),
                                new PointF(cx + r * 0.24f, cy + r * 0.24f),
                                new PointF(cx, cy + r * 0.9f),
                                new PointF(cx - r * 0.24f, cy + r * 0.24f),
                                new PointF(cx - r * 0.9f, cy),
                                new PointF(cx - r * 0.24f, cy - r * 0.24f)
                            };
                            g.FillPolygon(b, star);
                            g.FillEllipse(b, cx + r * 0.45f, cy - r * 0.85f, r * 0.28f, r * 0.28f);
                            break;
                        }
                    case AppleIconType.Wallpaper:
                    case AppleIconType.DesktopMac:
                        {
                            RectangleF scr = new RectangleF(cx - r, cy - r * 0.78f, r * 2f, r * 1.32f);
                            using (GraphicsPath gp = CreateRoundedRect(scr, r * 0.2f))
                                g.DrawPath(p, gp);
                            g.DrawLine(p, cx, scr.Bottom, cx, cy + r * 0.85f);
                            g.DrawLine(p, cx - r * 0.45f, cy + r * 0.85f, cx + r * 0.45f, cy + r * 0.85f);
                            g.FillEllipse(b, cx - r * 0.22f, cy - r * 0.32f, r * 0.44f, r * 0.44f);
                            break;
                        }
                    case AppleIconType.iPhone:
                        {
                            RectangleF ph = new RectangleF(cx - r * 0.55f, cy - r * 0.92f, r * 1.1f, r * 1.84f);
                            using (GraphicsPath gp = CreateRoundedRect(ph, r * 0.22f))
                                g.DrawPath(p, gp);
                            g.DrawLine(p, cx - r * 0.18f, ph.Top + r * 0.22f, cx + r * 0.18f, ph.Top + r * 0.22f);
                            break;
                        }
                    case AppleIconType.ExportShare:
                        {
                            RectangleF box = new RectangleF(cx - r * 0.75f, cy - r * 0.15f, r * 1.5f, r * 1.05f);
                            using (GraphicsPath gp = CreateRoundedRect(box, r * 0.2f))
                                g.DrawPath(p, gp);
                            g.DrawLine(p, cx, cy + r * 0.4f, cx, cy - r * 0.88f);
                            g.DrawLines(p, new PointF[]
                            {
                                new PointF(cx - r * 0.38f, cy - r * 0.52f),
                                new PointF(cx, cy - r * 0.90f),
                                new PointF(cx + r * 0.38f, cy - r * 0.52f)
                            });
                            break;
                        }
                    case AppleIconType.PdfDoc:
                        {
                            RectangleF doc = new RectangleF(cx - r * 0.68f, cy - r * 0.88f, r * 1.36f, r * 1.76f);
                            using (GraphicsPath gp = CreateRoundedRect(doc, r * 0.18f))
                                g.DrawPath(p, gp);
                            g.DrawLine(p, cx - r * 0.35f, cy - r * 0.25f, cx + r * 0.35f, cy - r * 0.25f);
                            g.DrawLine(p, cx - r * 0.35f, cy + r * 0.15f, cx + r * 0.35f, cy + r * 0.15f);
                            g.DrawLine(p, cx - r * 0.35f, cy + r * 0.50f, cx + r * 0.10f, cy + r * 0.50f);
                            break;
                        }
                    case AppleIconType.Printer:
                        {
                            RectangleF body = new RectangleF(cx - r * 0.85f, cy - r * 0.25f, r * 1.7f, r * 0.85f);
                            using (GraphicsPath gp = CreateRoundedRect(body, r * 0.18f))
                                g.DrawPath(p, gp);
                            g.DrawRectangle(p, cx - r * 0.5f, cy - r * 0.75f, r, r * 0.5f);
                            g.DrawRectangle(p, cx - r * 0.5f, cy + r * 0.35f, r, r * 0.5f);
                            break;
                        }
                    case AppleIconType.Sidebar:
                        {
                            RectangleF win = new RectangleF(cx - r * 0.9f, cy - r * 0.72f, r * 1.8f, r * 1.44f);
                            using (GraphicsPath gp = CreateRoundedRect(win, r * 0.22f))
                                g.DrawPath(p, gp);
                            g.DrawLine(p, cx - r * 0.25f, win.Top, cx - r * 0.25f, win.Bottom);
                            break;
                        }
                    case AppleIconType.Fullscreen:
                        {
                            float d = r * 0.78f;
                            float a = r * 0.38f;
                            g.DrawLines(p, new PointF[] { new PointF(cx - d, cy - d + a), new PointF(cx - d, cy - d), new PointF(cx - d + a, cy - d) });
                            g.DrawLines(p, new PointF[] { new PointF(cx + d - a, cy - d), new PointF(cx + d, cy - d), new PointF(cx + d, cy - d + a) });
                            g.DrawLines(p, new PointF[] { new PointF(cx - d, cy + d - a), new PointF(cx - d, cy + d), new PointF(cx - d + a, cy + d) });
                            g.DrawLines(p, new PointF[] { new PointF(cx + d - a, cy + d), new PointF(cx + d, cy + d), new PointF(cx + d, cy + d - a) });
                            break;
                        }
                    case AppleIconType.Reset:
                        {
                            g.DrawArc(p, cx - r * 0.7f, cy - r * 0.7f, r * 1.4f, r * 1.4f, 30, 290);
                            break;
                        }
                    case AppleIconType.Copy:
                        {
                            g.DrawRectangle(p, cx - r * 0.65f, cy - r * 0.65f, r * 0.95f, r * 0.95f);
                            g.DrawRectangle(p, cx - r * 0.25f, cy - r * 0.25f, r * 0.95f, r * 0.95f);
                            break;
                        }
                    case AppleIconType.Paste:
                        {
                            RectangleF clip = new RectangleF(cx - r * 0.65f, cy - r * 0.65f, r * 1.3f, r * 1.45f);
                            using (GraphicsPath gp = CreateRoundedRect(clip, r * 0.18f))
                                g.DrawPath(p, gp);
                            g.DrawLine(p, cx - r * 0.25f, cy - r * 0.65f, cx + r * 0.25f, cy - r * 0.65f);
                            break;
                        }
                    case AppleIconType.Video:
                    case AppleIconType.Play:
                        {
                            PointF[] tri = new PointF[]
                            {
                                new PointF(cx - r * 0.45f, cy - r * 0.65f),
                                new PointF(cx - r * 0.45f, cy + r * 0.65f),
                                new PointF(cx + r * 0.65f, cy)
                            };
                            g.FillPolygon(b, tri);
                            break;
                        }
                    case AppleIconType.Pause:
                        {
                            g.FillRectangle(b, cx - r * 0.52f, cy - r * 0.62f, r * 0.34f, r * 1.24f);
                            g.FillRectangle(b, cx + r * 0.18f, cy - r * 0.62f, r * 0.34f, r * 1.24f);
                            break;
                        }
                    case AppleIconType.Music:
                        {
                            // Double eighth note (Apple Music symbol)
                            g.DrawLine(p, cx - r * 0.35f, cy + r * 0.45f, cx - r * 0.35f, cy - r * 0.65f);
                            g.DrawLine(p, cx + r * 0.45f, cy + r * 0.28f, cx + r * 0.45f, cy - r * 0.80f);
                            g.DrawLine(p, cx - r * 0.35f, cy - r * 0.65f, cx + r * 0.45f, cy - r * 0.80f);
                            g.FillEllipse(b, cx - r * 0.72f, cy + r * 0.22f, r * 0.52f, r * 0.42f);
                            g.FillEllipse(b, cx + r * 0.08f, cy + r * 0.05f, r * 0.52f, r * 0.42f);
                            break;
                        }
                    case AppleIconType.Disc:
                        {
                            // Optical DVD / Blu-ray Disc
                            g.DrawEllipse(p, cx - r * 0.88f, cy - r * 0.88f, r * 1.76f, r * 1.76f);
                            g.DrawEllipse(p, cx - r * 0.26f, cy - r * 0.26f, r * 0.52f, r * 0.52f);
                            g.DrawArc(p, cx - r * 0.58f, cy - r * 0.58f, r * 1.16f, r * 1.16f, -45, 70);
                            break;
                        }
                    case AppleIconType.Volume:
                        {
                            PointF[] spk = new PointF[]
                            {
                                new PointF(cx - r * 0.75f, cy - r * 0.28f),
                                new PointF(cx - r * 0.35f, cy - r * 0.28f),
                                new PointF(cx + r * 0.05f, cy - r * 0.68f),
                                new PointF(cx + r * 0.05f, cy + r * 0.68f),
                                new PointF(cx - r * 0.35f, cy + r * 0.28f),
                                new PointF(cx - r * 0.75f, cy + r * 0.28f)
                            };
                            g.FillPolygon(b, spk);
                            g.DrawArc(p, cx - r * 0.1f, cy - r * 0.52f, r * 0.72f, r * 1.04f, -55, 110);
                            break;
                        }
                    case AppleIconType.LinkAssoc:
                        {
                            g.DrawArc(p, cx - r * 0.82f, cy - r * 0.45f, r * 0.9f, r * 0.9f, 90, 180);
                            g.DrawArc(p, cx - r * 0.08f, cy - r * 0.45f, r * 0.9f, r * 0.9f, -90, 180);
                            g.DrawLine(p, cx - r * 0.35f, cy, cx + r * 0.35f, cy);
                            break;
                        }
                }
            }

            g.SmoothingMode = oldSm;
        }
    }

    // Fresh Apple Pill Button with SF Symbol Vector Icon & optional ultra-clean Borderless macOS Toolbar style
    public class AppleButton : Control
    {
        public AppleIconType IconType { get; set; }
        public Color BaseColor { get; set; }
        public Color HoverColor { get; set; }
        public Color IconColor { get; set; }
        public float CornerRadius { get; set; }
        public bool IsPrimary { get; set; }
        public bool IsBorderless { get; set; }
        public bool LeftAlignContent { get; set; }

        private bool _hovered = false;
        private bool _pressed = false;

        public AppleButton()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            this.SetStyle(ControlStyles.Selectable, false);
            this.BackColor = Color.Transparent;
            this.ForeColor = AppleTheme.TextPrimary;
            this.IconColor = AppleTheme.AccentBlue;
            this.Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Regular);
            this.Cursor = Cursors.Hand;
            this.BaseColor = AppleTheme.BgPill;
            this.HoverColor = AppleTheme.BgPillHover;
            this.CornerRadius = 10f;
            this.Size = new Size(100, 34);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            RectangleF rect = new RectangleF(1f, 1f, this.Width - 2.5f, this.Height - 2.5f);
            bool drawBg = !IsBorderless || IsPrimary || _hovered || _pressed;

            if (drawBg)
            {
                using (GraphicsPath path = AppleTheme.CreateRoundedRect(rect, CornerRadius))
                {
                    Color fill = _pressed
                        ? (IsPrimary ? ControlPaint.Dark(BaseColor, 0.08f) : Color.FromArgb(215, 224, 236))
                        : (_hovered ? HoverColor : (IsBorderless && !IsPrimary ? Color.Transparent : BaseColor));

                    if (!this.Enabled)
                        fill = IsBorderless ? Color.Transparent : Color.FromArgb(238, 241, 245);

                    if (fill != Color.Transparent)
                    {
                        using (SolidBrush b = new SolidBrush(fill))
                        {
                            g.FillPath(b, path);
                        }
                    }

                    if (!IsBorderless || IsPrimary)
                    {
                        Color borderCol = IsPrimary
                            ? Color.FromArgb(32, 0, 0, 0)
                            : Color.FromArgb(165, 218, 224, 233);
                        using (Pen borderPen = new Pen(borderCol, 1f))
                        {
                            g.DrawPath(borderPen, path);
                        }
                    }
                }
            }

            Color textCol = this.Enabled ? (IsPrimary ? Color.White : this.ForeColor) : AppleTheme.TextSecondary;
            Color symCol = this.Enabled ? (IsPrimary ? Color.White : this.IconColor) : AppleTheme.TextSecondary;
            bool hasText = !string.IsNullOrEmpty(this.Text);
            bool hasIcon = IconType != AppleIconType.None;

            if (hasIcon && !hasText)
            {
                float iconSz = Math.Min(this.Width, this.Height) * 0.50f;
                RectangleF iconRect = new RectangleF((this.Width - iconSz) * 0.5f, (this.Height - iconSz) * 0.5f, iconSz, iconSz);
                AppleTheme.DrawSymbol(g, IconType, iconRect, symCol);
            }
            else if (hasIcon && hasText)
            {
                float iconSz = 15.5f;
                float startX;
                if (LeftAlignContent)
                {
                    startX = 10f;
                }
                else
                {
                    SizeF textSz = g.MeasureString(this.Text, this.Font);
                    float totalW = iconSz + 5f + textSz.Width;
                    startX = Math.Max(8f, (this.Width - totalW) * 0.5f);
                }

                RectangleF iconRect = new RectangleF(startX, (this.Height - iconSz) * 0.5f, iconSz, iconSz);
                AppleTheme.DrawSymbol(g, IconType, iconRect, symCol);

                using (SolidBrush tb = new SolidBrush(textCol))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center })
                {
                    float gap = LeftAlignContent ? 9f : 5f;
                    RectangleF textRect = new RectangleF(startX + iconSz + gap, 0, this.Width - (startX + iconSz + gap), this.Height);
                    g.DrawString(this.Text, this.Font, tb, textRect, sf);
                }
            }
            else if (hasText)
            {
                using (SolidBrush tb = new SolidBrush(textCol))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(this.Text, this.Font, tb, new RectangleF(0, 0, this.Width, this.Height), sf);
                }
            }
        }
    }

    // Crisp macOS-style Light Popover ContextMenuStrip Renderer
    public class AppleMenuRenderer : ToolStripProfessionalRenderer
    {
        public AppleMenuRenderer() : base(new AppleMenuColorTable()) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(6, 2, e.Item.Width - 12, e.Item.Height - 4);
            if (e.Item.Selected && e.Item.Enabled)
            {
                using (GraphicsPath gp = AppleTheme.CreateRoundedRect(r, 7f))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(232, 242, 255)))
                {
                    g.FillPath(b, gp);
                }
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (Pen p = new Pen(Color.FromArgb(230, 235, 242), 1f))
            {
                int y = e.Item.Height / 2;
                e.Graphics.DrawLine(p, 12, y, e.Item.Width - 12, y);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (Pen p = new Pen(Color.FromArgb(212, 220, 232), 1f))
            {
                e.Graphics.DrawRectangle(p, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
            }
        }
    }

    public class AppleMenuColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Color.White; } }
        public override Color ImageMarginGradientBegin { get { return Color.White; } }
        public override Color ImageMarginGradientMiddle { get { return Color.White; } }
        public override Color ImageMarginGradientEnd { get { return Color.White; } }
        public override Color MenuBorder { get { return Color.FromArgb(212, 220, 232); } }
    }

    // Fresh Apple Light Mode Smooth Pill Slider
    public class AppleSlider : Control
    {
        private int _min = -100;
        private int _max = 100;
        private int _val = 0;
        private bool _dragging = false;

        public event EventHandler ValueChanged;

        public int Minimum
        {
            get { return _min; }
            set { _min = value; Invalidate(); }
        }

        public int Maximum
        {
            get { return _max; }
            set { _max = value; Invalidate(); }
        }

        public int Value
        {
            get { return _val; }
            set
            {
                int clamped = Math.Max(_min, Math.Min(_max, value));
                if (_val != clamped)
                {
                    _val = clamped;
                    Invalidate();
                }
            }
        }

        public AppleSlider()
        {
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            this.SetStyle(ControlStyles.Selectable, false);
            this.BackColor = Color.Transparent;
            this.Height = 26;
            this.Cursor = Cursors.Hand;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                UpdateFromMouse(e.X);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging)
            {
                UpdateFromMouse(e.X);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _dragging = false;
            base.OnMouseUp(e);
        }

        private void UpdateFromMouse(int mouseX)
        {
            float pad = 10f;
            float trackW = Math.Max(1f, this.Width - pad * 2f);
            float ratio = (mouseX - pad) / trackW;
            ratio = Math.Max(0f, Math.Min(1f, ratio));
            int newVal = (int)Math.Round(_min + ratio * (_max - _min));
            if (newVal != _val)
            {
                _val = newVal;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float pad = 10f;
            float trackH = 5f;
            float trackY = (this.Height - trackH) * 0.5f;
            float trackW = Math.Max(10f, this.Width - pad * 2f);

            RectangleF trackRect = new RectangleF(pad, trackY, trackW, trackH);
            using (GraphicsPath tp = AppleTheme.CreateRoundedRect(trackRect, trackH * 0.5f))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(216, 222, 233)))
            {
                g.FillPath(tb, tp);
            }

            float ratio = (_max > _min) ? (float)(_val - _min) / (_max - _min) : 0f;
            float thumbX = pad + ratio * trackW;

            float zeroRatio = (_min < 0 && _max > 0) ? (float)(0 - _min) / (_max - _min) : 0f;
            float zeroX = pad + zeroRatio * trackW;
            float fillLeft = Math.Min(zeroX, thumbX);
            float fillW = Math.Abs(thumbX - zeroX);

            if (fillW > 1f)
            {
                RectangleF activeRect = new RectangleF(fillLeft, trackY, fillW, trackH);
                using (SolidBrush ab = new SolidBrush(AppleTheme.AccentBlue))
                {
                    g.FillRectangle(ab, activeRect);
                }
            }

            if (_min < 0 && _max > 0)
            {
                using (Pen zeroPen = new Pen(Color.FromArgb(160, 148, 163, 184), 1.5f))
                {
                    g.DrawLine(zeroPen, zeroX, trackY - 2.5f, zeroX, trackY + trackH + 2.5f);
                }
            }

            // Crisp white Apple knob with subtle drop shadow & border
            float thumbR = 8.0f;
            float cy = this.Height * 0.5f;
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(45, 0, 20, 50)))
            using (SolidBrush thumbBrush = new SolidBrush(Color.White))
            using (Pen knobBorder = new Pen(Color.FromArgb(190, 203, 213, 225), 1.2f))
            {
                g.FillEllipse(shadow, thumbX - thumbR, cy - thumbR + 1.5f, thumbR * 2f, thumbR * 2f);
                g.FillEllipse(thumbBrush, thumbX - thumbR, cy - thumbR, thumbR * 2f, thumbR * 2f);
                g.DrawEllipse(knobBorder, thumbX - thumbR, cy - thumbR, thumbR * 2f, thumbR * 2f);
            }
        }
    }

    // Zero-Flicker Virtualized Thumbnail Sidebar List (replaces WinForms ListBox to completely eliminate WM_ERASEBKGND flicker)
    public class AppleThumbnailList : Control
    {
        private List<PhotoItem> _items = new List<PhotoItem>();
        private int _currentIndex = -1;
        private int _anchorIndex = -1;
        private int _itemHeight = 62;
        private VScrollBar _vScroll;

        private static readonly Font NameFont = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold);
        private static readonly Font SubFont = new Font("Microsoft JhengHei UI", 8.0f, FontStyle.Regular);

        public event EventHandler<int> ItemClicked;
        public event EventHandler SelectionChanged;
        public event EventHandler ViewportChanged;

        public int ItemHeight
        {
            get { return _itemHeight; }
            set { _itemHeight = Math.Max(36, value); UpdateScrollRange(); Invalidate(); }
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
                if (_items == null || _items.Count == 0) return 0;
                return Math.Max(0, _vScroll.Value / _itemHeight);
            }
        }

        public int LastVisibleIndex
        {
            get
            {
                if (_items == null || _items.Count == 0) return -1;
                int first = FirstVisibleIndex;
                int visibleCount = (this.ClientSize.Height / _itemHeight) + 2;
                return Math.Min(_items.Count - 1, first + visibleCount);
            }
        }

        public AppleThumbnailList()
        {
            this.SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable,
                true);
            this.DoubleBuffered = true;
            this.BackColor = AppleTheme.BgSidebar;

            _vScroll = new VScrollBar
            {
                Dock = DockStyle.Right,
                Width = 14,
                Visible = false
            };
            _vScroll.Scroll += (s, e) =>
            {
                Invalidate();
                if (ViewportChanged != null) ViewportChanged(this, EventArgs.Empty);
            };
            _vScroll.ValueChanged += (s, e) =>
            {
                Invalidate();
                if (ViewportChanged != null) ViewportChanged(this, EventArgs.Empty);
            };
            this.Controls.Add(_vScroll);
        }

        public void SetItems(List<PhotoItem> items, int initialIndex)
        {
            _items = items ?? new List<PhotoItem>();
            _currentIndex = initialIndex;
            _anchorIndex = initialIndex;
            _vScroll.Value = 0;
            UpdateScrollRange();
            EnsureVisible(_currentIndex);
            Invalidate();
        }

        public void UpdateScrollRange()
        {
            int totalH = (_items != null ? _items.Count : 0) * _itemHeight;
            int viewH = Math.Max(1, this.ClientSize.Height);

            if (totalH > viewH)
            {
                _vScroll.Minimum = 0;
                _vScroll.SmallChange = _itemHeight;
                _vScroll.LargeChange = Math.Max(_itemHeight, viewH);
                _vScroll.Maximum = totalH - 1;
                if (_vScroll.Value > totalH - viewH)
                    _vScroll.Value = Math.Max(0, totalH - viewH);
                _vScroll.Visible = true;
            }
            else
            {
                _vScroll.Value = 0;
                _vScroll.Visible = false;
            }
        }

        public void EnsureVisible(int index)
        {
            if (_items == null || index < 0 || index >= _items.Count || !_vScroll.Visible) return;
            int itemTop = index * _itemHeight;
            int itemBottom = itemTop + _itemHeight;
            int viewTop = _vScroll.Value;
            int viewH = Math.Max(_itemHeight, this.ClientSize.Height);
            int viewBottom = viewTop + viewH;

            int newScroll = viewTop;
            if (itemTop < viewTop)
                newScroll = itemTop;
            else if (itemBottom > viewBottom)
                newScroll = itemBottom - viewH;

            int maxScroll = Math.Max(0, _items.Count * _itemHeight - viewH);
            newScroll = Math.Max(0, Math.Min(maxScroll, newScroll));
            if (newScroll != _vScroll.Value)
            {
                _vScroll.Value = newScroll;
                if (ViewportChanged != null) ViewportChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateScrollRange();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_vScroll.Visible)
            {
                int viewH = Math.Max(1, this.ClientSize.Height);
                int maxScroll = Math.Max(0, _items.Count * _itemHeight - viewH);
                int step = _itemHeight * 2;
                int next = _vScroll.Value + (e.Delta > 0 ? -step : step);
                next = Math.Max(0, Math.Min(maxScroll, next));
                if (next != _vScroll.Value)
                {
                    _vScroll.Value = next;
                    Invalidate();
                    if (ViewportChanged != null) ViewportChanged(this, EventArgs.Empty);
                }
            }
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            this.Focus();
            if (e.Button == MouseButtons.Left && _items != null && _items.Count > 0)
            {
                int clickedIdx = (_vScroll.Value + e.Y) / _itemHeight;
                if (clickedIdx >= 0 && clickedIdx < _items.Count)
                {
                    bool ctrl = (Control.ModifierKeys & Keys.Control) == Keys.Control;
                    bool shift = (Control.ModifierKeys & Keys.Shift) == Keys.Shift;

                    if (shift && _anchorIndex >= 0 && _anchorIndex < _items.Count)
                    {
                        int lo = Math.Min(_anchorIndex, clickedIdx);
                        int hi = Math.Max(_anchorIndex, clickedIdx);
                        for (int i = 0; i < _items.Count; i++)
                            _items[i].Selected = (i >= lo && i <= hi);
                    }
                    else if (ctrl)
                    {
                        _items[clickedIdx].Selected = !_items[clickedIdx].Selected;
                        _anchorIndex = clickedIdx;
                    }
                    else
                    {
                        for (int i = 0; i < _items.Count; i++)
                            _items[i].Selected = (i == clickedIdx);
                        _anchorIndex = clickedIdx;
                    }

                    _currentIndex = clickedIdx;
                    Invalidate();

                    if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
                    if (ItemClicked != null) ItemClicked(this, clickedIdx);
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaintBackground(PaintEventArgs pevent)
        {
            // Intentionally empty to prevent any background erase flicker; OnPaint fills the entire buffer
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(this.BackColor);

            if (_items == null || _items.Count == 0) return;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int scrollY = _vScroll.Value;
            int first = FirstVisibleIndex;
            int last = LastVisibleIndex;
            int availW = this.ClientSize.Width - (_vScroll.Visible ? _vScroll.Width : 0);

            using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (SolidBrush whiteCardBrush = new SolidBrush(Color.White))
            using (Pen cardBorderPen = new Pen(Color.FromArgb(234, 238, 244), 1f))
            using (SolidBrush phBrush = new SolidBrush(Color.FromArgb(238, 242, 246)))
            {
                for (int i = first; i <= last; i++)
                {
                    PhotoItem item = _items[i];
                    float rowY = i * _itemHeight - scrollY;
                    RectangleF pillRect = new RectangleF(2f, rowY + 3f, availW - 6f, _itemHeight - 6f);

                    bool isCurrent = (i == _currentIndex);
                    bool isSelected = item.Selected;

                    using (GraphicsPath path = AppleTheme.CreateRoundedRect(pillRect, 11f))
                    {
                        if (isCurrent || isSelected)
                        {
                            Color pillColor = isCurrent ? AppleTheme.AccentBlue : Color.FromArgb(224, 236, 252);
                            using (SolidBrush b = new SolidBrush(pillColor))
                            {
                                g.FillPath(b, path);
                            }
                        }
                        else
                        {
                            g.FillPath(whiteCardBrush, path);
                            g.DrawPath(cardBorderPen, path);
                        }
                    }

                    // 1. Draw 46x46 Rounded Thumbnail on Left
                    float thumbSz = 46f;
                    float thumbX = pillRect.X + 6f;
                    float thumbY = pillRect.Y + (pillRect.Height - thumbSz) * 0.5f;
                    RectangleF thumbRect = new RectangleF(thumbX, thumbY, thumbSz, thumbSz);

                    using (GraphicsPath thumbPath = AppleTheme.CreateRoundedRect(thumbRect, 8f))
                    {
                        Bitmap thumbBmp = item.Thumbnail ?? item.RawThumbnail;
                        if (thumbBmp != null)
                        {
                            GraphicsState st = g.Save();
                            g.SetClip(thumbPath);
                            g.DrawImage(thumbBmp, thumbRect);
                            g.Restore(st);
                        }
                        else
                        {
                            g.FillPath(phBrush, thumbPath);
                            RectangleF symRect = new RectangleF(thumbX + 11f, thumbY + 11f, 24f, 24f);
                            AppleTheme.DrawSymbol(g, AppleIconType.Photo, symRect, AppleTheme.TextSecondary);
                        }

                        using (Pen thumbBorder = new Pen(isCurrent ? Color.FromArgb(180, 255, 255, 255) : Color.FromArgb(215, 203, 213, 225), 1f))
                        {
                            g.DrawPath(thumbBorder, thumbPath);
                        }
                    }

                    // 2. Draw Filename & File Size / Modified Badge
                    float textX = thumbRect.Right + 10f;
                    float textW = Math.Max(20f, pillRect.Right - textX - 6f);

                    Color titleCol = isCurrent ? Color.White : (isSelected ? AppleTheme.AccentBlue : AppleTheme.TextPrimary);
                    Color subCol = isCurrent ? Color.FromArgb(225, 240, 255) : AppleTheme.TextSecondary;

                    using (SolidBrush titleBrush = new SolidBrush(titleCol))
                    using (SolidBrush subBrush = new SolidBrush(subCol))
                    {
                        g.DrawString(item.FileName, NameFont, titleBrush, new RectangleF(textX, pillRect.Y + 7f, textW, 20f), sf);

                        double kb = item.FileSize / 1024.0;
                        string sizeStr = kb >= 1024.0 ? string.Format("{0:F1} MB", kb / 1024.0) : string.Format("{0:F0} KB", kb);
                        if (item.IsVideo)
                        {
                            sizeStr += "  ·  🎬 影片";
                            if (!isCurrent) subBrush.Color = Color.FromArgb(79, 70, 229);
                        }
                        else if (item.IsAudio)
                        {
                            sizeStr += "  ·  🎵 音訊";
                            if (!isCurrent) subBrush.Color = Color.FromArgb(225, 29, 72);
                        }
                        else if (item.Adjustment.HasAdjustments)
                        {
                            sizeStr += "  ·  ● 已調光";
                            if (!isCurrent) subBrush.Color = Color.FromArgb(22, 163, 74);
                        }
                        g.DrawString(sizeStr, SubFont, subBrush, new RectangleF(textX, pillRect.Y + 28f, textW, 18f), sf);
                    }
                }
            }
        }
    }
}
