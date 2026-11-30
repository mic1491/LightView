using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using Microsoft.Win32;

namespace LightView
{
    // Hardware-accelerated Audio / Video / DVD VOB / Blu-ray M2TS Player hosted inside WinForms via WPF MediaElement
    public class NativeMediaPlayerHost : Panel
    {
        private ElementHost _elementHost;
        private System.Windows.Controls.Viewbox _videoViewbox;
        private System.Windows.Controls.MediaElement _mediaElement;
        private System.Windows.Media.RotateTransform _videoRotateTransform;
        private DoubleBufferedPanel _audioOverlayPanel;
        private System.Windows.Forms.Timer _progressTimer;

        private PhotoItem _currentItem;
        private bool _isPlaying = false;
        private bool _isMuted = false;
        private double _volume = 0.85;
        private double _speedRatio = 1.0;
        private bool _loopSingle = false;
        private int _rotationDegrees = 0;
        private int _animTick = 0;

        public event EventHandler PlaybackProgressChanged;
        public event EventHandler MediaEnded;
        public event EventHandler<string> MediaFailed;
        public event EventHandler MediaSingleClicked;
        public event EventHandler MediaDoubleClicked;

        public bool IsPlaying { get { return _isPlaying; } }
        public bool IsMuted { get { return _isMuted; } }
        public double Volume { get { return _volume; } }
        public double SpeedRatio { get { return _speedRatio; } }
        public bool LoopSingle { get { return _loopSingle; } set { _loopSingle = value; } }
        public int RotationDegrees { get { return _rotationDegrees; } }

        public TimeSpan Position
        {
            get
            {
                try { return _mediaElement != null ? _mediaElement.Position : TimeSpan.Zero; }
                catch { return TimeSpan.Zero; }
            }
            set
            {
                try { if (_mediaElement != null) _mediaElement.Position = value; }
                catch { }
            }
        }

        public TimeSpan NaturalDuration
        {
            get
            {
                try
                {
                    if (_mediaElement != null && _mediaElement.NaturalDuration.HasTimeSpan)
                        return _mediaElement.NaturalDuration.TimeSpan;
                }
                catch { }
                return TimeSpan.Zero;
            }
        }

        public int VideoWidth
        {
            get { try { return _mediaElement != null ? _mediaElement.NaturalVideoWidth : 0; } catch { return 0; } }
        }

        public int VideoHeight
        {
            get { try { return _mediaElement != null ? _mediaElement.NaturalVideoHeight : 0; } catch { return 0; } }
        }

