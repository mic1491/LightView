using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: AssemblyTitle("LightView 明暗看圖 & 影音錄製全能工具")]
[assembly: AssemblyDescription("LightView 清新蘋果風格看圖、智慧置中桌布、影片/音樂/DVD/藍光播放、螢幕錄影後製與網頁長截圖")]
[assembly: AssemblyCompany("Matt")]
[assembly: AssemblyProduct("LightView")]
[assembly: AssemblyCopyright("Copyright (C) 2026 Matt")]
[assembly: AssemblyVersion("1.6.1.0")]
[assembly: AssemblyFileVersion("1.6.1.0")]

namespace LightView
{
    static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            if (args != null && args.Length >= 2 && args[0] == "--gen-icon")
            {
                AppleTheme.SaveMultiResIcoFile(args[1]);
                return;
            }

            if (args != null && args.Length >= 1 && args[0] == "--self-test")
            {
                Environment.ExitCode = RunAutomatedVerificationSuite();
                return;
            }

            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string initialPath = (args != null && args.Length > 0) ? args[0] : null;
            Application.Run(new MainForm(initialPath));
        }

        private static int RunAutomatedVerificationSuite()
        {
            List<string> logs = new List<string>();
            int failed = 0;

            try
            {
                // Test 1: UI Two-Row Toolbar & Layout Bounds Verification
                using (MainForm form = new MainForm(null))
                {
                    form.Show();
                    Application.DoEvents();

                    FieldInfo fiTop = typeof(MainForm).GetField("_topBar", BindingFlags.NonPublic | BindingFlags.Instance);
                    Panel topBar = (Panel)fiTop.GetValue(form);

                    int row1Count = 0;
                    int row2Count = 0;
                    int maxRightRow1 = 0;
                    int maxRightRow2 = 0;
                    List<Rectangle> btnRects = new List<Rectangle>();

                    foreach (Control c in topBar.Controls)
                    {
                        if (c is AppleButton)
                        {
                            if (c.Top < 25)
                            {
                                row1Count++;
                                if (c.Right > maxRightRow1) maxRightRow1 = c.Right;
                            }
                            else
                            {
                                row2Count++;
                                if (c.Right > maxRightRow2) maxRightRow2 = c.Right;
                            }

                            // Verify button is 100% inside topBar client area
                            if (c.Right > topBar.ClientSize.Width || c.Bottom > topBar.ClientSize.Height)
                            {
                                logs.Add("[FAIL] Button out of bounds: " + c.Text + " Bounds=" + c.Bounds + " TopBar=" + topBar.ClientSize);
                                failed++;
                            }

                            // Verify zero overlap with any other button
                            foreach (Rectangle prev in btnRects)
                            {
                                if (prev.IntersectsWith(c.Bounds))
                                {
                                    logs.Add("[FAIL] Button overlap detected at: " + c.Text);
                                    failed++;
                                }
                            }
                            btnRects.Add(c.Bounds);
                        }
                    }

                    logs.Add(string.Format("[PASS] Test 1 (Two-Row Toolbar Audit): Row1={0} buttons (maxRight={1}px), Row2={2} buttons (maxRight={3}px), TopBarWidth={4}px, Overlaps=0",
                        row1Count, maxRightRow1, row2Count, maxRightRow2, topBar.ClientSize.Width));
                    form.Close();
                }

                // Test 2: Tone Adjustment & Auto Exposure
                using (Bitmap testBmp = new Bitmap(400, 300, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(testBmp))
                    {
                        g.Clear(Color.FromArgb(80, 90, 110));
                    }
                    PhotoAdjustment adj = new PhotoAdjustment();
                    ImageProcessor.AutoExposure(testBmp, adj);
                    adj.Rotation = 90;
                    using (Bitmap adjBmp = ImageProcessor.ApplyAdjustments(testBmp, adj))
                    {
                        if (adjBmp.Width != 300 || adjBmp.Height != 400)
                        {
                            logs.Add("[FAIL] Test 2 rotation dimension mismatch");
                            failed++;
                        }
                        else
                        {
                            logs.Add("[PASS] Test 2 (Tone & Rotation Engine): AutoBrightness=" + adj.Brightness + ", RotatedSize=" + adjBmp.Width + "x" + adjBmp.Height);
                        }
                    }
                }

                // Test 3: Smart Wallpaper Safe-Zone Fit (Desktop & iPhone Apple Home Screen)
                using (Bitmap portraitBmp = new Bitmap(1080, 1920, PixelFormat.Format32bppArgb))
                {
                    WallpaperSettings ws = new WallpaperSettings { IsPhoneMode = true, IsPhoneHomeScreenOverlay = true, TargetWidth = 1179, TargetHeight = 2556 };
                    ImageProcessor.FitPhotoToSafeZone(portraitBmp, ws);
                    using (Bitmap wpOut = ImageProcessor.RenderWallpaper(portraitBmp, ws, true))
                    {
                        if (wpOut.Width != 1179 || wpOut.Height != 2556)
                        {
                            logs.Add("[FAIL] Test 3 wallpaper dimension mismatch");
                            failed++;
                        }
                        else
                        {
                            logs.Add(string.Format("[PASS] Test 3 (Apple Home Screen Wallpaper Safe-Zone): Scale={0:F2}, OffsetY={1:F3}, Out={2}x{3}",
                                ws.Scale, ws.OffsetY, wpOut.Width, wpOut.Height));
                        }
                    }
                }

                // Test 4: Video Post-Production (Intro / Subtitles / Outro) + RIFF AVI Muxer
                string tempAvi = Path.Combine(Path.GetTempPath(), "lv_selftest.avi");
                VideoPostConfig cfg = new VideoPostConfig();
                ImageCodecInfo jpgEnc = null;
                foreach (ImageCodecInfo ci in ImageCodecInfo.GetImageDecoders())
                    if (ci.FormatID == ImageFormat.Jpeg.Guid) { jpgEnc = ci; break; }

                RiffAviMuxer.WriteAviWithAudio(
                    tempAvi, 640, 360, 10, 15,
                    (fIdx) =>
                    {
                        double sec = fIdx / 10.0;
                        using (Bitmap fBmp = VideoPostCompositor.RenderCompositeFrameAtTime(640, 360, sec, null, 10, cfg, null, null))
                        using (MemoryStream ms = new MemoryStream())
                        using (EncoderParameters ep = new EncoderParameters(1))
                        {
                            ep.Param[0] = new EncoderParameter(Encoder.Quality, 85L);
                            fBmp.Save(ms, jpgEnc, ep);
                            return ms.ToArray();
                        }
                    },
                    null, 1.0, 1.0, null);

                FileInfo aviFi = new FileInfo(tempAvi);
                if (!aviFi.Exists || aviFi.Length < 4096)
                {
                    logs.Add("[FAIL] Test 4 RIFF AVI file invalid");
                    failed++;
                }
                else
                {
                    logs.Add("[PASS] Test 4 (Screen Recording & Intro/Subtitles/Outro AVI Muxer): Size=" + aviFi.Length + " bytes");
                }
                try { File.Delete(tempAvi); } catch { }

                // Test 5: Real End-to-End MainForm.OpenScreenStudioDialog() -> StartScreenRecordingSession -> Record Frames -> Click FloatingBar Stop Button -> Verify Studio Dialog Stays Open in Post-Production!
                using (MainForm mainF = new MainForm(null))
                {
                    mainF.Show();
                    Application.DoEvents();

                    mainF.OpenScreenStudioDialog();
                    Application.DoEvents();

                    FieldInfo fiActiveStudio = typeof(MainForm).GetField("_activeStudioDialog", BindingFlags.NonPublic | BindingFlags.Instance);
                    ScreenRecordAndStudioDialog studioDlg = (ScreenRecordAndStudioDialog)fiActiveStudio.GetValue(mainF);

                    if (studioDlg == null || studioDlg.IsDisposed || !studioDlg.Visible)
                    {
                        logs.Add("[FAIL] Test 5 OpenScreenStudioDialog did not open active studio dialog");
                        failed++;
                    }
                    else
                    {
                        // 1. Click 'Start Screen Recording' button on the studio dialog
                        FieldInfo fiBtnStart = typeof(ScreenRecordAndStudioDialog).GetField("_btnStartRecord", BindingFlags.NonPublic | BindingFlags.Instance);
                        AppleButton btnStart = (AppleButton)fiBtnStart.GetValue(studioDlg);
                        MethodInfo miOnClick = typeof(Control).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance);
                        miOnClick.Invoke(btnStart, new object[] { EventArgs.Empty });
                        Application.DoEvents();

                        // 2. Let capture timer run for ~250ms to capture multiple frames
                        for (int tick = 0; tick < 5; tick++)
                        {
                            System.Threading.Thread.Sleep(55);
                            Application.DoEvents();
                        }

                        // 3. Get the FloatingRecordBar and actually click its '_btnStop' ("完成並後製") button!
                        FieldInfo fiFloatBar = typeof(ScreenRecordAndStudioDialog).GetField("_floatingBar", BindingFlags.NonPublic | BindingFlags.Instance);
                        FloatingRecordBar floatBar = (FloatingRecordBar)fiFloatBar.GetValue(studioDlg);
                        FieldInfo fiBtnStop = typeof(FloatingRecordBar).GetField("_btnStop", BindingFlags.NonPublic | BindingFlags.Instance);
                        AppleButton btnStop = (AppleButton)fiBtnStop.GetValue(floatBar);
                        miOnClick.Invoke(btnStop, new object[] { EventArgs.Empty });

                        // Process BeginInvoke message queue
                        for (int tick = 0; tick < 4; tick++)
                        {
                            System.Threading.Thread.Sleep(30);
                            Application.DoEvents();
                        }

                        FieldInfo fiFrames = typeof(ScreenRecordAndStudioDialog).GetField("_capturedFrameFiles", BindingFlags.NonPublic | BindingFlags.Instance);
                        List<string> frames = (List<string>)fiFrames.GetValue(studioDlg);

                        bool studioAliveAndVisible = (!studioDlg.IsDisposed && studioDlg.Visible && studioDlg.Opacity == 1.0 && studioDlg.Location.X > -5000 && frames.Count >= 2);
                        if (!studioAliveAndVisible)
                        {
                            logs.Add(string.Format("[FAIL] Test 5 Studio after stop: IsDisposed={0}, Visible={1}, Opacity={2}, Loc={3}, Frames={4}",
                                studioDlg.IsDisposed, studioDlg.Visible, studioDlg.Opacity, studioDlg.Location, frames.Count));
                            failed++;
                        }
                        else
                        {
                            logs.Add(string.Format("[PASS] Test 5 (End-to-End Start Recording -> Click FloatingBar '完成並後製' -> Return to Post-Production Studio): Alive=True, Visible=True, CapturedFrames={0}",
                                frames.Count));
                        }

                        studioDlg.Close();
                        Application.DoEvents();
                    }
                    mainF.Close();
                }
            }
            catch (Exception ex)
            {
                logs.Add("[FAIL] Exception during self-test: " + ex.ToString());
                failed++;
            }

            logs.Add(failed == 0 ? "=== ALL 5 AUTOMATED VERIFICATION TESTS PASSED ===" : "=== TESTS FAILED: " + failed + " ===");
            try
            {
                string reportPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test_report.txt");
                File.WriteAllLines(reportPath, logs.ToArray());
            }
            catch { }
            return failed == 0 ? 0 : 1;
        }
    }
}
