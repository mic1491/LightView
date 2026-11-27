using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace LightView
{
    public class SubtitleEntry
    {
        public double StartSec { get; set; }
        public double EndSec { get; set; }
        public string Text { get; set; }

        public override string ToString()
        {
            return string.Format("[{0:0.0}s ~ {1:0.0}s] {2}", StartSec, EndSec, Text);
        }
    }

    public class VideoPostConfig
    {
        // Intro
        public bool EnableIntro { get; set; }
        public double IntroDurationSec { get; set; }
        public int IntroThemeIndex { get; set; } // 0=Fresh Apple Dawn, 1=Midnight Aurora, 2=Blurred First Frame, 3=Cinema Black
        public string IntroTitle { get; set; }
        public string IntroSubtitle { get; set; }

        // Subtitles
        public List<SubtitleEntry> Subtitles { get; set; }
        public int SubtitleStyleIndex { get; set; } // 0=Apple Frosted Pill, 1=Cinema Outlined White, 2=Bright Yellow
        public float SubtitleFontScale { get; set; }

        // Outro
        public bool EnableOutro { get; set; }
        public double OutroDurationSec { get; set; }
        public string OutroTitle { get; set; }
        public string OutroSubtitle { get; set; }

        public VideoPostConfig()
        {
            EnableIntro = true;
            IntroDurationSec = 2.5;
            IntroThemeIndex = 0;
            IntroTitle = "LightView 螢幕錄影實錄";
            IntroSubtitle = DateTime.Now.ToString("yyyy.MM.dd") + " · HD 高畫質錄製";

            Subtitles = new List<SubtitleEntry>
            {
                new SubtitleEntry { StartSec = 0.0, EndSec = 4.0, Text = "歡迎收看這段螢幕錄影示範" }
            };
            SubtitleStyleIndex = 0;
            SubtitleFontScale = 1.0f;

            EnableOutro = true;
            OutroDurationSec = 2.5;
            OutroTitle = "感謝您的觀看";
            OutroSubtitle = "Thank You for Watching · LightView Studio";
        }
    }

    // Windows Native MCI WaveAudio Microphone Recorder (winmm.dll - Zero External Dependencies)
    public class WaveAudioRecorder
    {
        [DllImport("winmm.dll", EntryPoint = "mciSendStringW", CharSet = CharSet.Unicode)]
        private static extern int mciSendString(string lpszCommand, StringBuilder lpszReturnString, int cchReturn, IntPtr hwndCallback);

        private bool _isRecording = false;
        private bool _isPaused = false;

        public bool StartRecording()
        {
            try
            {
                mciSendString("close lvrec", null, 0, IntPtr.Zero);
                int r1 = mciSendString("open new Type waveaudio Alias lvrec", null, 0, IntPtr.Zero);
                if (r1 != 0) return false;

                // Configure 44.1kHz 16-bit Mono PCM for clear voice recording
                mciSendString("set lvrec time format ms bitspersample 16 channels 1 samplespersec 44100 bytespersec 88200 alignment 2", null, 0, IntPtr.Zero);
                int r2 = mciSendString("record lvrec", null, 0, IntPtr.Zero);
                _isRecording = (r2 == 0);
                _isPaused = false;
                return _isRecording;
            }
            catch
            {
                _isRecording = false;
                return false;
            }
        }

        public void PauseRecording()
        {
            if (_isRecording && !_isPaused)
            {
                try { mciSendString("pause lvrec", null, 0, IntPtr.Zero); _isPaused = true; } catch { }
            }
        }

        public void ResumeRecording()
        {
            if (_isRecording && _isPaused)
            {
                try { mciSendString("resume lvrec", null, 0, IntPtr.Zero); _isPaused = false; } catch { }
            }
        }

        public bool StopAndSaveWav(string wavPath)
        {
            if (!_isRecording) return false;
            _isRecording = false;
            try
            {
                mciSendString("stop lvrec", null, 0, IntPtr.Zero);
                if (File.Exists(wavPath)) File.Delete(wavPath);
                int r = mciSendString("save lvrec \"" + wavPath + "\"", null, 0, IntPtr.Zero);
                mciSendString("close lvrec", null, 0, IntPtr.Zero);
                return (r == 0 && File.Exists(wavPath));
            }
            catch
            {
                try { mciSendString("close lvrec", null, 0, IntPtr.Zero); } catch { }
                return false;
            }
        }
    }

    // Native Pure-C# RIFF AVI (M-JPEG Video + 16-bit PCM Audio) Muxer — 100% Zero External Dependency Video Writer
    public static class RiffAviMuxer
    {
        private struct AviChunkIndex
        {
            public uint ChunkId;
            public uint Flags;
            public uint Offset;
            public uint Length;
        }

        // Extracts raw PCM bytes and format header from a standard WAV file recorded by WaveAudioRecorder
        public static bool ParseWavFile(string wavPath, out ushort channels, out uint sampleRate, out ushort bitsPerSample, out byte[] pcmData)
        {
            channels = 1;
            sampleRate = 44100;
            bitsPerSample = 16;
            pcmData = null;

            if (string.IsNullOrEmpty(wavPath) || !File.Exists(wavPath)) return false;
            try
            {
                byte[] all = File.ReadAllBytes(wavPath);
                if (all.Length < 44) return false;

                int pos = 12;
                while (pos + 8 <= all.Length)
                {
                    string id = Encoding.ASCII.GetString(all, pos, 4);
                    int size = BitConverter.ToInt32(all, pos + 4);
                    pos += 8;
                    if (id == "fmt " && pos + 16 <= all.Length)
                    {
                        channels = BitConverter.ToUInt16(all, pos + 2);
                        sampleRate = BitConverter.ToUInt32(all, pos + 4);
                        bitsPerSample = BitConverter.ToUInt16(all, pos + 14);
                    }
                    else if (id == "data")
                    {
                        int actualLen = Math.Max(0, Math.Min(size, all.Length - pos));
                        pcmData = new byte[actualLen];
                        Buffer.BlockCopy(all, pos, pcmData, 0, actualLen);
                        return actualLen > 0;
                    }
                    pos += size + (size & 1);
                }
            }
            catch { }
            return false;
        }

        public static void WriteAviWithAudio(
            string outAviPath,
            int width,
            int height,
            int fps,
            int totalFrames,
            Func<int, byte[]> renderFrameJpegCallback,
            string mainAudioWavPath,
            double introSilenceSec,
            double outroSilenceSec,
            Action<int, int> progressCallback)
        {
            ushort channels = 1;
            uint sampleRate = 44100;
            ushort bitsPerSample = 16;
            byte[] rawMainPcm = null;
            bool hasAudio = ParseWavFile(mainAudioWavPath, out channels, out sampleRate, out bitsPerSample, out rawMainPcm);

            byte[] fullPcm = null;
            int blockAlign = channels * (bitsPerSample / 8);
            int bytesPerSec = (int)sampleRate * blockAlign;

            if (hasAudio && rawMainPcm != null && rawMainPcm.Length > 0)
            {
                int introBytes = ((int)Math.Round(introSilenceSec * sampleRate)) * blockAlign;
                int outroBytes = ((int)Math.Round(outroSilenceSec * sampleRate)) * blockAlign;
                int totalDurationBytes = ((int)Math.Ceiling((double)totalFrames / fps * sampleRate)) * blockAlign;
                fullPcm = new byte[Math.Max(totalDurationBytes, introBytes + rawMainPcm.Length + outroBytes)];
                Buffer.BlockCopy(rawMainPcm, 0, fullPcm, introBytes, Math.Min(rawMainPcm.Length, fullPcm.Length - introBytes));
            }

            using (FileStream fs = new FileStream(outAviPath, FileMode.Create, FileAccess.ReadWrite))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                uint microSecPerFrame = (uint)Math.Round(1000000.0 / Math.Max(1, fps));
                uint numStreams = (fullPcm != null) ? 2u : 1u;

                // 1. RIFF 'AVI ' Header
                WriteFourCC(bw, "RIFF");
                long riffSizePos = fs.Position;
                bw.Write((uint)0); // Placeholder
                WriteFourCC(bw, "AVI ");

                // 2. LIST 'hdrl'
                WriteFourCC(bw, "LIST");
                long hdrlSizePos = fs.Position;
                bw.Write((uint)0);
                long hdrlStart = fs.Position;
                WriteFourCC(bw, "hdrl");

                // 'avih' Main AVI Header (56 bytes)
                WriteFourCC(bw, "avih");
                bw.Write((uint)56);
                bw.Write(microSecPerFrame);
                bw.Write((uint)(width * height * 3 * fps)); // MaxBytesPerSec
                bw.Write((uint)0);                          // PaddingGranularity
                bw.Write((uint)0x00000810);                 // Flags: AVIF_HASINDEX | AVIF_ISINTERLEAVED
                bw.Write((uint)totalFrames);
                bw.Write((uint)0);                          // InitialFrames
                bw.Write(numStreams);
                bw.Write((uint)(width * height * 3));       // SuggestedBufferSize
                bw.Write((uint)width);
                bw.Write((uint)height);
                bw.Write((uint)0); bw.Write((uint)0); bw.Write((uint)0); bw.Write((uint)0);

                // Stream 0: Video 'strl'
                WriteFourCC(bw, "LIST");
                long vStrlSizePos = fs.Position;
                bw.Write((uint)0);
                long vStrlStart = fs.Position;
                WriteFourCC(bw, "strl");

                // 'strh' (56 bytes)
                WriteFourCC(bw, "strh");
                bw.Write((uint)56);
                WriteFourCC(bw, "vids");
                WriteFourCC(bw, "MJPG");
                bw.Write((uint)0); // Flags
                bw.Write((ushort)0); bw.Write((ushort)0);
                bw.Write((uint)0); // InitialFrames
                bw.Write((uint)1); // Scale
                bw.Write((uint)fps); // Rate
                bw.Write((uint)0); // Start
                bw.Write((uint)totalFrames); // Length
                bw.Write((uint)(width * height * 3)); // SuggestedBufferSize
                bw.Write((uint)9500); // Quality
                bw.Write((uint)0); // SampleSize
                bw.Write((short)0); bw.Write((short)0); bw.Write((short)width); bw.Write((short)height);

                // 'strf' BITMAPINFOHEADER (40 bytes)
                WriteFourCC(bw, "strf");
                bw.Write((uint)40);
                bw.Write((uint)40);
                bw.Write((int)width);
                bw.Write((int)height);
                bw.Write((ushort)1);
                bw.Write((ushort)24);
                WriteFourCC(bw, "MJPG");
                bw.Write((uint)(width * height * 3));
                bw.Write((int)0); bw.Write((int)0); bw.Write((uint)0); bw.Write((uint)0);

                PatchSize(bw, vStrlSizePos, vStrlStart);

                // Stream 1: Audio 'strl' (if audio exists)
                if (fullPcm != null)
                {
                    WriteFourCC(bw, "LIST");
                    long aStrlSizePos = fs.Position;
                    bw.Write((uint)0);
                    long aStrlStart = fs.Position;
                    WriteFourCC(bw, "strl");

                    uint totalAudioSamples = (uint)(fullPcm.Length / blockAlign);

                    WriteFourCC(bw, "strh");
                    bw.Write((uint)56);
                    WriteFourCC(bw, "auds");
                    bw.Write((uint)0); // PCM handler
                    bw.Write((uint)0);
                    bw.Write((ushort)0); bw.Write((ushort)0);
                    bw.Write((uint)0);
                    bw.Write((uint)blockAlign);      // Scale
                    bw.Write((uint)bytesPerSec);     // Rate
                    bw.Write((uint)0);
                    bw.Write(totalAudioSamples);     // Length
                    bw.Write((uint)bytesPerSec);     // SuggestedBufferSize
                    bw.Write((uint)0xFFFFFFFF);      // Quality
                    bw.Write((uint)blockAlign);      // SampleSize
                    bw.Write((short)0); bw.Write((short)0); bw.Write((short)0); bw.Write((short)0);

                    // 'strf' WAVEFORMATEX (16 bytes)
                    WriteFourCC(bw, "strf");
                    bw.Write((uint)16);
                    bw.Write((ushort)1);             // WAVE_FORMAT_PCM
                    bw.Write(channels);
                    bw.Write(sampleRate);
                    bw.Write((uint)bytesPerSec);
                    bw.Write((ushort)blockAlign);
                    bw.Write(bitsPerSample);

                    PatchSize(bw, aStrlSizePos, aStrlStart);
                }

                PatchSize(bw, hdrlSizePos, hdrlStart);

                // 3. LIST 'movi'
                WriteFourCC(bw, "LIST");
                long moviSizePos = fs.Position;
                bw.Write((uint)0);
                long moviStart = fs.Position;
                WriteFourCC(bw, "movi");

                List<AviChunkIndex> idxList = new List<AviChunkIndex>(totalFrames * 2);
                uint id00dc = 0x63643030; // '00dc'
                uint id01wb = 0x62773130; // '01wb'

                int audioOffset = 0;
                int audioBytesPerFrame = ((int)sampleRate / Math.Max(1, fps)) * blockAlign;

                for (int f = 0; f < totalFrames; f++)
                {
                    byte[] jpgBytes = renderFrameJpegCallback(f);
                    uint chunkOffset = (uint)(fs.Position - moviStart);
                    uint chunkLen = (uint)jpgBytes.Length;

                    WriteFourCC(bw, "00dc");
                    bw.Write(chunkLen);
                    bw.Write(jpgBytes);
                    if ((chunkLen & 1) == 1) bw.Write((byte)0);

                    idxList.Add(new AviChunkIndex
                    {
                        ChunkId = id00dc,
                        Flags = 0x10, // AVIIF_KEYFRAME
                        Offset = chunkOffset,
                        Length = chunkLen
                    });

                    // Interleave audio chunk for this frame
                    if (fullPcm != null && audioOffset < fullPcm.Length)
                    {
                        int aLen = (f == totalFrames - 1)
                            ? (fullPcm.Length - audioOffset)
                            : Math.Min(audioBytesPerFrame, fullPcm.Length - audioOffset);
                        if (aLen > 0)
                        {
                            uint aOffset = (uint)(fs.Position - moviStart);
                            WriteFourCC(bw, "01wb");
                            bw.Write((uint)aLen);
                            bw.Write(fullPcm, audioOffset, aLen);
                            if ((aLen & 1) == 1) bw.Write((byte)0);
                            audioOffset += aLen;

                            idxList.Add(new AviChunkIndex
                            {
                                ChunkId = id01wb,
                                Flags = 0x10,
                                Offset = aOffset,
                                Length = (uint)aLen
                            });
                        }
                    }

                    if (progressCallback != null && (f % 3 == 0 || f == totalFrames - 1))
                        progressCallback(f + 1, totalFrames);
                }

                PatchSize(bw, moviSizePos, moviStart);

                // 4. 'idx1' Index Chunk
                WriteFourCC(bw, "idx1");
                bw.Write((uint)(idxList.Count * 16));
                foreach (AviChunkIndex ci in idxList)
                {
                    bw.Write(ci.ChunkId);
                    bw.Write(ci.Flags);
                    bw.Write(ci.Offset);
                    bw.Write(ci.Length);
                }

                PatchSize(bw, riffSizePos, riffSizePos + 4);
            }
        }

        private static void WriteFourCC(BinaryWriter bw, string fourCC)
        {
            byte[] b = Encoding.ASCII.GetBytes(fourCC);
            bw.Write(b, 0, 4);
        }

        private static void PatchSize(BinaryWriter bw, long sizeFieldPos, long contentStartPos)
        {
            long cur = bw.BaseStream.Position;
            uint size = (uint)(cur - contentStartPos);
            bw.BaseStream.Position = sizeFieldPos;
            bw.Write(size);
            bw.BaseStream.Position = cur;
        }
    }

    // Compositor for rendering Intro Cards, Main Frame + Subtitles, and Outro Cards
    public static class VideoPostCompositor
    {
        public static double GetTotalDuration(List<string> mainFrameFiles, int fps, VideoPostConfig cfg)
        {
            double mainSec = (mainFrameFiles != null && mainFrameFiles.Count > 0)
                ? ((double)mainFrameFiles.Count / Math.Max(1, fps))
                : 4.0;
            double introSec = cfg.EnableIntro ? cfg.IntroDurationSec : 0.0;
            double outroSec = cfg.EnableOutro ? cfg.OutroDurationSec : 0.0;
            return introSec + mainSec + outroSec;
        }

        public static Bitmap RenderCompositeFrameAtTime(
            int width,
            int height,
            double currentSec,
            List<string> mainFrameFiles,
            int fps,
            VideoPostConfig cfg,
            Bitmap firstFrameCache,
            Bitmap lastFrameCache)
        {
            Bitmap canvas = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                double introSec = cfg.EnableIntro ? cfg.IntroDurationSec : 0.0;
                double mainSec = (mainFrameFiles != null && mainFrameFiles.Count > 0)
                    ? ((double)mainFrameFiles.Count / Math.Max(1, fps))
                    : 4.0;
                double outroStart = introSec + mainSec;
                double totalSec = outroStart + (cfg.EnableOutro ? cfg.OutroDurationSec : 0.0);

                // Phase 1: Intro Title Card
                if (cfg.EnableIntro && currentSec < introSec)
                {
                    double t = currentSec / Math.Max(0.1, introSec); // 0.0 -> 1.0
                    DrawTitleCard(g, width, height, cfg.IntroThemeIndex, cfg.IntroTitle, cfg.IntroSubtitle, t, firstFrameCache, true);
                    return canvas;
                }

                // Phase 3: Outro Closing Card
                if (cfg.EnableOutro && currentSec >= outroStart)
                {
                    double t = (currentSec - outroStart) / Math.Max(0.1, cfg.OutroDurationSec);
                    DrawTitleCard(g, width, height, cfg.IntroThemeIndex, cfg.OutroTitle, cfg.OutroSubtitle, t, lastFrameCache ?? firstFrameCache, false);
                    return canvas;
                }

                // Phase 2: Main Video Frame + Subtitles
                double mainLocalSec = Math.Max(0.0, currentSec - introSec);
                if (mainFrameFiles != null && mainFrameFiles.Count > 0)
                {
                    int frameIdx = Math.Max(0, Math.Min(mainFrameFiles.Count - 1, (int)Math.Floor(mainLocalSec * fps)));
                    string framePath = mainFrameFiles[frameIdx];
                    if (File.Exists(framePath))
                    {
                        using (FileStream fs = new FileStream(framePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (Image frameImg = Image.FromStream(fs, false, false))
                        {
                            g.DrawImage(frameImg, 0, 0, width, height);
                        }
                    }
                }
                else
                {
                    // Demo backdrop if no recording loaded yet
                    DrawTitleCard(g, width, height, 0, "（正片畫面預覽區）", "請先在右側點擊「開始螢幕錄影」或載入圖片/影片", 0.5, null, true);
                }

                // Render matching subtitles at mainLocalSec
                if (cfg.Subtitles != null)
                {
                    foreach (SubtitleEntry sub in cfg.Subtitles)
                    {
                        if (mainLocalSec >= sub.StartSec && mainLocalSec <= sub.EndSec && !string.IsNullOrEmpty(sub.Text))
                        {
                            DrawSubtitleOverlay(g, width, height, sub.Text, cfg.SubtitleStyleIndex, cfg.SubtitleFontScale);
                            break;
                        }
                    }
                }
            }
            return canvas;
        }

        private static void DrawTitleCard(
            Graphics g, int w, int h, int themeIdx, string title, string subtitle, double normalizedProgress, Bitmap bgFrame, bool isIntro)
        {
            // Background
            if (themeIdx == 2 && bgFrame != null)
            {
                g.DrawImage(bgFrame, 0, 0, w, h);
                using (SolidBrush darkTint = new SolidBrush(Color.FromArgb(145, 15, 23, 42)))
                {
                    g.FillRectangle(darkTint, 0, 0, w, h);
                }
            }
            else if (themeIdx == 1)
            {
                using (LinearGradientBrush lgb = new LinearGradientBrush(
                    new Rectangle(0, 0, w, h),
                    Color.FromArgb(24, 28, 68),
                    Color.FromArgb(12, 14, 28),
                    LinearGradientMode.ForwardDiagonal))
                {
                    g.FillRectangle(lgb, 0, 0, w, h);
                }
            }
            else if (themeIdx == 3)
            {
                g.Clear(Color.FromArgb(14, 14, 16));
            }
            else
            {
                // Fresh Apple Morning Dawn Gradient (Default)
                using (LinearGradientBrush lgb = new LinearGradientBrush(
                    new Rectangle(0, 0, w, h),
                    Color.FromArgb(238, 246, 255),
                    Color.FromArgb(228, 248, 240),
                    LinearGradientMode.ForwardDiagonal))
                {
                    g.FillRectangle(lgb, 0, 0, w, h);
                }
            }

            bool isLightTheme = (themeIdx == 0);

            // Smooth alpha fade-in / fade-out
            double fade = 1.0;
            if (normalizedProgress < 0.22) fade = normalizedProgress / 0.22;
            else if (normalizedProgress > 0.78) fade = (1.0 - normalizedProgress) / 0.22;
            int alpha = Math.Max(15, Math.Min(255, (int)Math.Round(fade * 255.0)));

            Color mainCol = isLightTheme
                ? Color.FromArgb(alpha, 29, 29, 31)
                : Color.FromArgb(alpha, 255, 255, 255);
            Color subCol = isLightTheme
                ? Color.FromArgb((int)(alpha * 0.8), 71, 85, 105)
                : Color.FromArgb((int)(alpha * 0.85), 186, 230, 253);

            // Decorative Apple squircle emblem above title
            float badgeSz = Math.Max(48f, h * 0.095f);
            RectangleF badgeRect = new RectangleF(w * 0.5f - badgeSz * 0.5f, h * 0.30f, badgeSz, badgeSz);
            AppleTheme.DrawSquircleBadge(
                g, badgeRect,
                Color.FromArgb(alpha, 56, 189, 248),
                Color.FromArgb(alpha, 0, 122, 255),
                isIntro ? AppleIconType.Video : AppleIconType.Sparkles);

            float titleFontSz = Math.Max(18f, h * 0.046f);
            float subFontSz = Math.Max(11f, h * 0.022f);

            using (Font tf = new Font("Microsoft JhengHei UI", titleFontSz, FontStyle.Bold))
            using (Font sfFont = new Font("Microsoft JhengHei UI", subFontSz, FontStyle.Regular))
            using (SolidBrush tb = new SolidBrush(mainCol))
            using (SolidBrush sb = new SolidBrush(subCol))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(title ?? "", tf, tb, new RectangleF(w * 0.08f, h * 0.43f, w * 0.84f, h * 0.12f), sf);
                g.DrawString(subtitle ?? "", sfFont, sb, new RectangleF(w * 0.08f, h * 0.55f, w * 0.84f, h * 0.08f), sf);
            }
        }

        private static void DrawSubtitleOverlay(Graphics g, int w, int h, string text, int styleIdx, float fontScale)
        {
            float baseFontSz = Math.Max(13f, h * 0.032f * Math.Max(0.7f, Math.Min(1.6f, fontScale)));
            using (Font subFont = new Font("Microsoft JhengHei UI", baseFontSz, FontStyle.Bold))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                SizeF textSz = g.MeasureString(text, subFont, (int)(w * 0.84f));
                float pillW = Math.Min(w * 0.90f, textSz.Width + 44f);
                float pillH = textSz.Height + 20f;
                float pillX = (w - pillW) * 0.5f;
                float pillY = h - pillH - Math.Max(24f, h * 0.065f);
                RectangleF pillRect = new RectangleF(pillX, pillY, pillW, pillH);

                if (styleIdx == 0)
                {
                    // Style 0: Apple Frosted Dark Pill + Crisp White Text
                    using (GraphicsPath gp = AppleTheme.CreateRoundedRect(pillRect, pillH * 0.45f))
                    using (SolidBrush pillBg = new SolidBrush(Color.FromArgb(195, 15, 23, 42)))
                    using (Pen borderPen = new Pen(Color.FromArgb(90, 255, 255, 255), 1.2f))
                    using (SolidBrush textBrush = new SolidBrush(Color.White))
                    {
                        g.FillPath(pillBg, gp);
                        g.DrawPath(borderPen, gp);
                        g.DrawString(text, subFont, textBrush, pillRect, sf);
                    }
                }
                else
                {
                    // Style 1 (White with Black Outline) or Style 2 (Bright Yellow with Black Outline)
                    Color fgColor = (styleIdx == 2) ? Color.FromArgb(250, 204, 21) : Color.White;
                    using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(230, 0, 0, 0)))
                    using (SolidBrush fgBrush = new SolidBrush(fgColor))
                    {
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            for (int dy = -2; dy <= 2; dy++)
                            {
                                if (dx == 0 && dy == 0) continue;
                                g.DrawString(text, subFont, shadowBrush,
                                    new RectangleF(pillRect.X + dx, pillRect.Y + dy, pillRect.Width, pillRect.Height), sf);
                            }
                        }
                        g.DrawString(text, subFont, fgBrush, pillRect, sf);
                    }
                }
            }
        }
    }

    // Floating Apple Mini Recording Pill Bar shown at top-right of screen while recording
    public class FloatingRecordBar : Form
    {
        private Label _lblTimer;
        private AppleButton _btnPause;
        private AppleButton _btnStop;

        public event EventHandler PauseToggleRequested;
        public event EventHandler StopRequested;

        public FloatingRecordBar()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.TopMost = true;
            this.ShowInTaskbar = false;
            this.Size = new Size(330, 48);
            this.BackColor = Color.FromArgb(24, 24, 28);
            this.ForeColor = Color.White;
            this.StartPosition = FormStartPosition.Manual;

            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            this.Location = new Point(workArea.Right - this.Width - 20, workArea.Top + 16);

            _lblTimer = new Label
            {
                Text = "🔴 錄影中 00:00",
                Font = new Font("Microsoft JhengHei UI", 10f, FontStyle.Bold),
                ForeColor = Color.FromArgb(252, 165, 165),
                Location = new Point(14, 12),
                Size = new Size(136, 24)
            };

            _btnPause = new AppleButton
            {
                Text = "暫停",
                IconType = AppleIconType.Pause,
                Location = new Point(154, 7),
                Size = new Size(74, 34),
                BaseColor = Color.FromArgb(63, 63, 70),
                HoverColor = Color.FromArgb(82, 82, 91),
                IsPrimary = true
            };
            _btnPause.Click += (s, e) =>
            {
                if (PauseToggleRequested != null) PauseToggleRequested(this, EventArgs.Empty);
            };

            _btnStop = new AppleButton
            {
                Text = "完成並後製",
                IconType = AppleIconType.Sparkles,
                Location = new Point(234, 7),
                Size = new Size(88, 34),
                BaseColor = Color.FromArgb(220, 38, 38),
                HoverColor = Color.FromArgb(185, 28, 28),
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 8.5f, FontStyle.Bold)
            };
            _btnStop.Click += (s, e) =>
            {
                if (StopRequested != null) StopRequested(this, EventArgs.Empty);
            };

            this.Controls.Add(_lblTimer);
            this.Controls.Add(_btnPause);
            this.Controls.Add(_btnStop);
        }

        public void UpdateElapsed(int seconds, bool isPaused)
        {
            _lblTimer.Text = string.Format("{0} {1:D2}:{2:D2}", isPaused ? "⏸ 已暫停" : "🔴 錄影中", seconds / 60, seconds % 60);
            _btnPause.Text = isPaused ? "繼續" : "暫停";
            _btnPause.IconType = isPaused ? AppleIconType.Play : AppleIconType.Pause;
        }
    }

    // Complete Screen Recorder + Video Post-Production Studio (Intro / Subtitles / Outro -> AVI/MP4)
    public class ScreenRecordAndStudioDialog : Form
    {
        private Form _ownerMainForm;
        private VideoPostConfig _config = new VideoPostConfig();

        // Recording state
        private string _sessionTempDir;
        private List<string> _capturedFrameFiles = new List<string>();
        private string _recordedWavPath;
        private int _recordFps = 12;
        private int _recordWidth = 1280;
        private int _recordHeight = 720;
        private bool _isRecording = false;
        private bool _isRecordPaused = false;
        private DateTime _recordStartTime;
        private double _pausedAccumSec = 0;
        private DateTime _pauseStartTime;
        private System.Windows.Forms.Timer _captureTimer;
        private WaveAudioRecorder _audioRecorder = new WaveAudioRecorder();
        private FloatingRecordBar _floatingBar;
        private Point _savedDialogLoc;
        private Point _savedOwnerLoc;
        private FormWindowState _savedOwnerState;

        // Cached preview bitmaps
        private Bitmap _firstFrameCache;
        private Bitmap _lastFrameCache;
        private Bitmap _currentPreviewBmp;
        private double _currentPreviewSec = 0.0;
        private System.Windows.Forms.Timer _previewPlayTimer;
        private bool _isPreviewPlaying = false;

        // UI Controls
        private DoubleBufferedPanel _previewCanvas;
        private AppleSlider _tbTimeline;
        private Label _lblTimeInfo;
        private AppleButton _btnPreviewPlay;
        private AppleButton _btnStartRecord;
        private CheckBox _chkRecordMic;
        private CheckBox _chkDrawCursor;
        private ComboBox _cbRecordRes;

        // Intro UI
        private CheckBox _chkIntro;
        private ComboBox _cbIntroTheme;
        private NumericUpDown _numIntroSec;
        private TextBox _txtIntroTitle;
        private TextBox _txtIntroSub;

        // Subtitle UI
        private ListBox _lbSubtitles;
        private NumericUpDown _numSubStart;
        private NumericUpDown _numSubEnd;
        private TextBox _txtSubText;
        private ComboBox _cbSubStyle;

        // Outro UI
        private CheckBox _chkOutro;
        private NumericUpDown _numOutroSec;
        private TextBox _txtOutroTitle;
        private TextBox _txtOutroSub;

        private bool _updatingUi = false;
        public string ExportedVideoPath { get; private set; }

        public ScreenRecordAndStudioDialog(Form ownerMainForm, Bitmap currentPhotoForSlideshow)
        {
            _ownerMainForm = ownerMainForm;
            _sessionTempDir = Path.Combine(Path.GetTempPath(), "LightView_Rec_" + DateTime.Now.ToString("HHmmss"));
            Directory.CreateDirectory(_sessionTempDir);

            // If user opened studio while viewing a photo, seed a 4-second clip from that photo so they can immediately test Intro/Subtitles/Outro!
            if (currentPhotoForSlideshow != null)
            {
                SeedFramesFromPhoto(currentPhotoForSlideshow);
            }

            InitializeComponent();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
            RefreshSubtitleListBox();
            RenderPreviewAt(0.0);
        }

        private void SeedFramesFromPhoto(Bitmap bmp)
        {
            try
            {
                _recordWidth = 1280;
                _recordHeight = 720;
                using (Bitmap scaled = new Bitmap(_recordWidth, _recordHeight, PixelFormat.Format24bppRgb))
                using (Graphics g = Graphics.FromImage(scaled))
                {
                    g.Clear(Color.FromArgb(20, 20, 24));
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    float sc = Math.Min((float)_recordWidth / bmp.Width, (float)_recordHeight / bmp.Height);
                    float dw = bmp.Width * sc;
                    float dh = bmp.Height * sc;
                    g.DrawImage(bmp, (_recordWidth - dw) * 0.5f, (_recordHeight - dh) * 0.5f, dw, dh);

                    string seedJpg = Path.Combine(_sessionTempDir, "frame_00000.jpg");
                    ImageProcessor.SaveJpg(scaled, seedJpg, 90);
                    _capturedFrameFiles.Clear();
                    // Create 48 virtual frame references (4 seconds at 12 fps) pointing to the seed frame
                    for (int i = 0; i < 48; i++)
                        _capturedFrameFiles.Add(seedJpg);

                    _firstFrameCache = new Bitmap(scaled);
                    _lastFrameCache = new Bitmap(scaled);
                }
            }
            catch { }
        }

        private void InitializeComponent()
        {
            this.Text = "🎥 螢幕錄影錄音 & 影片後製工作室（開場片頭 · 字幕 · 閉幕片尾）";
            this.Size = new Size(1220, 800);
            this.MinimumSize = new Size(1040, 680);
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.0f);

            _captureTimer = new System.Windows.Forms.Timer { Interval = 1000 / _recordFps };
            _captureTimer.Tick += CaptureTimer_Tick;

            _previewPlayTimer = new System.Windows.Forms.Timer { Interval = 100 };
            _previewPlayTimer.Tick += (s, e) =>
            {
                double total = VideoPostCompositor.GetTotalDuration(_capturedFrameFiles, _recordFps, _config);
                _currentPreviewSec += 0.1;
                if (_currentPreviewSec >= total)
                {
                    _currentPreviewSec = 0.0;
                    _isPreviewPlaying = false;
                    _previewPlayTimer.Stop();
                    _btnPreviewPlay.Text = "▶ 預覽播放";
                    _btnPreviewPlay.IconType = AppleIconType.Play;
                }
                RenderPreviewAt(_currentPreviewSec);
            };

            // Right scrollable control panel
            Panel rightPanel = new Panel
            {
                Dock = DockStyle.Right,
                Width = 440,
                BackColor = AppleTheme.BgHeader,
                Padding = new Padding(16, 12, 16, 12),
                AutoScroll = true
            };
            rightPanel.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                {
                    e.Graphics.DrawLine(p, 0, 0, 0, rightPanel.Height);
                }
            };

            // Left interactive preview & timeline
            Panel leftPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = AppleTheme.BgCanvas,
                Padding = new Padding(16)
            };

            Panel timelineBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 54,
                BackColor = AppleTheme.BgHeader
            };

            _btnPreviewPlay = new AppleButton
            {
                Text = "▶ 預覽播放",
                IconType = AppleIconType.Play,
                Location = new Point(12, 10),
                Size = new Size(104, 34),
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold)
            };
            _btnPreviewPlay.Click += (s, e) => TogglePreviewPlayback();

            _lblTimeInfo = new Label
            {
                Text = "00:00.0 / 00:09.0 (開場片頭)",
                Location = new Point(124, 16),
                Size = new Size(185, 22),
                ForeColor = AppleTheme.TextPrimary,
                Font = new Font("Segoe UI", 9.0f, FontStyle.Bold)
            };

            _tbTimeline = new AppleSlider
            {
                Location = new Point(315, 14),
                Size = new Size(380, 26),
                Minimum = 0,
                Maximum = 1000,
                Value = 0
            };
            _tbTimeline.ValueChanged += (s, e) =>
            {
                if (_updatingUi) return;
                double total = VideoPostCompositor.GetTotalDuration(_capturedFrameFiles, _recordFps, _config);
                double sec = (_tbTimeline.Value / 1000.0) * total;
                RenderPreviewAt(sec);
            };

            timelineBar.Controls.Add(_btnPreviewPlay);
            timelineBar.Controls.Add(_lblTimeInfo);
            timelineBar.Controls.Add(_tbTimeline);
            timelineBar.Resize += (s, e) =>
            {
                _tbTimeline.Width = Math.Max(120, timelineBar.ClientSize.Width - 330);
            };

            _previewCanvas = new DoubleBufferedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = AppleTheme.BgCanvas
            };
            _previewCanvas.Paint += PreviewCanvas_Paint;
            _previewCanvas.Resize += (s, e) => _previewCanvas.Invalidate();

            leftPanel.Controls.Add(_previewCanvas);
            leftPanel.Controls.Add(timelineBar);
            timelineBar.SendToBack();
            _previewCanvas.BringToFront();

            // Build Right Controls Top-Down
            int y = 10;

            // Section 1: Screen & Audio Recording
            AddHeader(rightPanel, "1. 🔴 螢幕錄影與麥克風錄音", ref y);

            _cbRecordRes = new ComboBox
            {
                Location = new Point(16, y),
                Size = new Size(240, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.White
            };
            _cbRecordRes.Items.AddRange(new object[]
            {
                "HD 順暢高畫質 (1280×720, 推薦)",
                "Full HD 高解析 (1920×1080)"
            });
            _cbRecordRes.SelectedIndex = 0;
            rightPanel.Controls.Add(_cbRecordRes);

            _chkRecordMic = new CheckBox
            {
                Text = "🎤 同步錄製麥克風聲音",
                Location = new Point(266, y + 2),
                Size = new Size(155, 24),
                Checked = true,
                Font = new Font("Microsoft JhengHei UI", 8.75f, FontStyle.Bold)
            };
            rightPanel.Controls.Add(_chkRecordMic);
            y += 32;

            _chkDrawCursor = new CheckBox
            {
                Text = "🖱️ 錄製滑鼠游標與黃色高亮光圈 (適合教學示範)",
                Location = new Point(18, y),
                Size = new Size(380, 22),
                Checked = true
            };
            rightPanel.Controls.Add(_chkDrawCursor);
            y += 28;

            _btnStartRecord = new AppleButton
            {
                Text = "🔴 開始螢幕錄影 (自動縮小視窗並顯示懸浮控制條)",
                IconType = AppleIconType.Video,
                Location = new Point(16, y),
                Size = new Size(396, 38),
                BaseColor = Color.FromArgb(220, 38, 38),
                HoverColor = Color.FromArgb(185, 28, 28),
                IsPrimary = true,
                Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold)
            };
            _btnStartRecord.Click += (s, e) => StartScreenRecordingSession();
            rightPanel.Controls.Add(_btnStartRecord);
            y += 46;

            // Section 2: Intro Title Card
            AddHeader(rightPanel, "2. ✨ 開場片頭設定 (Intro)", ref y);

            _chkIntro = new CheckBox
            {
                Text = "啟用開場片頭",
                Location = new Point(18, y + 2),
                Size = new Size(115, 24),
                Checked = true,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold)
            };
            _chkIntro.CheckedChanged += (s, e) => { _config.EnableIntro = _chkIntro.Checked; RenderPreviewAt(0.0); };
            rightPanel.Controls.Add(_chkIntro);

            Label lblIntroSec = new Label { Text = "秒數：", Location = new Point(136, y + 4), Size = new Size(44, 20) };
            _numIntroSec = new NumericUpDown
            {
                Location = new Point(180, y + 1),
                Size = new Size(54, 24),
                Minimum = 1,
                Maximum = 10,
                DecimalPlaces = 1,
                Increment = 0.5M,
                Value = 2.5M
            };
            _numIntroSec.ValueChanged += (s, e) => { _config.IntroDurationSec = (double)_numIntroSec.Value; RenderPreviewAt(0.0); };

            _cbIntroTheme = new ComboBox
            {
                Location = new Point(242, y),
                Size = new Size(170, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.White
            };
            _cbIntroTheme.Items.AddRange(new object[]
            {
                "🌸 清新蘋果晨曦白晝",
                "🌌 蘋果深邃極光午夜",
                "🖼️ 原片毛玻璃模糊漸入",
                "⬛ 電影經典黑底白字"
            });
            _cbIntroTheme.SelectedIndex = 0;
            _cbIntroTheme.SelectedIndexChanged += (s, e) => { _config.IntroThemeIndex = _cbIntroTheme.SelectedIndex; RenderPreviewAt(0.0); };
            rightPanel.Controls.Add(lblIntroSec);
            rightPanel.Controls.Add(_numIntroSec);
            rightPanel.Controls.Add(_cbIntroTheme);
            y += 30;

            Label lblIT1 = new Label { Text = "片頭主標題：", Location = new Point(16, y + 3), Size = new Size(80, 20) };
            _txtIntroTitle = new TextBox
            {
                Location = new Point(98, y),
                Size = new Size(314, 24),
                Text = _config.IntroTitle
            };
            _txtIntroTitle.TextChanged += (s, e) => { _config.IntroTitle = _txtIntroTitle.Text; RenderPreviewAt(0.5); };
            rightPanel.Controls.Add(lblIT1);
            rightPanel.Controls.Add(_txtIntroTitle);
            y += 28;

            Label lblIT2 = new Label { Text = "片頭副標題：", Location = new Point(16, y + 3), Size = new Size(80, 20) };
            _txtIntroSub = new TextBox
            {
                Location = new Point(98, y),
                Size = new Size(314, 24),
                Text = _config.IntroSubtitle
            };
            _txtIntroSub.TextChanged += (s, e) => { _config.IntroSubtitle = _txtIntroSub.Text; RenderPreviewAt(0.5); };
            rightPanel.Controls.Add(lblIT2);
            rightPanel.Controls.Add(_txtIntroSub);
            y += 34;

            // Section 3: Subtitles
            AddHeader(rightPanel, "3. 💬 後製加上多段字幕 (Subtitles)", ref y);

            Label lblSubT = new Label { Text = "正片秒數：", Location = new Point(16, y + 3), Size = new Size(68, 20) };
            _numSubStart = new NumericUpDown { Location = new Point(84, y), Size = new Size(56, 24), Minimum = 0, Maximum = 3600, DecimalPlaces = 1, Value = 0.0M };
            Label lblTo = new Label { Text = "~", Location = new Point(142, y + 3), Size = new Size(14, 20) };
            _numSubEnd = new NumericUpDown { Location = new Point(158, y), Size = new Size(56, 24), Minimum = 0.5M, Maximum = 3600, DecimalPlaces = 1, Value = 4.0M };

            AppleButton btnGrabTime = new AppleButton
            {
                Text = "取目前秒數",
                Location = new Point(220, y - 1),
                Size = new Size(78, 26),
                Font = new Font("Microsoft JhengHei UI", 8.0f)
            };
            btnGrabTime.Click += (s, e) =>
            {
                double introOffset = _config.EnableIntro ? _config.IntroDurationSec : 0.0;
                double mainSec = Math.Max(0.0, _currentPreviewSec - introOffset);
                _numSubStart.Value = (decimal)Math.Round(mainSec, 1);
                _numSubEnd.Value = (decimal)Math.Round(mainSec + 3.0, 1);
            };

            _cbSubStyle = new ComboBox
            {
                Location = new Point(304, y),
                Size = new Size(108, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.White
            };
            _cbSubStyle.Items.AddRange(new object[] { "蘋果毛玻璃底", "白字黑邊", "亮黃醒目字" });
            _cbSubStyle.SelectedIndex = 0;
            _cbSubStyle.SelectedIndexChanged += (s, e) => { _config.SubtitleStyleIndex = _cbSubStyle.SelectedIndex; RenderPreviewAt(_currentPreviewSec); };

            rightPanel.Controls.Add(lblSubT);
            rightPanel.Controls.Add(_numSubStart);
            rightPanel.Controls.Add(lblTo);
            rightPanel.Controls.Add(_numSubEnd);
            rightPanel.Controls.Add(btnGrabTime);
            rightPanel.Controls.Add(_cbSubStyle);
            y += 28;

            _txtSubText = new TextBox
            {
                Location = new Point(16, y),
                Size = new Size(264, 25),
                Text = "輸入要顯示的字幕內容…"
            };
            AppleButton btnAddSub = new AppleButton
            {
                Text = "➕ 新增",
                Location = new Point(286, y - 1),
                Size = new Size(60, 27),
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                IsPrimary = true
            };
            btnAddSub.Click += (s, e) =>
            {
                string t = _txtSubText.Text.Trim();
                if (!string.IsNullOrEmpty(t))
                {
                    double st = (double)_numSubStart.Value;
                    double en = Math.Max(st + 0.5, (double)_numSubEnd.Value);
                    _config.Subtitles.Add(new SubtitleEntry { StartSec = st, EndSec = en, Text = t });
                    RefreshSubtitleListBox();
                    double introOff = _config.EnableIntro ? _config.IntroDurationSec : 0.0;
                    RenderPreviewAt(introOff + st + 0.2);
                }
            };
            AppleButton btnDelSub = new AppleButton
            {
                Text = "刪除",
                Location = new Point(352, y - 1),
                Size = new Size(60, 27)
            };
            btnDelSub.Click += (s, e) =>
            {
                int idx = _lbSubtitles.SelectedIndex;
                if (idx >= 0 && idx < _config.Subtitles.Count)
                {
                    _config.Subtitles.RemoveAt(idx);
                    RefreshSubtitleListBox();
                    RenderPreviewAt(_currentPreviewSec);
                }
            };
            rightPanel.Controls.Add(_txtSubText);
            rightPanel.Controls.Add(btnAddSub);
            rightPanel.Controls.Add(btnDelSub);
            y += 30;

            _lbSubtitles = new ListBox
            {
                Location = new Point(16, y),
                Size = new Size(396, 76),
                BackColor = Color.White,
                ForeColor = AppleTheme.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };
            _lbSubtitles.SelectedIndexChanged += (s, e) =>
            {
                int idx = _lbSubtitles.SelectedIndex;
                if (idx >= 0 && idx < _config.Subtitles.Count)
                {
                    SubtitleEntry se = _config.Subtitles[idx];
                    _numSubStart.Value = (decimal)se.StartSec;
                    _numSubEnd.Value = (decimal)se.EndSec;
                    _txtSubText.Text = se.Text;
                    double introOff = _config.EnableIntro ? _config.IntroDurationSec : 0.0;
                    RenderPreviewAt(introOff + se.StartSec + 0.2);
                }
            };
            rightPanel.Controls.Add(_lbSubtitles);
            y += 84;

            // Section 4: Outro Closing Card
            AddHeader(rightPanel, "4. 🎬 閉幕片尾設定 (Outro)", ref y);

            _chkOutro = new CheckBox
            {
                Text = "啟用閉幕片尾",
                Location = new Point(18, y + 2),
                Size = new Size(115, 24),
                Checked = true,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold)
            };
            _chkOutro.CheckedChanged += (s, e) =>
            {
                _config.EnableOutro = _chkOutro.Checked;
                double total = VideoPostCompositor.GetTotalDuration(_capturedFrameFiles, _recordFps, _config);
                RenderPreviewAt(Math.Max(0, total - 1.0));
            };
            Label lblOutroSec = new Label { Text = "片尾秒數：", Location = new Point(140, y + 4), Size = new Size(68, 20) };
            _numOutroSec = new NumericUpDown
            {
                Location = new Point(210, y + 1),
                Size = new Size(56, 24),
                Minimum = 1,
                Maximum = 10,
                DecimalPlaces = 1,
                Increment = 0.5M,
                Value = 2.5M
            };
            _numOutroSec.ValueChanged += (s, e) => { _config.OutroDurationSec = (double)_numOutroSec.Value; };
            rightPanel.Controls.Add(_chkOutro);
            rightPanel.Controls.Add(lblOutroSec);
            rightPanel.Controls.Add(_numOutroSec);
            y += 28;

            Label lblOT1 = new Label { Text = "片尾主標題：", Location = new Point(16, y + 3), Size = new Size(80, 20) };
            _txtOutroTitle = new TextBox
            {
                Location = new Point(98, y),
                Size = new Size(314, 24),
                Text = _config.OutroTitle
            };
            _txtOutroTitle.TextChanged += (s, e) =>
            {
                _config.OutroTitle = _txtOutroTitle.Text;
                double total = VideoPostCompositor.GetTotalDuration(_capturedFrameFiles, _recordFps, _config);
                RenderPreviewAt(Math.Max(0, total - 1.0));
            };
            rightPanel.Controls.Add(lblOT1);
            rightPanel.Controls.Add(_txtOutroTitle);
            y += 28;

            Label lblOT2 = new Label { Text = "片尾副標題：", Location = new Point(16, y + 3), Size = new Size(80, 20) };
            _txtOutroSub = new TextBox
            {
                Location = new Point(98, y),
                Size = new Size(314, 24),
                Text = _config.OutroSubtitle
            };
            _txtOutroSub.TextChanged += (s, e) =>
            {
                _config.OutroSubtitle = _txtOutroSub.Text;
                double total = VideoPostCompositor.GetTotalDuration(_capturedFrameFiles, _recordFps, _config);
                RenderPreviewAt(Math.Max(0, total - 1.0));
            };
            rightPanel.Controls.Add(lblOT2);
            rightPanel.Controls.Add(_txtOutroSub);
            y += 34;

            // Section 5: Export Post-Produced Video
            AppleButton btnExportVideo = new AppleButton
            {
                Text = "💾 合成並匯出 MP4 影片 (H.264 全平台/手機/LINE 相容)…",
                IconType = AppleIconType.ExportShare,
                Location = new Point(16, y),
                Size = new Size(396, 42),
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                IsPrimary = true,
                CornerRadius = 11f,
                Font = new Font("Microsoft JhengHei UI", 9.75f, FontStyle.Bold)
            };
            btnExportVideo.Click += BtnExportVideo_Click;
            rightPanel.Controls.Add(btnExportVideo);

            this.Controls.Add(leftPanel);
            this.Controls.Add(rightPanel);
        }

        private void AddHeader(Panel parent, string text, ref int y)
        {
            Label lbl = new Label
            {
                Text = text,
                Font = new Font("Microsoft JhengHei UI", 9.75f, FontStyle.Bold),
                ForeColor = AppleTheme.AccentBlue,
                Location = new Point(14, y),
                Size = new Size(390, 22)
            };
            parent.Controls.Add(lbl);
            y += 24;
        }

        private void RefreshSubtitleListBox()
        {
            _lbSubtitles.Items.Clear();
            foreach (SubtitleEntry se in _config.Subtitles)
                _lbSubtitles.Items.Add(se);
        }

        private void TogglePreviewPlayback()
        {
            _isPreviewPlaying = !_isPreviewPlaying;
            if (_isPreviewPlaying)
            {
                _btnPreviewPlay.Text = "⏸ 暫停預覽";
                _btnPreviewPlay.IconType = AppleIconType.Pause;
                _previewPlayTimer.Start();
            }
            else
            {
                _btnPreviewPlay.Text = "▶ 預覽播放";
                _btnPreviewPlay.IconType = AppleIconType.Play;
                _previewPlayTimer.Stop();
            }
        }

        private void RenderPreviewAt(double sec)
        {
            double total = VideoPostCompositor.GetTotalDuration(_capturedFrameFiles, _recordFps, _config);
            _currentPreviewSec = Math.Max(0.0, Math.Min(total, sec));

            double introSec = _config.EnableIntro ? _config.IntroDurationSec : 0.0;
            double mainSec = (_capturedFrameFiles != null && _capturedFrameFiles.Count > 0)
                ? ((double)_capturedFrameFiles.Count / _recordFps) : 4.0;

            string phase = "正片與字幕";
            if (_config.EnableIntro && _currentPreviewSec < introSec) phase = "開場片頭";
            else if (_config.EnableOutro && _currentPreviewSec >= introSec + mainSec) phase = "閉幕片尾";

            _updatingUi = true;
            _lblTimeInfo.Text = string.Format("{0:00.0}s / {1:00.0}s ({2})", _currentPreviewSec, total, phase);
            if (total > 0)
            {
                int val = (int)Math.Round((_currentPreviewSec / total) * 1000.0);
                _tbTimeline.Value = Math.Max(0, Math.Min(1000, val));
            }
            _updatingUi = false;

            Bitmap old = _currentPreviewBmp;
            _currentPreviewBmp = VideoPostCompositor.RenderCompositeFrameAtTime(
                960, 540, _currentPreviewSec, _capturedFrameFiles, _recordFps, _config, _firstFrameCache, _lastFrameCache);
            if (old != null) old.Dispose();

            _previewCanvas.Invalidate();
        }

        private void PreviewCanvas_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(_previewCanvas.BackColor);
            if (_currentPreviewBmp == null) return;

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            int availW = _previewCanvas.ClientSize.Width - 20;
            int availH = _previewCanvas.ClientSize.Height - 20;
            if (availW <= 10 || availH <= 10) return;

            float sc = Math.Min((float)availW / _currentPreviewBmp.Width, (float)availH / _currentPreviewBmp.Height);
            float dw = _currentPreviewBmp.Width * sc;
            float dh = _currentPreviewBmp.Height * sc;
            float dx = (_previewCanvas.ClientSize.Width - dw) * 0.5f;
            float dy = (_previewCanvas.ClientSize.Height - dh) * 0.5f;

            using (SolidBrush sh = new SolidBrush(Color.FromArgb(28, 15, 23, 42)))
            {
                g.FillRectangle(sh, dx + 3, dy + 5, dw + 2, dh + 2);
            }
            g.DrawImage(_currentPreviewBmp, dx, dy, dw, dh);
        }

        // Screen & Audio Recording Session
        private void StartScreenRecordingSession()
        {
            if (_isRecording) return;

            _previewPlayTimer.Stop();
            _isPreviewPlaying = false;

            // Clear previous session frames
            _capturedFrameFiles.Clear();
            if (_firstFrameCache != null) { _firstFrameCache.Dispose(); _firstFrameCache = null; }
            if (_lastFrameCache != null) { _lastFrameCache.Dispose(); _lastFrameCache = null; }

            if (_cbRecordRes.SelectedIndex == 1)
            {
                _recordWidth = 1920;
                _recordHeight = 1080;
            }
            else
            {
                _recordWidth = 1280;
                _recordHeight = 720;
            }

            _recordedWavPath = Path.Combine(_sessionTempDir, "mic_audio.wav");
            if (_chkRecordMic.Checked)
            {
                _audioRecorder.StartRecording();
            }

            // Move studio & main form off-screen with Opacity = 0.0 while recording.
            // Because ScreenRecordAndStudioDialog is opened via modeless Show(), hiding/restoring never triggers modal ShowDialog termination.
            _savedDialogLoc = this.Location;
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

            _floatingBar = new FloatingRecordBar();
            _floatingBar.PauseToggleRequested += (s, e) =>
            {
                _isRecordPaused = !_isRecordPaused;
                if (_isRecordPaused)
                {
                    _pauseStartTime = DateTime.Now;
                    _audioRecorder.PauseRecording();
                }
                else
                {
                    _pausedAccumSec += (DateTime.Now - _pauseStartTime).TotalSeconds;
                    _audioRecorder.ResumeRecording();
                }
                int el = (int)Math.Max(0, (DateTime.Now - _recordStartTime).TotalSeconds - _pausedAccumSec);
                _floatingBar.UpdateElapsed(el, _isRecordPaused);
            };
            _floatingBar.StopRequested += (s, e) =>
            {
                // Defer stop handling via BeginInvoke so FloatingRecordBar's button click message finishes cleanly first
                if (!this.IsDisposed && this.IsHandleCreated)
                {
                    this.BeginInvoke((Action)(() => StopScreenRecordingSession()));
                }
                else if (!this.IsDisposed)
                {
                    StopScreenRecordingSession();
                }
            };
            // Show FloatingRecordBar as an independent top-level TopMost window (without owner)
            // so closing FloatingRecordBar does not transfer Win32 owner activation in unexpected ways.
            _floatingBar.Show();

            _isRecording = true;
            _isRecordPaused = false;
            _pausedAccumSec = 0;
            _recordStartTime = DateTime.Now;
            _captureTimer.Start();
            // Immediately capture frame 0 so even a very short recording (<100ms) has at least 1 valid frame for post-production!
            CaptureTimer_Tick(this, EventArgs.Empty);
        }

        private void CaptureTimer_Tick(object sender, EventArgs e)
        {
            if (!_isRecording || _isRecordPaused) return;

            try
            {
                Rectangle scr = Screen.PrimaryScreen.Bounds;
                using (Bitmap rawScreen = new Bitmap(scr.Width, scr.Height, PixelFormat.Format24bppRgb))
                {
                    using (Graphics gs = Graphics.FromImage(rawScreen))
                    {
                        gs.CopyFromScreen(scr.Left, scr.Top, 0, 0, scr.Size, CopyPixelOperation.SourceCopy);

                        if (_chkDrawCursor.Checked)
                        {
                            Point curPos = Cursor.Position;
                            int cx = curPos.X - scr.Left;
                            int cy = curPos.Y - scr.Top;
                            gs.SmoothingMode = SmoothingMode.AntiAlias;
                            using (SolidBrush halo = new SolidBrush(Color.FromArgb(95, 250, 204, 21)))
                            using (Pen cursorPen = new Pen(Color.FromArgb(220, 234, 88, 12), 2.2f))
                            {
                                gs.FillEllipse(halo, cx - 18, cy - 18, 36, 36);
                                gs.DrawEllipse(cursorPen, cx - 8, cy - 8, 16, 16);
                            }
                        }
                    }

                    using (Bitmap scaled = new Bitmap(_recordWidth, _recordHeight, PixelFormat.Format24bppRgb))
                    using (Graphics gOut = Graphics.FromImage(scaled))
                    {
                        gOut.InterpolationMode = InterpolationMode.Bilinear;
                        gOut.DrawImage(rawScreen, 0, 0, _recordWidth, _recordHeight);

                        string frameFile = Path.Combine(_sessionTempDir, string.Format("rec_{0:D5}.jpg", _capturedFrameFiles.Count));
                        ImageProcessor.SaveJpg(scaled, frameFile, 85);
                        _capturedFrameFiles.Add(frameFile);

                        if (_firstFrameCache == null) _firstFrameCache = new Bitmap(scaled);
                        if (_lastFrameCache != null) _lastFrameCache.Dispose();
                        _lastFrameCache = new Bitmap(scaled);
                    }
                }

                if (_floatingBar != null && !_floatingBar.IsDisposed)
                {
                    int el = (int)Math.Max(0, (DateTime.Now - _recordStartTime).TotalSeconds - _pausedAccumSec);
                    _floatingBar.UpdateElapsed(el, false);
                }
            }
            catch { }
        }

        private void StopScreenRecordingSession()
        {
            if (!_isRecording) return;
            _isRecording = false;
            try { _captureTimer.Stop(); } catch { }

            // Ensure at least 1 frame was captured
            if (_capturedFrameFiles.Count == 0)
            {
                try
                {
                    _isRecording = true;
                    _isRecordPaused = false;
                    CaptureTimer_Tick(this, EventArgs.Empty);
                    _isRecording = false;
                }
                catch { _isRecording = false; }
            }

            if (_chkRecordMic.Checked)
            {
                try { _audioRecorder.StopAndSaveWav(_recordedWavPath); } catch { }
            }

            if (_floatingBar != null)
            {
                FloatingRecordBar barToClose = _floatingBar;
                _floatingBar = null;
                try { barToClose.Hide(); barToClose.Close(); barToClose.Dispose(); } catch { }
            }

            try
            {
                if (_ownerMainForm != null && !_ownerMainForm.IsDisposed)
                {
                    _ownerMainForm.Location = _savedOwnerLoc;
                    if (_savedOwnerState == FormWindowState.Maximized)
                        _ownerMainForm.WindowState = FormWindowState.Maximized;
                    _ownerMainForm.Opacity = 1.0;
                    _ownerMainForm.Show();
                }
            }
            catch { }

            try
            {
                if (!this.IsDisposed)
                {
                    this.WindowState = FormWindowState.Normal;
                    this.Location = _savedDialogLoc;
                    this.Opacity = 1.0;
                    this.Show();
                    this.BringToFront();
                    this.Activate();
                }
            }
            catch { }

            try
            {
                double recSec = (double)_capturedFrameFiles.Count / _recordFps;
                _btnStartRecord.Text = string.Format("🔴 重新錄製螢幕 (目前已錄製 {0:0.0} 秒，共 {1} 影格 — 可在下方加片頭/字幕/片尾)", recSec, _capturedFrameFiles.Count);
                RenderPreviewAt(0.0);
            }
            catch { }
        }

        private void BtnExportVideo_Click(object sender, EventArgs e)
        {
            if (_capturedFrameFiles.Count == 0)
            {
                MessageBox.Show(this, "請先點擊上方「🔴 開始螢幕錄影」錄製一段畫面，再進行後製匯出！", "LightView", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "儲存後製完成的 MP4 影片 / 動態 GIF (含開場片頭 / 字幕 / 閉幕片尾 / 音訊)";
                sfd.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                sfd.FileName = "LightView_後製影片_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".mp4";
                sfd.Filter = "MP4 高清全平台通用影片 (*.mp4 - H.264/AAC 手機/LINE/網頁皆可播)|*.mp4|動態 GIF 圖片 (*.gif - LINE/簡報自動循環動圖)|*.gif|AVI 無損影音檔 (*.avi - M-JPEG/PCM)|*.avi";
                sfd.FilterIndex = 1;

                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    string outPath = sfd.FileName;
                    bool wantGif = outPath.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);
                    bool wantAvi = outPath.EndsWith(".avi", StringComparison.OrdinalIgnoreCase);

                    double totalSec = VideoPostCompositor.GetTotalDuration(_capturedFrameFiles, _recordFps, _config);
                    int totalFrames = Math.Max(1, (int)Math.Round(totalSec * _recordFps));
                    double introSec = _config.EnableIntro ? _config.IntroDurationSec : 0.0;
                    double outroSec = _config.EnableOutro ? _config.OutroDurationSec : 0.0;

                    Cursor old = this.Cursor;
                    this.Cursor = Cursors.WaitCursor;
                    try
                    {
                        if (wantGif)
                        {
                            // Export compact 640px animated GIF89a at ~8fps so it plays smoothly in LINE / PowerPoint!
                            int gifW = 640;
                            int gifH = Math.Max(180, (int)Math.Round(gifW * ((double)_recordHeight / _recordWidth)));
                            int gifFps = 8;
                            int gifFramesCount = Math.Max(1, Math.Min(180, (int)Math.Round(totalSec * gifFps)));
                            List<Bitmap> gifFrames = new List<Bitmap>(gifFramesCount);
                            try
                            {
                                for (int gf = 0; gf < gifFramesCount; gf++)
                                {
                                    double tSec = (double)gf / gifFps;
                                    gifFrames.Add(VideoPostCompositor.RenderCompositeFrameAtTime(
                                        gifW, gifH, tSec, _capturedFrameFiles, _recordFps, _config, _firstFrameCache, _lastFrameCache));
                                    if (gf % 4 == 0 || gf == gifFramesCount - 1)
                                    {
                                        this.Text = string.Format("🎞️ 正在合成動態 GIF… ({0}%)", ((gf + 1) * 100) / gifFramesCount);
                                        Application.DoEvents();
                                    }
                                }
                                AnimatedGifEncoder.WriteAnimatedGif(outPath, gifFrames, 1000 / gifFps);
                            }
                            finally
                            {
                                foreach (Bitmap b in gifFrames) b.Dispose();
                            }
                        }
                        else if (!wantAvi)
                        {
                            // Primary path: Windows Native Media Foundation H.264 + AAC .MP4 hardware/system encoder
                            NativeMp4Muxer.WriteMp4WithAudio(
                                outPath,
                                _recordWidth,
                                _recordHeight,
                                _recordFps,
                                totalFrames,
                                (frameIndex) =>
                                {
                                    double tSec = (double)frameIndex / _recordFps;
                                    return VideoPostCompositor.RenderCompositeFrameAtTime(
                                        _recordWidth, _recordHeight, tSec, _capturedFrameFiles, _recordFps, _config, _firstFrameCache, _lastFrameCache);
                                },
                                File.Exists(_recordedWavPath) ? _recordedWavPath : null,
                                introSec,
                                outroSec,
                                (curF, maxF) =>
                                {
                                    this.Text = string.Format("🎬 正在合成 H.264 MP4 後製影片… ({0}% - 第 {1}/{2} 影格)", (curF * 100) / maxF, curF, maxF);
                                    Application.DoEvents();
                                });
                        }
                        else
                        {
                            ImageCodecInfo jpgEnc = null;
                            foreach (ImageCodecInfo ci in ImageCodecInfo.GetImageDecoders())
                                if (ci.FormatID == ImageFormat.Jpeg.Guid) { jpgEnc = ci; break; }

                            RiffAviMuxer.WriteAviWithAudio(
                                outPath,
                                _recordWidth,
                                _recordHeight,
                                _recordFps,
                                totalFrames,
                                (frameIndex) =>
                                {
                                    double tSec = (double)frameIndex / _recordFps;
                                    using (Bitmap frameBmp = VideoPostCompositor.RenderCompositeFrameAtTime(
                                        _recordWidth, _recordHeight, tSec, _capturedFrameFiles, _recordFps, _config, _firstFrameCache, _lastFrameCache))
                                    using (MemoryStream ms = new MemoryStream())
                                    using (EncoderParameters ep = new EncoderParameters(1))
                                    {
                                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 88L);
                                        frameBmp.Save(ms, jpgEnc, ep);
                                        return ms.ToArray();
                                    }
                                },
                                File.Exists(_recordedWavPath) ? _recordedWavPath : null,
                                introSec,
                                outroSec,
                                (curF, maxF) =>
                                {
                                    this.Text = string.Format("🎬 正在合成後製影片… ({0}% - 第 {1}/{2} 影格)", (curF * 100) / maxF, curF, maxF);
                                    Application.DoEvents();
                                });
                        }

                        ExportedVideoPath = outPath;
                        this.DialogResult = DialogResult.OK;
                        this.Close();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "合成影片失敗：" + ex.Message, "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    finally
                    {
                        this.Cursor = old;
                    }
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _captureTimer.Stop();
            _previewPlayTimer.Stop();
            if (_floatingBar != null) { try { _floatingBar.Close(); } catch { } }
            if (_firstFrameCache != null) _firstFrameCache.Dispose();
            if (_lastFrameCache != null) _lastFrameCache.Dispose();
            if (_currentPreviewBmp != null) _currentPreviewBmp.Dispose();
            base.OnFormClosed(e);
        }
    }
}