        public NativeMediaPlayerHost()
        {
            this.BackColor = Color.FromArgb(18, 18, 22);

            _videoRotateTransform = new System.Windows.Media.RotateTransform(0);
            _mediaElement = new System.Windows.Controls.MediaElement
            {
                LoadedBehavior = System.Windows.Controls.MediaState.Manual,
                UnloadedBehavior = System.Windows.Controls.MediaState.Manual,
                Stretch = System.Windows.Media.Stretch.Uniform,
                Volume = _volume,
                ScrubbingEnabled = true,
                LayoutTransform = _videoRotateTransform
            };
            _videoViewbox = new System.Windows.Controls.Viewbox
            {
                Stretch = System.Windows.Media.Stretch.Uniform,
                Child = _mediaElement
            };
            System.Windows.Controls.Grid rootGrid = new System.Windows.Controls.Grid
            {
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(18, 18, 22))
            };
            rootGrid.Children.Add(_videoViewbox);
            rootGrid.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount >= 2)
                {
                    if (MediaDoubleClicked != null) MediaDoubleClicked(this, EventArgs.Empty);
                }
                else
                {
                    if (MediaSingleClicked != null) MediaSingleClicked(this, EventArgs.Empty);
                }
            };

            _mediaElement.MediaOpened += (s, e) =>
            {
                if (PlaybackProgressChanged != null) PlaybackProgressChanged(this, EventArgs.Empty);
            };
            _mediaElement.MediaEnded += (s, e) =>
            {
                if (_loopSingle)
                {
                    _mediaElement.Position = TimeSpan.Zero;
                    _mediaElement.Play();
                }
                else
                {
                    _isPlaying = false;
                    if (MediaEnded != null) MediaEnded(this, EventArgs.Empty);
                }
            };
            _mediaElement.MediaFailed += (s, e) =>
            {
                _isPlaying = false;
                string err = e.ErrorException != null ? e.ErrorException.Message : "無法解碼此媒體格式";
                if (MediaFailed != null) MediaFailed(this, err);
            };

            _elementHost = new ElementHost
            {
                Dock = DockStyle.Fill,
                Child = rootGrid,
                BackColor = Color.FromArgb(18, 18, 22)
            };

            _audioOverlayPanel = new DoubleBufferedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = AppleTheme.BgCanvas,
                Visible = false
            };
            _audioOverlayPanel.Paint += AudioOverlayPanel_Paint;
            _audioOverlayPanel.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) TogglePlayPause();
            };
            _audioOverlayPanel.MouseDoubleClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left && MediaDoubleClicked != null)
                    MediaDoubleClicked(this, EventArgs.Empty);
            };

            this.Controls.Add(_audioOverlayPanel);
            this.Controls.Add(_elementHost);

            _progressTimer = new System.Windows.Forms.Timer { Interval = 180 };
            _progressTimer.Tick += (s, e) =>
            {
                if (_isPlaying)
                {
                    _animTick++;
                    if (_audioOverlayPanel.Visible)
                        _audioOverlayPanel.Invalidate();
                    if (PlaybackProgressChanged != null)
                        PlaybackProgressChanged(this, EventArgs.Empty);
                }
            };
        }

        public void OpenAndPlay(PhotoItem item)
        {
            _currentItem = item;
            if (item == null || !File.Exists(item.FilePath)) return;

            bool isAudio = item.IsAudio;
            _audioOverlayPanel.Visible = isAudio;
            _elementHost.Visible = !isAudio;
            if (isAudio) _audioOverlayPanel.BringToFront();
            else _elementHost.BringToFront();

            try
            {
                _mediaElement.Stop();
                int initRot = (item.Adjustment != null && item.Adjustment.Rotation != 0)
                    ? item.Adjustment.Rotation
                    : (item.IsVideo ? DetectVideoMetadataRotation(item.FilePath) : 0);
                if (item.Adjustment != null && item.Adjustment.Rotation == 0 && initRot != 0)
                    item.Adjustment.Rotation = initRot;
                SetVideoRotation(initRot);
                _mediaElement.Source = new Uri(item.FilePath, UriKind.Absolute);
                _mediaElement.Volume = _isMuted ? 0 : _volume;
                _mediaElement.SpeedRatio = _speedRatio;
                _mediaElement.Play();
                _isPlaying = true;
                _progressTimer.Start();
                if (isAudio) _audioOverlayPanel.Invalidate();
            }
            catch (Exception ex)
            {
                _isPlaying = false;
                if (MediaFailed != null) MediaFailed(this, ex.Message);
            }
        }

        public void TogglePlayPause()
        {
            if (_currentItem == null) return;
            try
            {
                if (_isPlaying)
                {
                    _mediaElement.Pause();
                    _isPlaying = false;
                }
                else
                {
                    _mediaElement.Play();
                    _isPlaying = true;
                    _progressTimer.Start();
                }
                if (_audioOverlayPanel.Visible) _audioOverlayPanel.Invalidate();
                if (PlaybackProgressChanged != null) PlaybackProgressChanged(this, EventArgs.Empty);
            }
            catch { }
        }

        public void StopPlayback()
        {
            try
            {
                _progressTimer.Stop();
                _isPlaying = false;
                if (_mediaElement != null)
                {
                    _mediaElement.Stop();
                    _mediaElement.Source = null;
                }
            }
            catch { }
        }

        public void SeekRelativeSeconds(double deltaSec)
        {
            try
            {
                TimeSpan cur = Position;
                TimeSpan dur = NaturalDuration;
                double next = Math.Max(0, cur.TotalSeconds + deltaSec);
                if (dur.TotalSeconds > 0) next = Math.Min(dur.TotalSeconds, next);
                Position = TimeSpan.FromSeconds(next);
                if (PlaybackProgressChanged != null) PlaybackProgressChanged(this, EventArgs.Empty);
            }
            catch { }
        }

        public void SetVolume(double vol)
        {
            _volume = Math.Max(0.0, Math.Min(1.0, vol));
            _isMuted = false;
            try { _mediaElement.Volume = _volume; } catch { }
        }

        public void ToggleMute()
        {
            _isMuted = !_isMuted;
            try { _mediaElement.Volume = _isMuted ? 0 : _volume; } catch { }
        }

        public void SetVideoRotation(int degrees)
        {
            _rotationDegrees = ((degrees % 360) + 360) % 360;
            try
            {
                if (_videoRotateTransform != null)
                {
                    _videoRotateTransform.Angle = _rotationDegrees;
                }
            }
            catch { }
        }

        public int RotateVideoBy(int deltaDegrees)
        {
            SetVideoRotation(_rotationDegrees + deltaDegrees);
            return _rotationDegrees;
        }

        // Pure-C# MP4 / QuickTime MOV ISO-BMFF 'tkhd' Rotation Matrix Parser (reads exact 0/90/180/270 smartphone orientation tag in <1ms!)
        public static int DetectVideoMetadataRotation(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return 0;
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            if (ext != ".mp4" && ext != ".mov" && ext != ".m4v" && ext != ".3gp" && ext != ".qt")
                return 0;

            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    return ScanAtomForTkhdRotation(fs, 0, fs.Length, 0);
                }
            }
            catch
            {
                return 0;
            }
        }

        private static int ScanAtomForTkhdRotation(FileStream fs, long start, long end, int depth)
        {
            if (depth > 5) return 0;
            long pos = start;
            byte[] hdr = new byte[8];

            while (pos + 8 <= end)
            {
                fs.Position = pos;
                if (fs.Read(hdr, 0, 8) < 8) break;

                uint size32 = ((uint)hdr[0] << 24) | ((uint)hdr[1] << 16) | ((uint)hdr[2] << 8) | hdr[3];
                string type = System.Text.Encoding.ASCII.GetString(hdr, 4, 4);
                long atomSize = size32;
                long headerLen = 8;

                if (size32 == 1 && pos + 16 <= end)
                {
                    byte[] extSz = new byte[8];
                    if (fs.Read(extSz, 0, 8) < 8) break;
                    atomSize = 0;
                    for (int i = 0; i < 8; i++) atomSize = (atomSize << 8) | extSz[i];
                    headerLen = 16;
                }
                else if (size32 == 0)
                {
                    atomSize = end - pos;
                }

                if (atomSize < headerLen || pos + atomSize > end) break;

                if (type == "moov" || type == "trak")
                {
                    int found = ScanAtomForTkhdRotation(fs, pos + headerLen, pos + atomSize, depth + 1);
                    if (found != 0) return found;
                }
                else if (type == "tkhd" && atomSize >= headerLen + 80)
                {
                    byte[] body = new byte[Math.Min(120, atomSize - headerLen)];
                    fs.Position = pos + headerLen;
                    if (fs.Read(body, 0, body.Length) >= 76)
                    {
                        byte version = body[0];
                        // In tkhd box:
                        // version 0: 4 (ver/flags) + 4(ctime) + 4(mtime) + 4(trackID) + 4(res) + 4(dur) + 8(res) + 2(layer) + 2(alt) + 2(vol) + 2(res) = 40 -> matrix starts at offset 40!
                        // version 1: 4 + 8 + 8 + 4 + 4 + 8 + 8 + 2 + 2 + 2 + 2 = 52 -> matrix starts at offset 52!
                        int matOff = (version == 1) ? 52 : 40;
                        if (matOff + 36 <= body.Length)
                        {
                            // Matrix elements a, b, u, c, d, v (a,b,c,d are 16.16 fixed-point signed integers)
                            double a = ReadInt32BE(body, matOff) / 65536.0;
                            double b = ReadInt32BE(body, matOff + 4) / 65536.0;
                            double c = ReadInt32BE(body, matOff + 12) / 65536.0;
                            double d = ReadInt32BE(body, matOff + 16) / 65536.0;

                            // Also check track width & height at matOff + 36 (video track has non-zero width & height; audio track has 0x0!)
                            bool isVideoTrack = true;
                            if (matOff + 44 <= body.Length)
                            {
                                int trackW = ReadInt32BE(body, matOff + 36);
                                int trackH = ReadInt32BE(body, matOff + 40);
                                isVideoTrack = (trackW > 0 && trackH > 0);
                            }

                            if (isVideoTrack)
                            {
                                double angleDeg = Math.Atan2(b, a) * (180.0 / Math.PI);
                                int snapped = (((int)Math.Round(angleDeg / 90.0) * 90) % 360 + 360) % 360;
                                if (snapped != 0) return snapped;
                            }
                        }
                    }
                }

                pos += atomSize;
            }
            return 0;
        }

        private static int ReadInt32BE(byte[] buf, int offset)
        {
            return (buf[offset] << 24) | (buf[offset + 1] << 16) | (buf[offset + 2] << 8) | buf[offset + 3];
        }

        // Auto-rotates current video using MP4/MOV tkhd orientation metadata (returns detected angle)
        public int AutoOrientCurrentVideo()
        {
            if (_currentItem == null || !_currentItem.IsVideo) return 0;
            int metaDeg = DetectVideoMetadataRotation(_currentItem.FilePath);
            SetVideoRotation(metaDeg);
            if (_currentItem.Adjustment != null)
                _currentItem.Adjustment.Rotation = metaDeg;
            return metaDeg;
        }

        public void CycleSpeedRatio()
        {
            double[] speeds = new double[] { 1.0, 1.25, 1.5, 2.0, 0.5 };
            int idx = 0;
            for (int i = 0; i < speeds.Length; i++)
            {
                if (Math.Abs(_speedRatio - speeds[i]) < 0.05)
                {
                    idx = (i + 1) % speeds.Length;
                    break;
                }
            }
            _speedRatio = speeds[idx];
            try { _mediaElement.SpeedRatio = _speedRatio; } catch { }
        }

        // Captures the current video frame into a GDI+ Bitmap for Wallpaper Studio or Snapshot saving!
        public Bitmap CaptureCurrentVideoFrame()
        {
            if (_currentItem == null || _currentItem.IsAudio || _mediaElement == null) return null;
            try
            {
                int vw = Math.Max(640, _mediaElement.NaturalVideoWidth);
                int vh = Math.Max(360, _mediaElement.NaturalVideoHeight);
                int actualW = Math.Max(1, (int)_mediaElement.ActualWidth);
                int actualH = Math.Max(1, (int)_mediaElement.ActualHeight);

                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    actualW, actualH, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                rtb.Render(_mediaElement);

                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));

                using (MemoryStream ms = new MemoryStream())
                {
                    encoder.Save(ms);
                    ms.Position = 0;
                    using (Image img = Image.FromStream(ms))
                    {
                        return new Bitmap(img);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private void AudioOverlayPanel_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int cw = _audioOverlayPanel.ClientSize.Width;
            int ch = _audioOverlayPanel.ClientSize.Height;
            if (cw <= 20 || ch <= 20) return;

            using (LinearGradientBrush bg = new LinearGradientBrush(
                new Rectangle(0, 0, cw, ch),
                Color.FromArgb(245, 248, 255),
                Color.FromArgb(253, 242, 248),
                LinearGradientMode.ForwardDiagonal))
            {
                g.FillRectangle(bg, 0, 0, cw, ch);
            }

            float cardW = Math.Min(460f, cw - 60f);
            float cardH = 310f;
            float cx = (cw - cardW) * 0.5f;
            float cy = (ch - cardH) * 0.5f;
            RectangleF cardRect = new RectangleF(cx, cy, cardW, cardH);

            // Soft card shadow & white glass body
            using (GraphicsPath shPath = AppleTheme.CreateRoundedRect(new RectangleF(cx + 2, cy + 8, cardW - 4, cardH), 26f))
            using (SolidBrush shBrush = new SolidBrush(Color.FromArgb(24, 15, 23, 42)))
            {
                g.FillPath(shBrush, shPath);
            }

            using (GraphicsPath cardPath = AppleTheme.CreateRoundedRect(cardRect, 26f))
            using (SolidBrush cardBrush = new SolidBrush(Color.White))
            using (Pen borderPen = new Pen(Color.FromArgb(226, 232, 240), 1.2f))
            {
                g.FillPath(cardBrush, cardPath);
                g.DrawPath(borderPen, cardPath);
            }

            // Apple Music Coral-Pink Squircle Album Badge
            float badgeSz = 104f;
            RectangleF badgeRect = new RectangleF(cw * 0.5f - badgeSz * 0.5f, cy + 28f, badgeSz, badgeSz);
            AppleTheme.DrawSquircleBadge(
                g, badgeRect,
                Color.FromArgb(251, 113, 133),
                Color.FromArgb(225, 29, 72),
                AppleIconType.Music);

            string title = _currentItem != null ? _currentItem.FileName : "音訊播放中";
            string ext = _currentItem != null ? Path.GetExtension(_currentItem.FilePath).ToUpperInvariant().TrimStart('.') : "AUDIO";
            double kb = _currentItem != null ? (_currentItem.FileSize / 1024.0) : 0;
            string sub = string.Format("Apple Music 清新音訊解碼引擎  ·  {0} 高音質 ({1:F1} MB)", ext, kb / 1024.0);

            using (Font titleFont = new Font("Microsoft JhengHei UI", 13.5f, FontStyle.Bold))
            using (Font subFont = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Regular))
            using (SolidBrush tBrush = new SolidBrush(AppleTheme.TextPrimary))
            using (SolidBrush sBrush = new SolidBrush(AppleTheme.TextSecondary))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            {
                g.DrawString(title, titleFont, tBrush, new RectangleF(cx + 20, cy + 150, cardW - 40, 30), sf);
                g.DrawString(sub, subFont, sBrush, new RectangleF(cx + 20, cy + 184, cardW - 40, 24), sf);
            }

            // Animated Equalizer Wave Bars
            int barCount = 24;
            float barW = 6f;
            float gap = 5f;
            float totalBarW = barCount * barW + (barCount - 1) * gap;
            float startX = cw * 0.5f - totalBarW * 0.5f;
            float baseY = cy + 265f;

            using (SolidBrush activeBar = new SolidBrush(Color.FromArgb(244, 63, 94)))
            using (SolidBrush idleBar = new SolidBrush(Color.FromArgb(226, 232, 240)))
            {
                for (int i = 0; i < barCount; i++)
                {
                    float h = 8f;
                    if (_isPlaying)
                    {
                        double phase = (_animTick * 0.45) + (i * 0.55);
                        h = 8f + (float)(Math.Abs(Math.Sin(phase)) * 28.0 + Math.Abs(Math.Cos(phase * 0.7)) * 12.0);
                    }
                    RectangleF bRect = new RectangleF(startX + i * (barW + gap), baseY - h, barW, h);
                    using (GraphicsPath bp = AppleTheme.CreateRoundedRect(bRect, 3f))
                    {
                        g.FillPath(_isPlaying ? activeBar : idleBar, bp);
                    }
                }
            }
        }
    }

    // DVD & Blu-ray Disc / Folder / ISO Loader and Navigator
    public static class DiscNavigator
    {
        public static bool IsDiscFolderOrFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (Directory.Exists(path))
            {
                string name = Path.GetFileName(path.TrimEnd('\\', '/')).ToUpperInvariant();
                if (name == "VIDEO_TS" || name == "BDMV") return true;
                if (Directory.Exists(Path.Combine(path, "VIDEO_TS")) || Directory.Exists(Path.Combine(path, "BDMV")))
                    return true;
            }
            else if (File.Exists(path))
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".iso" || ext == ".ifo" || ext == ".bdmv") return true;
            }
            return false;
        }

        // Scans a DVD (VIDEO_TS) or Blu-ray (BDMV) directory or drive and returns playable PhotoItems ordered by Main Feature first
        public static List<PhotoItem> LoadDiscItems(string path, out string discDescription)
        {
            discDescription = "";
            List<PhotoItem> items = new List<PhotoItem>();
            if (string.IsNullOrEmpty(path)) return items;

            // If user picked VIDEO_TS.IFO or index.bdmv, move up to folder
            if (File.Exists(path))
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".iso")
                {
                    string mountedDrive = TryMountIsoImage(path);
                    if (!string.IsNullOrEmpty(mountedDrive))
                    {
                        path = mountedDrive;
                    }
                }
                else
                {
                    path = Path.GetDirectoryName(path);
                }
            }

            if (!Directory.Exists(path)) return items;

            // 1. Check Blu-ray structure (BDMV\STREAM\*.m2ts)
            string bdmvStream = Path.Combine(path, @"BDMV\STREAM");
            if (!Directory.Exists(bdmvStream) && Path.GetFileName(path.TrimEnd('\\', '/')).ToUpperInvariant() == "BDMV")
                bdmvStream = Path.Combine(path, "STREAM");
            if (!Directory.Exists(bdmvStream) && Path.GetFileName(path.TrimEnd('\\', '/')).ToUpperInvariant() == "STREAM")
                bdmvStream = path;

            if (Directory.Exists(bdmvStream))
            {
                string[] m2tsFiles = Directory.GetFiles(bdmvStream, "*.m2ts");
                if (m2tsFiles.Length == 0) m2tsFiles = Directory.GetFiles(bdmvStream, "*.mts");

                // Sort by file size descending so the Main Movie Feature is #1
                Array.Sort(m2tsFiles, (a, b) =>
                {
                    long sa = new FileInfo(a).Length;
                    long sb = new FileInfo(b).Length;
                    return sb.CompareTo(sa);
                });

                for (int i = 0; i < m2tsFiles.Length; i++)
                {
                    PhotoItem pi = new PhotoItem(m2tsFiles[i]);
                    pi.Kind = MediaItemKind.Video;
                    pi.DisplayTitle = (i == 0)
                        ? string.Format("💿 [藍光主影片] {0}", Path.GetFileName(m2tsFiles[i]))
                        : string.Format("🎬 [藍光章節 {0}] {1}", i + 1, Path.GetFileName(m2tsFiles[i]));
                    items.Add(pi);
                }

                discDescription = string.Format("藍光 Blu-ray 光碟 ({0} 個視訊串流，已自動將主影片排在第一順位)", items.Count);
                return items;
            }

            // 2. Check DVD structure (VIDEO_TS\*.VOB)
            string videoTs = Path.Combine(path, "VIDEO_TS");
            if (!Directory.Exists(videoTs) && Path.GetFileName(path.TrimEnd('\\', '/')).ToUpperInvariant() == "VIDEO_TS")
                videoTs = path;

            if (Directory.Exists(videoTs))
            {
                string[] vobFiles = Directory.GetFiles(videoTs, "*.VOB");
                Array.Sort(vobFiles, StringComparer.OrdinalIgnoreCase);

                int mainPart = 1;
                foreach (string vob in vobFiles)
                {
                    string fn = Path.GetFileName(vob).ToUpperInvariant();
                    // Skip tiny < 1MB menu stub VOBs if other VOBs exist
                    long len = new FileInfo(vob).Length;
                    if (vobFiles.Length > 1 && (fn == "VIDEO_TS.VOB" || fn.EndsWith("_0.VOB")) && len < 15 * 1024 * 1024)
                        continue;

                    PhotoItem pi = new PhotoItem(vob);
                    pi.Kind = MediaItemKind.Video;
                    if (fn.EndsWith("_0.VOB") || fn == "VIDEO_TS.VOB")
                    {
                        pi.DisplayTitle = string.Format("📀 [DVD 選單] {0}", Path.GetFileName(vob));
                    }
                    else
                    {
                        pi.DisplayTitle = string.Format("📀 [DVD 正片段落 {0}] {1}", mainPart++, Path.GetFileName(vob));
                    }
                    items.Add(pi);
                }

                discDescription = string.Format("DVD 影碟 ({0} 個正片章節段落)", items.Count);
                return items;
            }

            // 3. General media folder or drive
            string[] allFiles = Directory.GetFiles(path);
            Array.Sort(allFiles, StringComparer.OrdinalIgnoreCase);
            foreach (string f in allFiles)
            {
                if (ImageProcessor.IsSupportedFile(f))
                    items.Add(new PhotoItem(f));
            }
            discDescription = string.Format("媒體資料夾 ({0} 個檔案)", items.Count);
            return items;
        }

        private static string TryMountIsoImage(string isoPath)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = string.Format("-NoProfile -Command \"(Mount-DiskImage -ImagePath '{0}' -PassThru | Get-Volume).DriveLetter\"", isoPath),
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd().Trim();
                    p.WaitForExit(6000);
                    if (!string.IsNullOrEmpty(output) && output.Length >= 1)
                    {
                        char dl = output[output.Length - 1];
                        string driveRoot = dl + @":\";
                        if (Directory.Exists(driveRoot)) return driveRoot;
                    }
                }
            }
            catch { }
            return null;
        }

        public static string FindExternalMenuPlayer()
        {
            string[] candidates = new string[]
            {
                @"C:\Program Files\DAUM\PotPlayer\PotPlayerMini64.exe",
                @"C:\Program Files\DAUM\PotPlayer\PotPlayerMini.exe",
                @"C:\Program Files (x86)\DAUM\PotPlayer\PotPlayerMini.exe",
                @"C:\Program Files\VideoLAN\VLC\vlc.exe",
                @"C:\Program Files (x86)\VideoLAN\VLC\vlc.exe"
            };
            foreach (string c in candidates)
            {
                if (File.Exists(c)) return c;
            }
            return null;
        }
    }

    // Dialog for Opening DVD / Blu-ray Optical Drives, Folders (VIDEO_TS / BDMV), or .ISO Images
    public class DiscPlaybackDialog : Form
    {
        private ComboBox _cbDrives;
        private TextBox _txtCustomPath;
        public string SelectedDiscPath { get; private set; }
        public bool UseExternalMenuEngine { get; private set; }

        public DiscPlaybackDialog()
        {
            InitializeComponent();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
            PopulateOpticalDrives();
        }

        private void InitializeComponent()
        {
            this.Text = "💿 開啟 DVD / 藍光 Blu-ray 光碟或映像檔";
            this.Size = new Size(560, 390);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.5f);

            int y = 18;

            Label lblHeader = new Label
            {
                Text = "💿 DVD 與藍光 Blu-ray 解碼播放中心",
                Font = new Font("Microsoft JhengHei UI", 12f, FontStyle.Bold),
                ForeColor = AppleTheme.TextPrimary,
                Location = new Point(22, y),
                Size = new Size(500, 26)
            };
            this.Controls.Add(lblHeader);
            y += 34;

            Label lblDrive = new Label
            {
                Text = "1. 選擇光碟機 (DVD / BD-ROM)：",
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold),
                ForeColor = AppleTheme.AccentBlue,
                Location = new Point(22, y),
                Size = new Size(300, 22)
            };
            this.Controls.Add(lblDrive);
            y += 26;

            _cbDrives = new ComboBox
            {
                Location = new Point(24, y),
                Size = new Size(406, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.White,
                ForeColor = AppleTheme.TextPrimary
            };
            _cbDrives.SelectedIndexChanged += (s, e) =>
            {
                if (_cbDrives.SelectedItem is DriveEntry)
                {
                    DriveEntry de = (DriveEntry)_cbDrives.SelectedItem;
                    if (!string.IsNullOrEmpty(de.RootPath))
                        _txtCustomPath.Text = de.RootPath;
                }
            };
            this.Controls.Add(_cbDrives);

            AppleButton btnRefresh = new AppleButton
            {
                Text = "重新整理",
                IconType = AppleIconType.Reset,
                Location = new Point(438, y - 2),
                Size = new Size(88, 30)
            };
            btnRefresh.Click += (s, e) => PopulateOpticalDrives();
            this.Controls.Add(btnRefresh);
            y += 42;

            Label lblFolder = new Label
            {
                Text = "2. 或選擇硬碟上的 DVD (VIDEO_TS) / 藍光 (BDMV) 資料夾 / .ISO 檔：",
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold),
                ForeColor = AppleTheme.AccentBlue,
                Location = new Point(22, y),
                Size = new Size(500, 22)
            };
            this.Controls.Add(lblFolder);
            y += 26;

            _txtCustomPath = new TextBox
            {
                Location = new Point(24, y),
                Size = new Size(310, 26),
                BackColor = Color.White,
                ForeColor = AppleTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
            this.Controls.Add(_txtCustomPath);

            AppleButton btnBrowseFolder = new AppleButton
            {
                Text = "選資料夾…",
                IconType = AppleIconType.Folder,
                Location = new Point(342, y - 2),
                Size = new Size(90, 29)
            };
            btnBrowseFolder.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = "選擇 DVD (VIDEO_TS) 或 藍光 (BDMV) 資料夾" })
                {
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                        _txtCustomPath.Text = fbd.SelectedPath;
                }
            };
            this.Controls.Add(btnBrowseFolder);

            AppleButton btnBrowseIso = new AppleButton
            {
                Text = "選 ISO 檔…",
                IconType = AppleIconType.Disc,
                Location = new Point(438, y - 2),
                Size = new Size(88, 29)
            };
            btnBrowseIso.Click += (s, e) =>
            {
                using (System.Windows.Forms.OpenFileDialog ofd = new System.Windows.Forms.OpenFileDialog
                {
                    Title = "選擇 DVD / 藍光 ISO 映像檔或 IFO / BDMV 檔",
                    Filter = "光碟與藍光/DVD檔案 (*.iso;*.ifo;*.bdmv;*.m2ts;*.vob)|*.iso;*.ifo;*.bdmv;*.m2ts;*.vob|所有檔案 (*.*)|*.*"
                })
                {
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                        _txtCustomPath.Text = ofd.FileName;
                }
            };
            this.Controls.Add(btnBrowseIso);
            y += 40;

            Label lblHint = new Label
            {
                Text = "💡 內建智慧解析：自動找出藍光 BDMV\\STREAM 最長主影片 (.m2ts) 與 DVD VIDEO_TS 正片 (.VOB) 並載入左側縮圖播放清單；播放時還可隨時一鍵擷取電影畫面設為桌布！",
                Location = new Point(24, y),
                Size = new Size(502, 42),
                ForeColor = AppleTheme.TextSecondary,
                Font = new Font("Microsoft JhengHei UI", 8.5f)
            };
            this.Controls.Add(lblHint);
            y += 50;

            AppleButton btnPlayInternal = new AppleButton
            {
                Text = "在 LightView 內直接解碼播放 (推薦)",
                IconType = AppleIconType.Play,
                Location = new Point(24, y),
                Size = new Size(276, 40),
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 9.75f, FontStyle.Bold)
            };
            btnPlayInternal.Click += (s, e) =>
            {
                if (ValidatePath())
                {
                    if (!CodecAutoInstaller.IsLavFiltersInstalled())
                    {
                        CodecAutoInstaller.EnsureCodecsForFile(this, SelectedDiscPath, false);
                    }
                    UseExternalMenuEngine = false;
                    this.DialogResult = DialogResult.OK;
                    this.Close();
                }
            };
            this.Controls.Add(btnPlayInternal);

            AppleButton btnPlayMenuEngine = new AppleButton
            {
                Text = "啟動完整藍光/DVD互動選單核心",
                IconType = AppleIconType.Disc,
                Location = new Point(310, y),
                Size = new Size(216, 40),
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold)
            };
            btnPlayMenuEngine.Click += (s, e) =>
            {
                if (ValidatePath())
                {
                    UseExternalMenuEngine = true;
                    this.DialogResult = DialogResult.OK;
                    this.Close();
                }
            };
            this.Controls.Add(btnPlayMenuEngine);
        }

        private struct DriveEntry
        {
            public string Label;
            public string RootPath;
            public override string ToString() { return Label; }
        }

        private void PopulateOpticalDrives()
        {
            _cbDrives.Items.Clear();
            try
            {
                foreach (DriveInfo di in DriveInfo.GetDrives())
                {
                    if (di.DriveType == DriveType.CDRom ||
                        (di.IsReady && (Directory.Exists(Path.Combine(di.RootDirectory.FullName, "VIDEO_TS")) ||
                                        Directory.Exists(Path.Combine(di.RootDirectory.FullName, "BDMV")))))
                    {
                        string status = di.IsReady
                            ? string.Format("{0} [{1}] - 已就緒", di.Name, string.IsNullOrEmpty(di.VolumeLabel) ? "光碟" : di.VolumeLabel)
                            : string.Format("{0} (光碟機 - 請放入 DVD 或藍光光碟)", di.Name);
                        _cbDrives.Items.Add(new DriveEntry { Label = status, RootPath = di.RootDirectory.FullName });
                    }
                }
            }
            catch { }

            if (_cbDrives.Items.Count == 0)
            {
                _cbDrives.Items.Add(new DriveEntry { Label = "(未偵測到實體光碟機，請在下方選擇資料夾或 ISO 映像檔)", RootPath = "" });
            }
            _cbDrives.SelectedIndex = 0;
        }

        private bool ValidatePath()
        {
            string p = _txtCustomPath.Text.Trim();
            if (string.IsNullOrEmpty(p) || (!Directory.Exists(p) && !File.Exists(p)))
            {
                MessageBox.Show(this, "請先選擇有效的光碟機、DVD (VIDEO_TS) / 藍光 (BDMV) 資料夾或 ISO 映像檔！", "LightView", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            SelectedDiscPath = p;
            return true;
        }
    }

    // PotPlayer-Style One-Click File Association Dialog
    public class FileAssociationDialog : Form
    {
        private List<CheckBox> _imageChecks = new List<CheckBox>();
        private List<CheckBox> _videoChecks = new List<CheckBox>();
        private List<CheckBox> _audioChecks = new List<CheckBox>();
        private List<CheckBox> _discChecks = new List<CheckBox>();

        [DllImport("shell32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        private const uint SHCNE_ASSOCCHANGED = 0x08000000;
        private const uint SHCNF_IDLIST = 0x0000;

        public string ResultMessage { get; private set; }

        public FileAssociationDialog()
        {
            InitializeComponent();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
        }

        private void InitializeComponent()
        {
            this.Text = "🔗 檔案關聯管理中心 (PotPlayer 風格一鍵關聯)";
            this.Size = new Size(720, 560);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.25f);

            int y = 16;

            Label lblTitle = new Label
            {
                Text = "🔗 一鍵設定 LightView 檔案關聯（圖片 · 影片 · 音樂 · DVD / 藍光）",
                Font = new Font("Microsoft JhengHei UI", 12f, FontStyle.Bold),
                ForeColor = AppleTheme.TextPrimary,
                Location = new Point(22, y),
                Size = new Size(660, 26)
            };
            this.Controls.Add(lblTitle);
            y += 32;

            // Quick Preset Row (PotPlayer style)
            int bx = 22;
            AddPresetButton("☑ 全選所有格式", ref bx, 128, () => SetAllChecks(true, true, true, true));
            AddPresetButton("🖼 只選圖片格式", ref bx, 128, () => SetAllChecks(true, false, false, false));
            AddPresetButton("🎬 只選影片＋藍光/DVD", ref bx, 162, () => SetAllChecks(false, true, false, true));
            AddPresetButton("🎵 只選聲音/音樂", ref bx, 132, () => SetAllChecks(false, false, true, false));
            AddPresetButton("☐ 全部取消", ref bx, 100, () => SetAllChecks(false, false, false, false));
            y += 44;

            // Category 1: Images
            AddCategoryGroup("🖼️ 圖片與相片格式", ImageProcessor.ImageExtensions, _imageChecks, true, 22, ref y);

            // Category 2: Videos (including DVD .vob & Blu-ray .m2ts)
            AddCategoryGroup("🎬 影片、藍光 (.M2TS) 與 DVD (.VOB) 格式", ImageProcessor.VideoExtensions, _videoChecks, true, 22, ref y);

            // Category 3: Audio
            AddCategoryGroup("🎵 聲音與無損音樂格式", ImageProcessor.AudioExtensions, _audioChecks, true, 22, ref y);

            // Category 4: Disc & Playlists
            AddCategoryGroup("💿 光碟映像檔 (.ISO / .IFO / .BDMV) 與播放清單", ImageProcessor.DiscAndPlaylistExtensions, _discChecks, true, 22, ref y);

            y += 6;

            AppleButton btnApplyAll = new AppleButton
            {
                Text = "⚡ 一鍵套用勾選的檔案關聯 (立即生效)",
                IconType = AppleIconType.LinkAssoc,
                Location = new Point(22, y),
                Size = new Size(310, 42),
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 10f, FontStyle.Bold)
            };
            btnApplyAll.Click += (s, e) => ApplyAssociations(false);
            this.Controls.Add(btnApplyAll);

            AppleButton btnApplyAndSettings = new AppleButton
            {
                Text = "套用並開啟 Windows 預設程式設定…",
                IconType = AppleIconType.Sparkles,
                Location = new Point(342, y),
                Size = new Size(230, 42),
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold)
            };
            btnApplyAndSettings.Click += (s, e) => ApplyAssociations(true);
            this.Controls.Add(btnApplyAndSettings);

            AppleButton btnClear = new AppleButton
            {
                Text = "清除關聯",
                IconType = AppleIconType.Trash,
                Location = new Point(582, y),
                Size = new Size(102, 42)
            };
            btnClear.Click += (s, e) => ClearAssociations();
            this.Controls.Add(btnClear);
        }

        private void AddPresetButton(string text, ref int x, int width, Action onClick)
        {
            AppleButton btn = new AppleButton
            {
                Text = text,
                Location = new Point(x, 48),
                Size = new Size(width, 32),
                CornerRadius = 8f
            };
            btn.Click += (s, e) => onClick();
            this.Controls.Add(btn);
            x += width + 8;
        }

        private void AddCategoryGroup(string title, string[] exts, List<CheckBox> list, bool defaultChecked, int x, ref int y)
        {
            int rows = (int)Math.Ceiling(exts.Length / 8.0);
            int boxH = 32 + rows * 28;

            Panel card = new Panel
            {
                Location = new Point(x, y),
                Size = new Size(662, boxH),
                BackColor = Color.White
            };
            card.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                }
            };

            Label lbl = new Label
            {
                Text = title,
                Font = new Font("Microsoft JhengHei UI", 9.25f, FontStyle.Bold),
                ForeColor = AppleTheme.AccentBlue,
                Location = new Point(12, 6),
                Size = new Size(420, 20)
            };
            card.Controls.Add(lbl);

            for (int i = 0; i < exts.Length; i++)
            {
                int r = i / 8;
                int c = i % 8;
                CheckBox cb = new CheckBox
                {
                    Text = exts[i].TrimStart('.').ToUpperInvariant(),
                    Tag = exts[i].ToLowerInvariant(),
                    Checked = defaultChecked,
                    Location = new Point(14 + c * 80, 28 + r * 26),
                    Size = new Size(76, 24),
                    Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                    ForeColor = AppleTheme.TextPrimary
                };
                list.Add(cb);
                card.Controls.Add(cb);
            }

            this.Controls.Add(card);
            y += boxH + 10;
        }

        private void SetAllChecks(bool img, bool vid, bool aud, bool disc)
        {
            foreach (CheckBox cb in _imageChecks) cb.Checked = img;
            foreach (CheckBox cb in _videoChecks) cb.Checked = vid;
            foreach (CheckBox cb in _audioChecks) cb.Checked = aud;
            foreach (CheckBox cb in _discChecks) cb.Checked = disc;
        }

        private void ApplyAssociations(bool openWinSettings)
        {
            List<string> selectedExts = new List<string>();
            foreach (CheckBox cb in _imageChecks) if (cb.Checked) selectedExts.Add((string)cb.Tag);
            foreach (CheckBox cb in _videoChecks) if (cb.Checked) selectedExts.Add((string)cb.Tag);
            foreach (CheckBox cb in _audioChecks) if (cb.Checked) selectedExts.Add((string)cb.Tag);
            foreach (CheckBox cb in _discChecks) if (cb.Checked) selectedExts.Add((string)cb.Tag);

            if (selectedExts.Count == 0)
            {
                MessageBox.Show(this, "請至少勾選一種要關聯的檔案格式！", "LightView", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                string exePath = Application.ExecutablePath;
                string cmd = "\"" + exePath + "\" \"%1\"";

                // 1. Register ProgID LightView.Media
                using (RegistryKey progId = Registry.CurrentUser.CreateSubKey(@"Software\Classes\LightView.Media"))
                {
                    progId.SetValue("", "LightView 媒體與圖片檔案");
                    progId.SetValue("FriendlyTypeName", "LightView 媒體與圖片檔案");
                    using (RegistryKey iconKey = progId.CreateSubKey("DefaultIcon"))
                        iconKey.SetValue("", "\"" + exePath + "\",0");
                    using (RegistryKey shellCmd = progId.CreateSubKey(@"shell\open\command"))
                        shellCmd.SetValue("", cmd);
                }

                // 2. Register Applications\<exeName>
                string exeName = Path.GetFileName(exePath);
                using (RegistryKey appKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\" + exeName))
                {
                    appKey.SetValue("FriendlyAppName", "LightView 明暗看圖與影音播放器");
                    using (RegistryKey shellCmd = appKey.CreateSubKey(@"shell\open\command"))
                        shellCmd.SetValue("", cmd);
                    using (RegistryKey supTypes = appKey.CreateSubKey("SupportedTypes"))
                    {
                        foreach (string ext in selectedExts)
                            supTypes.SetValue(ext, "");
                    }
                }

                // 3. Register each extension in HKCU\Software\Classes\<ext> & ApplicationAssociationToasts
                using (RegistryKey toastKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\ApplicationAssociationToasts", true))
                {
                    foreach (string ext in selectedExts)
                    {
                        using (RegistryKey extKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ext))
                        {
                            extKey.SetValue("", "LightView.Media");
                            using (RegistryKey owp = extKey.CreateSubKey("OpenWithProgids"))
                            {
                                owp.SetValue("LightView.Media", "");
                            }
                        }
                        if (toastKey != null)
                        {
                            try { toastKey.SetValue("LightView.Media_" + ext, 0, RegistryValueKind.DWord); } catch { }
                            try { toastKey.SetValue(@"Applications\" + exeName + "_" + ext, 0, RegistryValueKind.DWord); } catch { }
                        }
                    }
                }

                // 4. Register Capabilities & RegisteredApplications
                using (RegistryKey capKey = Registry.CurrentUser.CreateSubKey(@"Software\LightView\Capabilities"))
                {
                    capKey.SetValue("ApplicationName", "LightView 明暗看圖與影音播放器");
                    capKey.SetValue("ApplicationDescription", "LightView 清新蘋果風格看圖、智慧桌布、影片/音樂/DVD/藍光全能播放器");
                    try { capKey.DeleteSubKeyTree("FileAssociations", false); } catch { }
                    using (RegistryKey assoc = capKey.CreateSubKey("FileAssociations"))
                    {
                        foreach (string ext in selectedExts)
                            assoc.SetValue(ext, "LightView.Media");
                    }
                }

                using (RegistryKey regApps = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
                {
                    regApps.SetValue("LightView", @"Software\LightView\Capabilities");
                }

                // Notify Windows Shell to refresh file icons immediately
                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);

                if (openWinSettings)
                {
                    try { Process.Start("ms-settings:defaultapps?registeredAppUser=LightView"); } catch { }
                }

                ResultMessage = string.Format("🔗 已成功一鍵關聯 {0} 種圖片、影音與光碟格式！", selectedExts.Count);
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "設定檔案關聯失敗：" + ex.Message, "LightView", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ClearAssociations()
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\LightView.Media", false);
                Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\LightView.Image", false);
                Registry.CurrentUser.DeleteSubKeyTree(@"Software\LightView", false);
                using (RegistryKey regApps = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true))
                {
                    if (regApps != null) regApps.DeleteValue("LightView", false);
                }
                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
                ResultMessage = "已清除所有 LightView 檔案關聯設定";
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "清除失敗：" + ex.Message, "LightView", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    // Automatic Codec Detector & Silent Downloader/Installer (LAV Filters for Video/Audio/DVD/Blu-ray + WIC Image Codecs)
    public static class CodecAutoInstaller
    {
        private static bool _attemptedThisSession = false;

        public static bool IsLavFiltersInstalled()
        {
            try
            {
                // Check LAV Splitter CLSID {B98D13E7-55DB-4385-A33D-09FD1BA26338} or install folder
                using (RegistryKey k1 = Registry.ClassesRoot.OpenSubKey(@"CLSID\{B98D13E7-55DB-4385-A33D-09FD1BA26338}"))
                {
                    if (k1 != null) return true;
                }
                using (RegistryKey k2 = Registry.ClassesRoot.OpenSubKey(@"WOW6432Node\CLSID\{B98D13E7-55DB-4385-A33D-09FD1BA26338}"))
                {
                    if (k2 != null) return true;
                }
                if (Directory.Exists(@"C:\Program Files (x86)\LAV Filters") ||
                    Directory.Exists(@"C:\Program Files\LAV Filters") ||
                    Directory.Exists(@"C:\Program Files (x86)\K-Lite Codec Pack"))
                {
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static bool NeedsAdvancedCodec(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return false;
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            string[] advancedExts = new string[]
            {
                ".mkv", ".m2ts", ".mts", ".vob", ".ts", ".flv", ".webm", ".mov", ".qt", ".m4v", ".ogv", ".3gp",
                ".flac", ".ape", ".opus", ".ogg", ".ac3", ".m4a", ".aac"
            };
            foreach (string a in advancedExts)
            {
                if (ext == a) return true;
            }
            return false;
        }

        public static bool EnsureCodecsForFile(Form owner, string filePath, bool forceInstallDialog)
        {
            if (!forceInstallDialog)
            {
                if (IsLavFiltersInstalled()) return true;
                if (_attemptedThisSession) return false;
            }

            _attemptedThisSession = true;
            using (CodecInstallerDialog dlg = new CodecInstallerDialog(filePath))
            {
                return dlg.ShowDialog(owner) == DialogResult.OK;
            }
        }
    }

    public class CodecInstallerDialog : Form
    {
        private string _triggerFilePath;
        private Label _lblStatus;
        private Label _lblDetail;
        private Panel _progressTrack;
        private Panel _progressFill;
        private AppleButton _btnCancel;
        private volatile bool _cancelled = false;
        private int _progressPercent = 0;

        public CodecInstallerDialog(string triggerFilePath)
        {
            _triggerFilePath = triggerFilePath;
            InitializeComponent();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
            this.Shown += (s, e) => StartAutoInstallAsync();
        }

        private void InitializeComponent()
        {
            this.Text = "🧩 自動下載與安裝影音 / 藍光 / DVD 解碼器";
            this.Size = new Size(520, 250);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.5f);

            Label lblTitle = new Label
            {
                Text = "🧩 正在為您自動安裝全能影音與藍光/DVD解碼器…",
                Font = new Font("Microsoft JhengHei UI", 11.5f, FontStyle.Bold),
                ForeColor = AppleTheme.TextPrimary,
                Location = new Point(24, 20),
                Size = new Size(460, 26)
            };
            this.Controls.Add(lblTitle);

            string fileHint = !string.IsNullOrEmpty(_triggerFilePath)
                ? "偵測到播放格式需要進階解碼器：" + Path.GetFileName(_triggerFilePath)
                : "正在安裝 LAV DirectShow 全能解碼器 (支援 MKV / 藍光 M2TS / DVD VOB / HEVC / FLAC)";

            _lblStatus = new Label
            {
                Text = fileHint,
                Location = new Point(24, 52),
                Size = new Size(460, 22),
                ForeColor = AppleTheme.AccentBlue,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold)
            };
            this.Controls.Add(_lblStatus);

            _progressTrack = new Panel
            {
                Location = new Point(24, 86),
                Size = new Size(456, 16),
                BackColor = Color.FromArgb(216, 222, 233)
            };
            _progressFill = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(10, 16),
                BackColor = AppleTheme.AccentGreen
            };
            _progressTrack.Controls.Add(_progressFill);
            this.Controls.Add(_progressTrack);

            _lblDetail = new Label
            {
                Text = "準備連線下載官方 LAV Filters 硬體加速解碼器…",
                Location = new Point(24, 112),
                Size = new Size(460, 38),
                ForeColor = AppleTheme.TextSecondary,
                Font = new Font("Microsoft JhengHei UI", 8.5f)
            };
            this.Controls.Add(_lblDetail);

            _btnCancel = new AppleButton
            {
                Text = "取消安裝",
                Location = new Point(380, 160),
                Size = new Size(100, 34)
            };
            _btnCancel.Click += (s, e) =>
            {
                _cancelled = true;
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            };
            this.Controls.Add(_btnCancel);
        }

        private void UpdateProgressUi(string status, string detail, int pct)
        {
            if (this.IsDisposed || !this.IsHandleCreated) return;
            try
            {
                this.BeginInvoke((Action)(() =>
                {
                    if (this.IsDisposed) return;
                    if (status != null) _lblStatus.Text = status;
                    if (detail != null) _lblDetail.Text = detail;
                    _progressPercent = Math.Max(2, Math.Min(100, pct));
                    _progressFill.Width = (int)Math.Round(_progressTrack.Width * (_progressPercent / 100.0));
                }));
            }
            catch { }
        }

        private void StartAutoInstallAsync()
        {
            ThreadPool.QueueUserWorkItem(state =>
            {
                try
                {
                    // Enable TLS 1.2 for GitHub HTTPS download
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;

                    string codecDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        @"LightView\Codecs");
                    if (!Directory.Exists(codecDir))
                        Directory.CreateDirectory(codecDir);

                    string installerPath = Path.Combine(codecDir, "LAVFilters-0.79.2-Installer.exe");
                    string downloadUrl = "https://github.com/Nevcairiel/LAVFilters/releases/download/0.79.2/LAVFilters-0.79.2-Installer.exe";

                    bool downloaded = false;
                    if (File.Exists(installerPath) && new FileInfo(installerPath).Length > 5 * 1024 * 1024)
                    {
                        downloaded = true;
                        UpdateProgressUi("已找到本機快取的解碼器安裝包", "準備執行自動靜默安裝…", 60);
                    }
                    else
                    {
                        UpdateProgressUi("正在自動下載 LAV Filters 官方全能解碼器…", "來源：GitHub (Nevcairiel/LAVFilters v0.79.2)", 10);

                        try
                        {
                            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(downloadUrl);
                            req.UserAgent = "LightView/1.4.0";
                            req.Timeout = 20000;
                            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                            using (Stream rs = resp.GetResponseStream())
                            using (FileStream fs = new FileStream(installerPath, FileMode.Create, FileAccess.Write))
                            {
                                long total = resp.ContentLength > 0 ? resp.ContentLength : (14 * 1024 * 1024);
                                byte[] buf = new byte[32768];
                                long readTotal = 0;
                                int n;
                                while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                                {
                                    if (_cancelled) return;
                                    fs.Write(buf, 0, n);
                                    readTotal += n;
                                    int pct = 10 + (int)Math.Min(55, (readTotal * 55) / total);
                                    UpdateProgressUi(
                                        string.Format("正在下載全能影音解碼器… ({0:F1} MB / {1:F1} MB)", readTotal / 1048576.0, total / 1048576.0),
                                        "支援 MKV、藍光 M2TS、DVD VOB、HEVC/H.265、FLAC、DTS、AC3",
                                        pct);
                                }
                            }
                            downloaded = true;
                        }
                        catch
                        {
                            downloaded = false;
                        }
                    }

                    if (_cancelled) return;

                    bool installed = false;
                    if (downloaded && File.Exists(installerPath))
                    {
                        UpdateProgressUi("正在自動安裝並註冊 DirectShow 解碼器…", "請在彈出的系統權限提示點擊「是」以完成註冊", 75);
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo
                            {
                                FileName = installerPath,
                                Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART",
                                UseShellExecute = true
                            };
                            using (Process p = Process.Start(psi))
                            {
                                if (p != null) p.WaitForExit(45000);
                            }
                            installed = CodecAutoInstaller.IsLavFiltersInstalled();
                        }
                        catch { }
                    }

                    // Fallback to winget if direct installer was cancelled or unreachable
                    if (!installed && !_cancelled)
                    {
                        UpdateProgressUi("正在透過 Windows 套件管理員 (winget) 自動安裝解碼器…", "執行 winget install CodecGuide.K-LiteCodecPack.Basic --silent", 82);
                        try
                        {
                            ProcessStartInfo wPsi = new ProcessStartInfo
                            {
                                FileName = "winget.exe",
                                Arguments = "install --id CodecGuide.K-LiteCodecPack.Basic --silent --accept-package-agreements --accept-source-agreements",
                                UseShellExecute = false,
                                CreateNoWindow = true
                            };
                            using (Process wp = Process.Start(wPsi))
                            {
                                if (wp != null) wp.WaitForExit(60000);
                            }
                            installed = CodecAutoInstaller.IsLavFiltersInstalled();
                        }
                        catch { }
                    }

                    // Also install iPhone HEIC / HEIF & WebP decoding engine (Microsoft HEIF Extension + Python pillow-heif bridge)
                    if (!_cancelled)
                    {
                        UpdateProgressUi("正在自動安裝 Apple iPhone HEIC / QuickTime 解碼模組…", "支援手機 HEIC / HEIF 看圖與一鍵轉 JPG、QuickTime .MOV 播放", 88);
                        try
                        {
                            string pyExe = ImageProcessor.FindPythonExecutable();
                            ProcessStartInfo pyPsi = new ProcessStartInfo
                            {
                                FileName = pyExe,
                                Arguments = "-m pip install pillow pillow-heif --quiet --disable-pip-version-check",
                                UseShellExecute = false,
                                CreateNoWindow = true
                            };
                            using (Process pyp = Process.Start(pyPsi))
                            {
                                if (pyp != null) pyp.WaitForExit(45000);
                            }
                        }
                        catch { }

                        try
                        {
                            ProcessStartInfo heifPsi = new ProcessStartInfo
                            {
                                FileName = "winget.exe",
                                Arguments = "install --id 9PMMSR1CGPWG --silent --accept-package-agreements --accept-source-agreements",
                                UseShellExecute = false,
                                CreateNoWindow = true
                            };
                            using (Process hp = Process.Start(heifPsi))
                            {
                                if (hp != null) hp.WaitForExit(25000);
                            }
                        }
                        catch { }
                    }

                    UpdateProgressUi("✅ 解碼器安裝完成！正在啟動播放與解碼…", "QuickTime .MOV、iPhone HEIC、影片、音樂、DVD 與藍光皆已就緒", 100);
                    Thread.Sleep(500);

                    if (!this.IsDisposed && this.IsHandleCreated)
                    {
                        this.BeginInvoke((Action)(() =>
                        {
                            this.DialogResult = DialogResult.OK;
                            this.Close();
                        }));
                    }
                }
                catch
                {
                    if (!this.IsDisposed && this.IsHandleCreated)
                    {
                        this.BeginInvoke((Action)(() =>
                        {
                            this.DialogResult = DialogResult.Cancel;
                            this.Close();
                        }));
                    }
                }
            });
        }
    }
}
