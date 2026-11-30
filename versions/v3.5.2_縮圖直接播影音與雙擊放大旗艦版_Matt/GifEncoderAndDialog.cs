using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace LightView
{
    // Pure C# Zero-Dependency Animated GIF89a Encoder (leverages GDI+ per-frame Gif octree quantizer & LZW bitstream + NETSCAPE2.0 infinite loop extension!)
    public static class AnimatedGifEncoder
    {
        public static void WriteAnimatedGif(string outGifPath, List<Bitmap> frames, int delayMsPerFrame)
        {
            if (frames == null || frames.Count == 0)
                throw new ArgumentException("At least one frame is required.");

            int width = frames[0].Width;
            int height = frames[0].Height;
            ushort delayCentisec = (ushort)Math.Max(2, Math.Round(delayMsPerFrame / 10.0));

            using (FileStream fs = new FileStream(outGifPath, FileMode.Create, FileAccess.Write))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                for (int i = 0; i < frames.Count; i++)
                {
                    byte[] singleGif;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        frames[i].Save(ms, ImageFormat.Gif);
                        singleGif = ms.ToArray();
                    }

                    // Parse GDI+ single-frame GIF header:
                    // [0..5] "GIF89a"
                    // [6..12] Logical Screen Descriptor (7 bytes): packed byte at [10] has GCT flag (bit 7) and GCT size (bits 0..2)
                    bool hasGct = (singleGif[10] & 0x80) != 0;
                    int gctColorCount = hasGct ? (1 << ((singleGif[10] & 0x07) + 1)) : 0;
                    int gctBytes = gctColorCount * 3;
                    int posAfterGct = 13 + gctBytes;

                    if (i == 0)
                    {
                        // Write GIF89a Header + Logical Screen Descriptor (without global color table so each frame keeps its own exact local 256-color palette!)
                        bw.Write(Encoding.ASCII.GetBytes("GIF89a"));
                        bw.Write((ushort)width);
                        bw.Write((ushort)height);
                        bw.Write((byte)0x70); // No Global Color Table, 8-bit color resolution
                        bw.Write((byte)0x00); // Background color index
                        bw.Write((byte)0x00); // Pixel aspect ratio

                        // Write NETSCAPE2.0 Application Extension for Infinite Looping!
                        bw.Write(new byte[]
                        {
                            0x21, 0xFF, 0x0B,
                            (byte)'N', (byte)'E', (byte)'T', (byte)'S', (byte)'C', (byte)'A', (byte)'P', (byte)'E',
                            (byte)'2', (byte)'.', (byte)'0',
                            0x03, 0x01,
                            0x00, 0x00, // Loop count = 0 (infinite)
                            0x00
                        });
                    }

                    // Write Graphic Control Extension (frame delay + disposal method)
                    bw.Write((byte)0x21); // Extension Introducer
                    bw.Write((byte)0xF9); // Graphic Control Label
                    bw.Write((byte)0x04); // Block Size
                    bw.Write((byte)0x04); // Disposal = Do not dispose (smooth playback)
                    bw.Write(delayCentisec);
                    bw.Write((byte)0x00); // Transparent color index
                    bw.Write((byte)0x00); // Block Terminator

                    // Locate the Image Descriptor (0x2C) inside GDI+'s single-frame GIF
                    int imgDescPos = FindImageDescriptor(singleGif, posAfterGct);
                    if (imgDescPos < 0) continue;

                    // Copy 10-byte Image Descriptor, injecting the frame's Global Color Table as its Local Color Table!
                    byte[] imgDesc = new byte[10];
                    Buffer.BlockCopy(singleGif, imgDescPos, imgDesc, 0, 10);
                    if (hasGct && (imgDesc[9] & 0x80) == 0)
                    {
                        // Set Local Color Table flag (0x80) + table size bits from original GCT
                        imgDesc[9] = (byte)((imgDesc[9] & 0x78) | 0x80 | (singleGif[10] & 0x07));
                        bw.Write(imgDesc);
                        bw.Write(singleGif, 13, gctBytes);
                    }
                    else
                    {
                        bw.Write(imgDesc);
                    }

                    // Copy LZW Minimum Code Size + all Data Sub-Blocks until 0x00 terminator
                    int dataPos = imgDescPos + 10;
                    if (dataPos < singleGif.Length)
                    {
                        bw.Write(singleGif[dataPos++]); // LZW Min Code Size
                        while (dataPos < singleGif.Length)
                        {
                            byte blockLen = singleGif[dataPos++];
                            bw.Write(blockLen);
                            if (blockLen == 0) break;
                            int avail = Math.Min(blockLen, singleGif.Length - dataPos);
                            bw.Write(singleGif, dataPos, avail);
                            dataPos += avail;
                        }
                    }
                }

                // GIF Trailer (0x3B)
                bw.Write((byte)0x3B);
            }
        }

        private static int FindImageDescriptor(byte[] gif, int startPos)
        {
            int pos = startPos;
            while (pos < gif.Length)
            {
                byte b = gif[pos];
                if (b == 0x2C) return pos;
                if (b == 0x3B) return -1;
                if (b == 0x21 && pos + 2 < gif.Length)
                {
                    // Skip extension block
                    pos += 2;
                    while (pos < gif.Length)
                    {
                        byte subLen = gif[pos++];
                        if (subLen == 0) break;
                        pos += subLen;
                    }
                }
                else
                {
                    pos++;
                }
            }
            return -1;
        }
    }

    // Photo-to-GIF Maker Studio Dialog
    public class GifMakerDialog : Form
    {
        private List<PhotoItem> _photos;
        private NumericUpDown _numWidth;
        private NumericUpDown _numDelayMs;
        public string SavedGifPath { get; private set; }

        public GifMakerDialog(List<PhotoItem> photos)
        {
            _photos = new List<PhotoItem>();
            foreach (PhotoItem p in photos) if (!p.IsMedia) _photos.Add(p);
            InitializeComponent();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
        }

        private void InitializeComponent()
        {
            this.Text = "🎞️ 動態 GIF 製作器 — LightView";
            this.Size = new Size(490, 290);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.25f);

            int y = 20;
            this.Controls.Add(new Label
            {
                Text = string.Format("🎞️ 將 {0} 張照片合成循環播放的動態 GIF", _photos.Count),
                Font = new Font("Microsoft JhengHei UI", 11.5f, FontStyle.Bold),
                Location = new Point(22, y),
                Size = new Size(430, 26)
            });
            y += 38;

            this.Controls.Add(new Label { Text = "GIF 輸出寬度 (px)：", Location = new Point(22, y + 4), Size = new Size(134, 22) });
            _numWidth = new NumericUpDown { Location = new Point(160, y + 1), Size = new Size(88, 26), Minimum = 200, Maximum = 1280, Increment = 40, Value = 640 };
            this.Controls.Add(_numWidth);
            y += 40;

            this.Controls.Add(new Label { Text = "每張切換間隔 (毫秒)：", Location = new Point(22, y + 4), Size = new Size(134, 22) });
            _numDelayMs = new NumericUpDown { Location = new Point(160, y + 1), Size = new Size(88, 26), Minimum = 80, Maximum = 5000, Increment = 100, Value = 600 };
            this.Controls.Add(new Label { Text = "(1000 毫秒 = 1 秒)", Location = new Point(256, y + 4), Size = new Size(150, 22), ForeColor = AppleTheme.TextSecondary });
            this.Controls.Add(_numDelayMs);
            y += 54;

            AppleButton btnMake = new AppleButton
            {
                Text = "✨ 立即合成並儲存動態 .GIF",
                Location = new Point(22, y),
                Size = new Size(430, 44),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentBlue,
                HoverColor = AppleTheme.AccentBlueHover,
                CornerRadius = 10f,
                Font = new Font("Microsoft JhengHei UI", 10f, FontStyle.Bold)
            };
            btnMake.Click += BtnMake_Click;
            this.Controls.Add(btnMake);
        }

        private void BtnMake_Click(object sender, EventArgs e)
        {
            if (_photos.Count == 0) return;
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "儲存動態 GIF 圖片";
                sfd.FileName = "LightView_動圖_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".gif";
                sfd.Filter = "動態 GIF 圖片 (*.gif)|*.gif";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;

                Cursor old = this.Cursor;
                this.Cursor = Cursors.WaitCursor;
                List<Bitmap> frames = new List<Bitmap>();
                try
                {
                    int targetW = (int)_numWidth.Value;
                    int targetH = 0;

                    foreach (PhotoItem p in _photos)
                    {
                        using (Bitmap raw = ImageProcessor.LoadBitmapUnlocked(p.FilePath))
                        using (Bitmap adj = ImageProcessor.ApplyAdjustments(raw, p.Adjustment))
                        {
                            if (targetH == 0)
                                targetH = Math.Max(120, (int)Math.Round(targetW * ((double)adj.Height / adj.Width)));

                            Bitmap f = new Bitmap(targetW, targetH, PixelFormat.Format24bppRgb);
                            using (Graphics g = Graphics.FromImage(f))
                            {
                                g.Clear(Color.Black);
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                float sc = Math.Min((float)targetW / adj.Width, (float)targetH / adj.Height);
                                float dw = adj.Width * sc, dh = adj.Height * sc;
                                g.DrawImage(adj, (targetW - dw) * 0.5f, (targetH - dh) * 0.5f, dw, dh);
                            }
                            frames.Add(f);
                        }
                    }

                    AnimatedGifEncoder.WriteAnimatedGif(sfd.FileName, frames, (int)_numDelayMs.Value);
                    SavedGifPath = sfd.FileName;
                    this.DialogResult = DialogResult.OK;
                    this.Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "製作 GIF 失敗：" + ex.Message, "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                finally
                {
                    foreach (Bitmap b in frames) b.Dispose();
                    this.Cursor = old;
                }
            }
        }
    }
}
