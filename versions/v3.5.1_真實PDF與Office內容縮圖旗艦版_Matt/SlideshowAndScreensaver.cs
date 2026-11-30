using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LightView
{
    public enum SlideshowEffectMode
    {
        RandomMix = 0,          // 隨機炫酷混搭 (每張自動切換不同轉場)
        MacKenBurnsFade = 1,    // macOS 電影緩慢推鏡 + 柔光溶鏡
        AppleParallaxSlide = 2, // 蘋果視差平滑推入
        ZoomRippleCross = 3,    // 炫彩縮放焦點轉場
        IrisRadialReveal = 4,   // 圓形光圈擴散展開
        CinemaCurtainSplit = 5, // 雙向劇院光簾拉開
        BasicFade = 6,          // 基本柔和淡入淡出 (純淨賞圖·不晃動)
        InstantCut = 7          // 無轉場直接切換 (最俐落)
    }

    public class SlideshowConfig
    {
        public string FolderPath { get; set; }
        public int IntervalSec { get; set; }
        public SlideshowEffectMode EffectMode { get; set; }
        public bool Shuffle { get; set; }
        public bool EnableBokehParticles { get; set; }
        public bool ShowIosClock { get; set; }
        public bool ShowIosWeather { get; set; }
        public string WeatherCity { get; set; }
        public int IdleTimeoutMinutes { get; set; }
        public bool IsQuickSlideshowProfile { get; set; }

        public SlideshowConfig()
        {
            FolderPath = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            IntervalSec = 6;
            EffectMode = SlideshowEffectMode.RandomMix;
            Shuffle = true;
            EnableBokehParticles = true;
            ShowIosClock = true;
            ShowIosWeather = true;
            WeatherCity = ""; // Auto-detect local city if empty
            IdleTimeoutMinutes = 5;
            IsQuickSlideshowProfile = false;
        }

        private static string GetConfigPath(bool quickProfile)
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LightView");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return Path.Combine(dir, quickProfile ? "quick_slideshow.cfg" : "screensaver.cfg");
        }

        public static SlideshowConfig CreateCleanQuickDefaults()
        {
            return new SlideshowConfig
            {
                IntervalSec = 4,
                EffectMode = SlideshowEffectMode.BasicFade,
                Shuffle = false,
                EnableBokehParticles = false,
                ShowIosClock = false,
                ShowIosWeather = false,
                WeatherCity = "",
                IdleTimeoutMinutes = 5,
                IsQuickSlideshowProfile = true
            };
        }

        public static SlideshowConfig Load()
        {
            return LoadFromPath(GetConfigPath(false), new SlideshowConfig());
        }

        public static SlideshowConfig LoadQuickSlideshow()
        {
            SlideshowConfig cfg = LoadFromPath(GetConfigPath(true), CreateCleanQuickDefaults());
            cfg.IsQuickSlideshowProfile = true;
            return cfg;
        }

        private static SlideshowConfig LoadFromPath(string path, SlideshowConfig cfg)
        {
            try
            {
                if (!File.Exists(path)) return cfg;
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "FolderPath") cfg.FolderPath = v;
                    else if (k == "IntervalSec") { int n; if (int.TryParse(v, out n)) cfg.IntervalSec = Math.Max(1, Math.Min(60, n)); }
                    else if (k == "EffectMode") { int n; if (int.TryParse(v, out n)) cfg.EffectMode = (SlideshowEffectMode)Math.Max(0, Math.Min(7, n)); }
                    else if (k == "Shuffle") cfg.Shuffle = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));
                    else if (k == "Bokeh") cfg.EnableBokehParticles = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));
                    else if (k == "ShowClock") cfg.ShowIosClock = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));
                    else if (k == "ShowWeather") cfg.ShowIosWeather = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));
                    else if (k == "WeatherCity") cfg.WeatherCity = v;
                    else if (k == "IdleMinutes") { int n; if (int.TryParse(v, out n)) cfg.IdleTimeoutMinutes = Math.Max(1, Math.Min(120, n)); }
                }
            }
            catch { }
            return cfg;
        }

        public void Save()
        {
            SaveToPath(GetConfigPath(IsQuickSlideshowProfile));
        }

        private void SaveToPath(string path)
        {
            try
            {
                string[] lines = new string[]
                {
                    "FolderPath=" + (FolderPath ?? ""),
                    "IntervalSec=" + IntervalSec,
                    "EffectMode=" + (int)EffectMode,
                    "Shuffle=" + (Shuffle ? "1" : "0"),
                    "Bokeh=" + (EnableBokehParticles ? "1" : "0"),
                    "ShowClock=" + (ShowIosClock ? "1" : "0"),
                    "ShowWeather=" + (ShowIosWeather ? "1" : "0"),
                    "WeatherCity=" + (WeatherCity ?? ""),
                    "IdleMinutes=" + IdleTimeoutMinutes
                };
                File.WriteAllLines(path, lines, Encoding.UTF8);
            }
            catch { }
        }
    }

    // Zero-API-Key Live Local Weather Fetcher (wttr.in JSON -> graceful fallback)
    public class IosWeatherInfo
    {
        public string City { get; set; }
        public string TempC { get; set; }
        public string Condition { get; set; }
        public string IconEmoji { get; set; }
        public bool IsLoaded { get; set; }

        public string DisplayLine
        {
            get
            {
                if (!IsLoaded) return "";
                string cityPart = string.IsNullOrEmpty(City) ? "" : (City + "  ");
                return string.Format("{0}  {1}{2}°C · {3}", IconEmoji, cityPart, TempC, Condition);
            }
        }

        public static void FetchAsync(string cityQuery, Action<IosWeatherInfo> onCompleted)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                IosWeatherInfo info = FetchSync(cityQuery);
                if (onCompleted != null) onCompleted(info);
            });
        }

        public static IosWeatherInfo FetchSync(string cityQuery)
        {
            IosWeatherInfo result = new IosWeatherInfo { IconEmoji = "⛅", TempC = "--", Condition = "", City = cityQuery ?? "", IsLoaded = false };
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                string encodedCity = string.IsNullOrWhiteSpace(cityQuery) ? "" : Uri.EscapeDataString(cityQuery.Trim());
                string url = "https://wttr.in/" + encodedCity + "?format=%l|%t|%C&lang=zh-tw";

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Timeout = 4500;
                req.ReadWriteTimeout = 4500;
                req.UserAgent = "curl/7.88.1";

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string body = sr.ReadToEnd().Trim();
                    string[] parts = body.Split('|');
                    if (parts.Length >= 3)
                    {
                        string loc = parts[0].Trim();
                        if (loc.Contains(",")) loc = loc.Split(',')[0].Trim();
                        string tempRaw = parts[1].Trim().Replace("°C", "").Replace("+", "").Trim();
                        string cond = parts[2].Trim();

                        result.City = string.IsNullOrWhiteSpace(cityQuery) ? loc : cityQuery.Trim();
                        result.TempC = tempRaw;
                        result.Condition = cond;
                        result.IconEmoji = MapWeatherEmoji(cond);
                        result.IsLoaded = !string.IsNullOrEmpty(tempRaw) && tempRaw.Length <= 5;
                    }
                }
            }
            catch
            {
                // Offline or blocked network: keep IsLoaded = false so UI stays sleek without ugly errors
            }
            return result;
        }

        private static string MapWeatherEmoji(string cond)
        {
            if (string.IsNullOrEmpty(cond)) return "🌤️";
            string s = cond.ToLowerInvariant();
            if (s.Contains("雷") || s.Contains("thunder")) return "⛈️";
            if (s.Contains("雪") || s.Contains("snow")) return "❄️";
            if (s.Contains("雨") || s.Contains("rain") || s.Contains("shower") || s.Contains("drizzle")) return "🌧️";
            if (s.Contains("霧") || s.Contains("mist") || s.Contains("fog")) return "🌫️";
            if (s.Contains("陰") || s.Contains("overcast")) return "☁️";
            if (s.Contains("多雲") || s.Contains("partly") || s.Contains("cloud")) return "⛅";
            if (s.Contains("晴") || s.Contains("clear") || s.Contains("sun")) return "☀️";
            return "🌤️";
        }
    }

    // Registers LightView directly as the active Windows Desktop Screensaver (.scr) with zero UAC elevation required!
    public static class WindowsScreensaverInstaller
    {
        public static string InstallAndActivate(SlideshowConfig config, out string errorMsg)
        {
            errorMsg = null;
            try
            {
                config.Save();

                string targetDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LightView");
                if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);

                string scrPath = Path.Combine(targetDir, "LightViewScreensaver.scr");
                string selfExe = Application.ExecutablePath;

                // Copy current standalone LightView executable as a genuine Windows .scr screensaver binary
                File.Copy(selfExe, scrPath, true);

                using (RegistryKey deskKey = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
                {
                    if (deskKey == null)
                    {
                        errorMsg = "無法存取 Windows 桌面註冊表設定。";
                        return null;
                    }
                    deskKey.SetValue("SCRNSAVE.EXE", scrPath, RegistryValueKind.String);
                    deskKey.SetValue("ScreenSaveActive", "1", RegistryValueKind.String);
                    deskKey.SetValue("ScreenSaveTimeOut", (config.IdleTimeoutMinutes * 60).ToString(), RegistryValueKind.String);
                    deskKey.SetValue("ScreenSaverIsSecure", "0", RegistryValueKind.String);
                }

                return scrPath;
            }
            catch (Exception ex)
            {
                errorMsg = ex.Message;
                return null;
            }
        }
    }

    // Full-Screen 60fps macOS Cinematic Slideshow & Windows Screensaver Player with iOS Lock-Screen Clock + Live Weather!
    public class SlideshowPlayerForm : Form
    {
        private class BokehParticle
        {
            public float X, Y, Radius, SpeedX, SpeedY, Alpha, Phase;
        }

        private List<string> _photoPaths = new List<string>();
        private SlideshowConfig _config;
        private bool _isScreensaverMode;
        private int _currentIndex = 0;

        // Prepared full-canvas composited frames (blurred glass backdrop + crisp centered photo) for silky-smooth 60fps animation
        private Bitmap _prevSlideBmp;
        private Bitmap _currSlideBmp;
        private string _currCaption = "";
        private SlideshowEffectMode _activeTransition = SlideshowEffectMode.MacKenBurnsFade;

        // Animation timing
        private System.Windows.Forms.Timer _animTimer;
        private DateTime _slideStartUtc;
        private double _transitionDurationSec = 1.35;
        private bool _isPaused = false;
        private double _pausedAtElapsedSec = 0;
        private Random _rng = new Random();
        private float _kbStartScale = 1.0f, _kbEndScale = 1.07f;
        private float _kbStartPanX = 0f, _kbEndPanX = 0f;
        private float _kbStartPanY = 0f, _kbEndPanY = 0f;

        // Ambient bokeh particles
        private List<BokehParticle> _particles = new List<BokehParticle>();

        // Live iOS Weather & Screensaver exit guard
        private IosWeatherInfo _weatherInfo;
        private Point _initialMousePos;
        private DateTime _launchedUtc;
        private bool _mousePosInitialized = false;

        public SlideshowPlayerForm(List<string> photoPaths, SlideshowConfig config, bool isScreensaverMode)
            : this(photoPaths, config, isScreensaverMode, null)
        {
        }

        public SlideshowPlayerForm(List<string> photoPaths, SlideshowConfig config, bool isScreensaverMode, string startPhotoPath)
        {
            _config = config ?? SlideshowConfig.Load();
            _isScreensaverMode = isScreensaverMode;

            if (photoPaths != null && photoPaths.Count > 0)
            {
                _photoPaths.AddRange(photoPaths);
            }
            else if (!string.IsNullOrEmpty(_config.FolderPath) && Directory.Exists(_config.FolderPath))
            {
                LoadPhotosFromFolder(_config.FolderPath);
            }

            // If user chose "Start From Current Photo":
            // - In sequential mode: rotate the list so startPhotoPath is index 0 and subsequent photos follow in exact album order!
            // - In shuffle mode: pin startPhotoPath as index 0 and shuffle all remaining photos from index 1..N-1!
            int startIdx = -1;
            if (!string.IsNullOrEmpty(startPhotoPath) && _photoPaths.Count > 0)
            {
                for (int i = 0; i < _photoPaths.Count; i++)
                {
                    if (string.Equals(_photoPaths[i], startPhotoPath, StringComparison.OrdinalIgnoreCase))
                    {
                        startIdx = i;
                        break;
                    }
                }
            }

            if (startIdx >= 0)
            {
                if (_config.Shuffle)
                {
                    string firstPhoto = _photoPaths[startIdx];
                    _photoPaths.RemoveAt(startIdx);
                    for (int i = _photoPaths.Count - 1; i > 0; i--)
                    {
                        int j = _rng.Next(i + 1);
                        string tmp = _photoPaths[i];
                        _photoPaths[i] = _photoPaths[j];
                        _photoPaths[j] = tmp;
                    }
                    _photoPaths.Insert(0, firstPhoto);
                }
                else if (startIdx > 0)
                {
                    List<string> rotated = new List<string>(_photoPaths.Count);
                    for (int i = startIdx; i < _photoPaths.Count; i++) rotated.Add(_photoPaths[i]);
                    for (int i = 0; i < startIdx; i++) rotated.Add(_photoPaths[i]);
                    _photoPaths = rotated;
                }
            }
            else if (_config.Shuffle && _photoPaths.Count > 1)
            {
                for (int i = _photoPaths.Count - 1; i > 0; i--)
                {
                    int j = _rng.Next(i + 1);
                    string tmp = _photoPaths[i];
                    _photoPaths[i] = _photoPaths[j];
                    _photoPaths[j] = tmp;
                }
            }

            this.FormBorderStyle = FormBorderStyle.None;
            this.WindowState = FormWindowState.Maximized;
            this.TopMost = true;
            this.BackColor = Color.Black;
            this.DoubleBuffered = true;
            this.KeyPreview = true;
            this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

            if (_isScreensaverMode)
            {
                Cursor.Hide();
            }

            InitBokehParticles();

            this.KeyDown += SlideshowPlayerForm_KeyDown;
            this.MouseMove += SlideshowPlayerForm_MouseMove;
            this.MouseDown += SlideshowPlayerForm_MouseDown;

            _launchedUtc = DateTime.UtcNow;

            if (_config.ShowIosWeather)
            {
                IosWeatherInfo.FetchAsync(_config.WeatherCity, (wInfo) =>
                {
                    _weatherInfo = wInfo;
                    if (!this.IsDisposed && this.IsHandleCreated)
                    {
                        try { this.BeginInvoke((Action)(() => this.Invalidate())); } catch { }
                    }
                });
            }

            _animTimer = new System.Windows.Forms.Timer { Interval = 16 }; // ~60 FPS
            _animTimer.Tick += AnimTimer_Tick;
        }

        private void LoadPhotosFromFolder(string dir)
        {
            try
            {
                string[] files = Directory.GetFiles(dir);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (string f in files)
                {
                    if (ImageProcessor.IsSupportedImageFile(f))
                        _photoPaths.Add(f);
                }
            }
            catch { }
        }

        private void InitBokehParticles()
        {
            Rectangle bounds = Screen.PrimaryScreen.Bounds;
            for (int i = 0; i < 24; i++)
            {
                _particles.Add(new BokehParticle
                {
                    X = (float)_rng.NextDouble() * bounds.Width,
                    Y = (float)_rng.NextDouble() * bounds.Height,
                    Radius = 10f + (float)_rng.NextDouble() * 34f,
                    SpeedX = ((float)_rng.NextDouble() - 0.5f) * 0.45f,
                    SpeedY = -0.18f - (float)_rng.NextDouble() * 0.45f,
                    Alpha = 14f + (float)_rng.NextDouble() * 26f,
                    Phase = (float)(_rng.NextDouble() * Math.PI * 2.0)
                });
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _initialMousePos = Cursor.Position;
            _mousePosInitialized = true;

            if (_photoPaths.Count > 0)
            {
                LoadSlideAt(0, false);
            }
            else
            {
                _slideStartUtc = DateTime.UtcNow;
            }
            _animTimer.Start();
        }

        private void LoadSlideAt(int index, bool withTransition)
        {
            if (_photoPaths.Count == 0) return;
            _currentIndex = (index + _photoPaths.Count) % _photoPaths.Count;

            if (_prevSlideBmp != null) { _prevSlideBmp.Dispose(); _prevSlideBmp = null; }
            if (withTransition && _currSlideBmp != null)
            {
                _prevSlideBmp = _currSlideBmp;
                _currSlideBmp = null;
            }
            else if (_currSlideBmp != null)
            {
                _currSlideBmp.Dispose();
                _currSlideBmp = null;
            }

            string path = _photoPaths[_currentIndex];
            _currCaption = Path.GetFileNameWithoutExtension(path);
            _currSlideBmp = RenderFullCanvasSlideBitmap(path, Math.Max(800, this.ClientSize.Width), Math.Max(600, this.ClientSize.Height));

            // Pick transition effect & duration
            if (_config.EffectMode == SlideshowEffectMode.RandomMix)
            {
                _activeTransition = (SlideshowEffectMode)(1 + _rng.Next(5));
                _transitionDurationSec = 1.25;
            }
            else if (_config.EffectMode == SlideshowEffectMode.BasicFade)
            {
                _activeTransition = SlideshowEffectMode.BasicFade;
                _transitionDurationSec = 0.55;
            }
            else if (_config.EffectMode == SlideshowEffectMode.InstantCut)
            {
                _activeTransition = SlideshowEffectMode.InstantCut;
                _transitionDurationSec = 0.01;
            }
            else
            {
                _activeTransition = _config.EffectMode;
                _transitionDurationSec = 1.25;
            }

            // Pick subtle Ken Burns cinematic camera motion vector for this slide
            bool zoomIn = (_rng.Next(2) == 0);
            _kbStartScale = zoomIn ? 1.00f : 1.08f;
            _kbEndScale = zoomIn ? 1.08f : 1.00f;
            _kbStartPanX = (float)(_rng.NextDouble() - 0.5) * 0.03f;
            _kbEndPanX = -_kbStartPanX;
            _kbStartPanY = (float)(_rng.NextDouble() - 0.5) * 0.025f;
            _kbEndPanY = -_kbStartPanY;

            _slideStartUtc = DateTime.UtcNow;
            _pausedAtElapsedSec = 0;
        }

        // Composites each photo onto a screen-sized canvas with a dreamy macOS blurred backdrop so portrait phone photos look stunning with zero black bars!
        public static Bitmap RenderFullCanvasSlideBitmap(string filePath, int targetW, int targetH)
        {
            Bitmap canvas = new Bitmap(targetW, targetH, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.FromArgb(14, 18, 28));

                try
                {
                    using (Bitmap raw = ImageProcessor.LoadBitmapUnlocked(filePath))
                    {
                        // 1. Blurred ambient fill backdrop (downscale -> upscale for silky gaussian-like Apple vibrancy)
                        int blurW = Math.Max(24, targetW / 24);
                        int blurH = Math.Max(16, targetH / 24);
                        using (Bitmap tiny = new Bitmap(blurW, blurH, PixelFormat.Format32bppPArgb))
                        {
                            using (Graphics gt = Graphics.FromImage(tiny))
                            {
                                gt.InterpolationMode = InterpolationMode.HighQualityBilinear;
                                float fillSc = Math.Max((float)blurW / raw.Width, (float)blurH / raw.Height);
                                float bw = raw.Width * fillSc;
                                float bh = raw.Height * fillSc;
                                gt.DrawImage(raw, (blurW - bw) * 0.5f, (blurH - bh) * 0.5f, bw, bh);
                            }
                            g.DrawImage(tiny, 0, 0, targetW, targetH);
                        }

                        // Soft dark gradient veil for contrast behind foreground photo & top iOS clock
                        using (LinearGradientBrush veil = new LinearGradientBrush(
                            new Rectangle(0, 0, targetW, targetH),
                            Color.FromArgb(95, 10, 15, 25),
                            Color.FromArgb(55, 10, 15, 25),
                            LinearGradientMode.Vertical))
                        {
                            g.FillRectangle(veil, 0, 0, targetW, targetH);
                        }

                        // 2. Crisp Foreground Photo
                        float aspectDiff = Math.Abs(((float)raw.Width / raw.Height) - ((float)targetW / targetH));
                        if (aspectDiff < 0.25f)
                        {
                            // Landscape photo roughly matching monitor aspect -> full bleed edge-to-edge!
                            float sc = Math.Max((float)targetW / raw.Width, (float)targetH / raw.Height);
                            float dw = raw.Width * sc;
                            float dh = raw.Height * sc;
                            g.DrawImage(raw, (targetW - dw) * 0.5f, (targetH - dh) * 0.5f, dw, dh);
                        }
                        else
                        {
                            // Portrait or ultra-wide photo -> float crisply over blurred glass backdrop with soft shadow!
                            float sc = Math.Min((targetW * 0.92f) / raw.Width, (targetH * 0.90f) / raw.Height);
                            float dw = raw.Width * sc;
                            float dh = raw.Height * sc;
                            float dx = (targetW - dw) * 0.5f;
                            float dy = (targetH - dh) * 0.5f;

                            using (SolidBrush sh = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
                                g.FillRectangle(sh, dx + 6, dy + 10, dw, dh);

                            g.DrawImage(raw, dx, dy, dw, dh);
                        }
                    }
                }
                catch { }
            }
            return canvas;
        }

        private void AnimTimer_Tick(object sender, EventArgs e)
        {
            // Advance bokeh particles smoothly
            if (_config.EnableBokehParticles)
            {
                int w = Math.Max(100, this.ClientSize.Width);
                int h = Math.Max(100, this.ClientSize.Height);
                foreach (BokehParticle p in _particles)
                {
                    p.X += p.SpeedX;
                    p.Y += p.SpeedY;
                    p.Phase += 0.03f;
                    if (p.Y < -p.Radius * 2) { p.Y = h + p.Radius; p.X = (float)_rng.NextDouble() * w; }
                    if (p.X < -p.Radius * 2) p.X = w + p.Radius;
                    if (p.X > w + p.Radius * 2) p.X = -p.Radius;
                }
            }

            if (!_isPaused && _photoPaths.Count > 1)
            {
                double elapsed = (DateTime.UtcNow - _slideStartUtc).TotalSeconds;
                if (elapsed >= _config.IntervalSec)
                {
                    LoadSlideAt(_currentIndex + 1, true);
                }
            }

            this.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

            int w = this.ClientSize.Width;
            int h = this.ClientSize.Height;
            if (w <= 10 || h <= 10) return;

            double elapsed = _isPaused ? _pausedAtElapsedSec : (DateTime.UtcNow - _slideStartUtc).TotalSeconds;
            float slideNorm = (float)Math.Max(0.0, Math.Min(1.0, elapsed / Math.Max(1.0, _config.IntervalSec)));
            float transT = (_prevSlideBmp != null) ? (float)Math.Max(0.0, Math.Min(1.0, elapsed / _transitionDurationSec)) : 1.0f;
            float easeT = EaseInOutCubic(transT);

            // 1. Draw Background / Photo with selected Transition Effect (Static crisp display for BasicFade/InstantCut, Ken Burns for cinematic modes!)
            if (_currSlideBmp != null)
            {
                bool isBasicStatic = (_activeTransition == SlideshowEffectMode.BasicFade || _activeTransition == SlideshowEffectMode.InstantCut);
                if (_prevSlideBmp != null && transT < 1.0f && _activeTransition != SlideshowEffectMode.InstantCut)
                {
                    RenderTransitionFrame(g, w, h, _prevSlideBmp, _currSlideBmp, easeT, slideNorm);
                }
                else if (isBasicStatic)
                {
                    // Clean static photo with zero zoom/pan wobble
                    g.DrawImage(_currSlideBmp, 0, 0, w, h);
                }
                else
                {
                    // Smooth Ken Burns camera motion on current slide
                    DrawKenBurnsBitmap(g, _currSlideBmp, w, h, slideNorm, 1.0f);
                }
            }
            else
            {
                // Dreamy macOS Sonoma Aurora backdrop when folder has 0 photos
                using (LinearGradientBrush aurora = new LinearGradientBrush(
                    new Rectangle(0, 0, w, h),
                    Color.FromArgb(15, 23, 42),
                    Color.FromArgb(30, 58, 138),
                    LinearGradientMode.ForwardDiagonal))
                {
                    g.FillRectangle(aurora, 0, 0, w, h);
                }
            }

            // 2. Ambient Floating Bokeh Light Orbs
            if (_config.EnableBokehParticles)
            {
                foreach (BokehParticle p in _particles)
                {
                    int alpha = (int)Math.Max(6, Math.Min(65, p.Alpha * (0.65f + 0.35f * (float)Math.Sin(p.Phase))));
                    using (SolidBrush orb = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
                    {
                        g.FillEllipse(orb, p.X - p.Radius, p.Y - p.Radius, p.Radius * 2f, p.Radius * 2f);
                    }
                }
            }

            // 3. Subtle Top Scrim so iOS Clock & Weather are ALWAYS effortlessly legible even on bright snowy photos!
            if (_config.ShowIosClock || _config.ShowIosWeather)
            {
                using (LinearGradientBrush topScrim = new LinearGradientBrush(
                    new Rectangle(0, 0, w, Math.Min(h, 300)),
                    Color.FromArgb(115, 0, 0, 0),
                    Color.FromArgb(0, 0, 0, 0),
                    LinearGradientMode.Vertical))
                {
                    g.FillRectangle(topScrim, 0, 0, w, Math.Min(h, 300));
                }

                DrawIosClockAndWeatherOverlay(g, w, h, _config.ShowIosClock, _config.ShowIosWeather, _weatherInfo);
            }

            // 4. Subtle bottom caption & control hint in manual slideshow mode (hidden in pure screensaver mode)
            if (!_isScreensaverMode)
            {
                string status = string.Format("{0}   ({1}/{2}){3}   ·   空白鍵 暫停  |  ← → 切換  |  右鍵 / S 勾選設定(時間/氣象/轉場)  |  Esc 結束",
                    _currCaption, _photoPaths.Count > 0 ? _currentIndex + 1 : 0, _photoPaths.Count, _isPaused ? " [已暫停]" : "");
                using (Font hf = new Font("Microsoft JhengHei UI", 9.0f))
                {
                    SizeF sz = g.MeasureString(status, hf);
                    RectangleF pill = new RectangleF((w - sz.Width - 36f) * 0.5f, h - 46f, sz.Width + 36f, 30f);
                    using (GraphicsPath gp = AppleTheme.CreateRoundedRect(pill, 15f))
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(130, 15, 23, 42)))
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
                    using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    {
                        g.FillPath(bg, gp);
                        g.DrawString(status, hf, tb, pill, sf);
                    }
                }
            }
        }

        private void RenderTransitionFrame(Graphics g, int w, int h, Bitmap prev, Bitmap curr, float t, float currSlideNorm)
        {
            switch (_activeTransition)
            {
                case SlideshowEffectMode.BasicFade:
                    {
                        // Clean static crossfade (no zoom/pan movement)
                        g.DrawImage(prev, 0, 0, w, h);
                        DrawScaledCentered(g, curr, w, h, 1.0f, t);
                        break;
                    }
                case SlideshowEffectMode.InstantCut:
                    {
                        g.DrawImage(curr, 0, 0, w, h);
                        break;
                    }
                case SlideshowEffectMode.AppleParallaxSlide:
                    {
                        // macOS Smooth Parallax Slide (prev moves slowly left at 0.35x speed & dims; curr slides smoothly in from right!)
                        float prevOffset = -w * 0.35f * t;
                        float currOffset = w * (1.0f - t);
                        g.DrawImage(prev, prevOffset, 0, w, h);
                        using (SolidBrush dim = new SolidBrush(Color.FromArgb((int)(120 * t), 0, 0, 0)))
                            g.FillRectangle(dim, 0, 0, w, h);
                        g.DrawImage(curr, currOffset, 0, w, h);
                        break;
                    }
                case SlideshowEffectMode.ZoomRippleCross:
                    {
                        // Cinematic Depth Zoom Push + Crossfade
                        float prevScale = 1.0f + 0.14f * t;
                        DrawScaledCentered(g, prev, w, h, prevScale, 1.0f);
                        float currScale = 1.18f - 0.18f * t;
                        DrawScaledCentered(g, curr, w, h, currScale, t);
                        break;
                    }
                case SlideshowEffectMode.IrisRadialReveal:
                    {
                        // Circular Radial Aperture Expansion Reveal
                        g.DrawImage(prev, 0, 0, w, h);
                        float maxR = (float)Math.Sqrt(w * w + h * h) * 0.55f;
                        float r = Math.Max(2f, maxR * t);
                        GraphicsState st = g.Save();
                        using (GraphicsPath clipCircle = new GraphicsPath())
                        {
                            clipCircle.AddEllipse(w * 0.5f - r, h * 0.5f - r, r * 2f, r * 2f);
                            g.SetClip(clipCircle);
                            DrawKenBurnsBitmap(g, curr, w, h, currSlideNorm, 1.0f);
                        }
                        g.Restore(st);
                        // Glowing iris rim ring
                        using (Pen glowRing = new Pen(Color.FromArgb((int)(160 * (1f - t)), 255, 255, 255), 3f))
                            g.DrawEllipse(glowRing, w * 0.5f - r, h * 0.5f - r, r * 2f, r * 2f);
                        break;
                    }
                case SlideshowEffectMode.CinemaCurtainSplit:
                    {
                        // Dual Cinema Light-Curtain Reveal from center
                        g.DrawImage(prev, 0, 0, w, h);
                        float halfW = (w * 0.5f) * t;
                        RectangleF revealRect = new RectangleF(w * 0.5f - halfW, 0, halfW * 2f, h);
                        GraphicsState st = g.Save();
                        g.SetClip(revealRect);
                        DrawKenBurnsBitmap(g, curr, w, h, currSlideNorm, 1.0f);
                        g.Restore(st);
                        break;
                    }
                default:
                    {
                        // Default: macOS Ken Burns Cinematic Crossfade
                        g.DrawImage(prev, 0, 0, w, h);
                        DrawKenBurnsBitmap(g, curr, w, h, currSlideNorm, t);
                        break;
                    }
            }
        }

        private void DrawKenBurnsBitmap(Graphics g, Bitmap bmp, int w, int h, float normT, float alpha)
        {
            float sc = _kbStartScale + (_kbEndScale - _kbStartScale) * normT;
            float panX = (_kbStartPanX + (_kbEndPanX - _kbStartPanX) * normT) * w;
            float panY = (_kbStartPanY + (_kbEndPanY - _kbStartPanY) * normT) * h;

            float dw = w * sc;
            float dh = h * sc;
            float dx = (w - dw) * 0.5f + panX;
            float dy = (h - dh) * 0.5f + panY;

            if (alpha >= 0.99f)
            {
                g.DrawImage(bmp, dx, dy, dw, dh);
            }
            else
            {
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ColorMatrix cm = new ColorMatrix { Matrix33 = Math.Max(0f, Math.Min(1f, alpha)) };
                    ia.SetColorMatrix(cm);
                    g.DrawImage(bmp, new Rectangle((int)dx, (int)dy, (int)dw, (int)dh), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
                }
            }
        }

        private static void DrawScaledCentered(Graphics g, Bitmap bmp, int w, int h, float scale, float alpha)
        {
            float dw = w * scale;
            float dh = h * scale;
            float dx = (w - dw) * 0.5f;
            float dy = (h - dh) * 0.5f;
            if (alpha >= 0.99f)
            {
                g.DrawImage(bmp, dx, dy, dw, dh);
            }
            else
            {
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ColorMatrix cm = new ColorMatrix { Matrix33 = Math.Max(0f, Math.Min(1f, alpha)) };
                    ia.SetColorMatrix(cm);
                    g.DrawImage(bmp, new Rectangle((int)dx, (int)dy, (int)dw, (int)dh), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
                }
            }
        }

        // Authentic iOS 18 / macOS Sonoma Lock-Screen Style Large Typography Clock + Frosted Weather Pill!
        public static void DrawIosClockAndWeatherOverlay(Graphics g, int w, int h, bool showClock, bool showWeather, IosWeatherInfo weather)
        {
            DateTime now = DateTime.Now;
            float centerX = w * 0.5f;
            float topY = Math.Max(36f, h * 0.065f);

            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near })
            {
                if (showClock)
                {
                    string[] weekNames = new string[] { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };
                    string dateStr = string.Format("{0}月{1}日 {2}", now.Month, now.Day, weekNames[(int)now.DayOfWeek]);
                    string timeStr = now.ToString("HH:mm");

                    float dateSz = Math.Max(15f, h * 0.024f);
                    float timeSz = Math.Max(58f, h * 0.115f);

                    using (Font dateFont = new Font("Microsoft JhengHei UI", dateSz, FontStyle.Bold))
                    using (Font timeFont = new Font("Segoe UI", timeSz, FontStyle.Bold))
                    using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(115, 0, 0, 0)))
                    using (SolidBrush whiteSoft = new SolidBrush(Color.FromArgb(242, 255, 255, 255)))
                    {
                        // Date line (above clock, exactly like iOS Lock Screen)
                        g.DrawString(dateStr, dateFont, shadowBrush, new PointF(centerX + 1.5f, topY + 2f), sf);
                        g.DrawString(dateStr, dateFont, whiteSoft, new PointF(centerX, topY), sf);
                        topY += dateSz * 1.45f;

                        // Oversized crisp iOS Clock
                        g.DrawString(timeStr, timeFont, shadowBrush, new PointF(centerX + 2.5f, topY + 4f), sf);
                        g.DrawString(timeStr, timeFont, whiteSoft, new PointF(centerX, topY), sf);
                        topY += timeSz * 1.32f;
                    }
                }

                if (showWeather)
                {
                    string weatherText = (weather != null && weather.IsLoaded)
                        ? weather.DisplayLine
                        : "⛅  即時天氣載入中…";
                    float wFontSz = Math.Max(11.5f, h * 0.0175f);
                    using (Font wf = new Font("Microsoft JhengHei UI", wFontSz, FontStyle.Bold))
                    {
                        SizeF sz = g.MeasureString(weatherText, wf);
                        float pillW = sz.Width + 34f;
                        float pillH = sz.Height + 14f;
                        RectangleF pill = new RectangleF(centerX - pillW * 0.5f, topY + 6f, pillW, pillH);

                        using (GraphicsPath gp = AppleTheme.CreateRoundedRect(pill, pillH * 0.5f))
                        using (SolidBrush frostedBg = new SolidBrush(Color.FromArgb(118, 255, 255, 255)))
                        using (Pen glassBorder = new Pen(Color.FromArgb(145, 255, 255, 255), 1.3f))
                        using (SolidBrush textShadow = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                        using (SolidBrush textWhite = new SolidBrush(Color.White))
                        using (StringFormat csf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        {
                            g.FillPath(frostedBg, gp);
                            g.DrawPath(glassBorder, gp);
                            g.DrawString(weatherText, wf, textShadow, new RectangleF(pill.X + 1f, pill.Y + 1.5f, pill.Width, pill.Height), csf);
                            g.DrawString(weatherText, wf, textWhite, pill, csf);
                        }
                    }
                }
            }
        }

        private static float EaseInOutCubic(float t)
        {
            return t < 0.5f ? 4f * t * t * t : 1f - (float)Math.Pow(-2f * t + 2f, 3) / 2f;
        }

        private void SlideshowPlayerForm_KeyDown(object sender, KeyEventArgs e)
        {
            if (_isScreensaverMode)
            {
                this.Close();
                return;
            }

            if (e.KeyCode == Keys.Escape)
            {
                this.Close();
            }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Down)
            {
                LoadSlideAt(_currentIndex + 1, true);
            }
            else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Up)
            {
                LoadSlideAt(_currentIndex - 1, true);
            }
            else if (e.KeyCode == Keys.Space)
            {
                _isPaused = !_isPaused;
                if (_isPaused)
                    _pausedAtElapsedSec = (DateTime.UtcNow - _slideStartUtc).TotalSeconds;
                else
                    _slideStartUtc = DateTime.UtcNow.AddSeconds(-_pausedAtElapsedSec);
                this.Invalidate();
            }
            else if (e.KeyCode == Keys.S || e.KeyCode == Keys.O)
            {
                ShowQuickOptionsMenu(new Point(this.ClientSize.Width / 2, this.ClientSize.Height - 70));
            }
        }

        private void ShowQuickOptionsMenu(Point clientPos)
        {
            ContextMenuStrip cms = new ContextMenuStrip
            {
                Renderer = new AppleMenuRenderer(),
                ShowImageMargin = false,
                Font = new Font("Microsoft JhengHei UI", 9.5f),
                BackColor = Color.White
            };

            // 1. Checkable overlays (Clock / Weather / Bokeh)
            ToolStripMenuItem miClock = new ToolStripMenuItem((_config.ShowIosClock ? "☑  " : "☐  ") + "顯示時間與日期")
            {
                Padding = new Padding(8, 5, 14, 5),
                ForeColor = _config.ShowIosClock ? AppleTheme.AccentBlue : AppleTheme.TextPrimary
            };
            miClock.Click += (s, e) =>
            {
                _config.ShowIosClock = !_config.ShowIosClock;
                _config.Save();
                this.Invalidate();
            };

            ToolStripMenuItem miWeather = new ToolStripMenuItem((_config.ShowIosWeather ? "☑  " : "☐  ") + "顯示即時氣象")
            {
                Padding = new Padding(8, 5, 14, 5),
                ForeColor = _config.ShowIosWeather ? AppleTheme.AccentBlue : AppleTheme.TextPrimary
            };
            miWeather.Click += (s, e) =>
            {
                _config.ShowIosWeather = !_config.ShowIosWeather;
                _config.Save();
                if (_config.ShowIosWeather && _weatherInfo == null)
                {
                    IosWeatherInfo.FetchAsync(_config.WeatherCity, (wInfo) =>
                    {
                        _weatherInfo = wInfo;
                        if (!this.IsDisposed && this.IsHandleCreated)
                            try { this.BeginInvoke((Action)(() => this.Invalidate())); } catch { }
                    });
                }
                this.Invalidate();
            };

            ToolStripMenuItem miBokeh = new ToolStripMenuItem((_config.EnableBokehParticles ? "☑  " : "☐  ") + "顯示漂浮散景光點")
            {
                Padding = new Padding(8, 5, 14, 5),
                ForeColor = _config.EnableBokehParticles ? AppleTheme.AccentBlue : AppleTheme.TextPrimary
            };
            miBokeh.Click += (s, e) =>
            {
                _config.EnableBokehParticles = !_config.EnableBokehParticles;
                _config.Save();
                this.Invalidate();
            };

            cms.Items.Add(miClock);
            cms.Items.Add(miWeather);
            cms.Items.Add(miBokeh);
            cms.Items.Add(new ToolStripSeparator());

            // 2. Transition style submenu
            ToolStripMenuItem subTrans = new ToolStripMenuItem("🎞️  轉場效果") { Padding = new Padding(8, 5, 14, 5) };
            KeyValuePair<SlideshowEffectMode, string>[] modes = new KeyValuePair<SlideshowEffectMode, string>[]
            {
                new KeyValuePair<SlideshowEffectMode, string>(SlideshowEffectMode.BasicFade, "基本柔和淡入淡出（預設·純淨）"),
                new KeyValuePair<SlideshowEffectMode, string>(SlideshowEffectMode.InstantCut, "無轉場直接切換（最快最俐落）"),
                new KeyValuePair<SlideshowEffectMode, string>(SlideshowEffectMode.AppleParallaxSlide, "蘋果視差平滑推入"),
                new KeyValuePair<SlideshowEffectMode, string>(SlideshowEffectMode.MacKenBurnsFade, "電影緩慢推鏡 + 溶鏡"),
                new KeyValuePair<SlideshowEffectMode, string>(SlideshowEffectMode.ZoomRippleCross, "景深縮放轉場"),
                new KeyValuePair<SlideshowEffectMode, string>(SlideshowEffectMode.IrisRadialReveal, "圓形光圈展開"),
                new KeyValuePair<SlideshowEffectMode, string>(SlideshowEffectMode.CinemaCurtainSplit, "雙向劇院光簾"),
                new KeyValuePair<SlideshowEffectMode, string>(SlideshowEffectMode.RandomMix, "全部炫酷特效隨機")
            };
            foreach (KeyValuePair<SlideshowEffectMode, string> kv in modes)
            {
                bool active = (_config.EffectMode == kv.Key);
                ToolStripMenuItem item = new ToolStripMenuItem((active ? "●  " : "     ") + kv.Value)
                {
                    Padding = new Padding(8, 4, 14, 4),
                    ForeColor = active ? AppleTheme.AccentBlue : AppleTheme.TextPrimary
                };
                SlideshowEffectMode capMode = kv.Key;
                item.Click += (s, e) =>
                {
                    _config.EffectMode = capMode;
                    _activeTransition = capMode;
                    _config.Save();
                    this.Invalidate();
                };
                subTrans.DropDownItems.Add(item);
            }
            cms.Items.Add(subTrans);

            // 3. Interval submenu
            ToolStripMenuItem subSec = new ToolStripMenuItem(string.Format("⏱️  每張停留秒數（目前 {0} 秒）", _config.IntervalSec)) { Padding = new Padding(8, 5, 14, 5) };
            foreach (int sec in new int[] { 2, 3, 4, 5, 6, 8, 10, 15 })
            {
                bool active = (_config.IntervalSec == sec);
                ToolStripMenuItem item = new ToolStripMenuItem((active ? "●  " : "     ") + sec + " 秒")
                {
                    Padding = new Padding(8, 4, 14, 4),
                    ForeColor = active ? AppleTheme.AccentBlue : AppleTheme.TextPrimary
                };
                int capSec = sec;
                item.Click += (s, e) =>
                {
                    _config.IntervalSec = capSec;
                    _config.Save();
                };
                subSec.DropDownItems.Add(item);
            }
            cms.Items.Add(subSec);

            cms.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem miExit = new ToolStripMenuItem("✕  結束投影片播放 (Esc)")
            {
                Padding = new Padding(8, 5, 14, 5),
                ForeColor = Color.FromArgb(220, 38, 38)
            };
            miExit.Click += (s, e) => this.Close();
            cms.Items.Add(miExit);

            cms.Show(this, clientPos);
        }

        private void SlideshowPlayerForm_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isScreensaverMode || !_mousePosInitialized) return;
            // Ignore tiny jitter in first 800ms after screensaver launches
            if ((DateTime.UtcNow - _launchedUtc).TotalMilliseconds < 800) return;

            Point cur = Cursor.Position;
            if (Math.Abs(cur.X - _initialMousePos.X) > 18 || Math.Abs(cur.Y - _initialMousePos.Y) > 18)
            {
                this.Close();
            }
        }

        private void SlideshowPlayerForm_MouseDown(object sender, MouseEventArgs e)
        {
            if (_isScreensaverMode)
            {
                this.Close();
            }
            else if (e.Button == MouseButtons.Left)
            {
                LoadSlideAt(_currentIndex + 1, true);
            }
            else if (e.Button == MouseButtons.Right)
            {
                ShowQuickOptionsMenu(e.Location);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _animTimer.Stop();
            _animTimer.Dispose();
            if (_isScreensaverMode)
            {
                try { Cursor.Show(); } catch { }
            }
            if (_prevSlideBmp != null) _prevSlideBmp.Dispose();
            if (_currSlideBmp != null) _currSlideBmp.Dispose();
            base.OnFormClosed(e);
        }
    }

    // Fresh Apple Slideshow & Windows Screensaver Configuration Studio
    public class SlideshowAndScreensaverDialog : Form
    {
        private SlideshowConfig _config;
        private List<string> _currentAlbumPhotos;
        private string _currentSelectedPhotoPath;

        private TextBox _txtFolder;
        private ComboBox _cbEffect;
        private NumericUpDown _numInterval;
        private NumericUpDown _numIdleMin;
        private CheckBox _chkShuffle;
        private CheckBox _chkBokeh;
        private CheckBox _chkIosClock;
        private CheckBox _chkIosWeather;
        private TextBox _txtCity;

        public SlideshowAndScreensaverDialog(string currentFolderPath, List<string> currentAlbumPhotos)
            : this(currentFolderPath, currentAlbumPhotos, null)
        {
        }

        public SlideshowAndScreensaverDialog(string currentFolderPath, List<string> currentAlbumPhotos, string currentSelectedPhotoPath)
        {
            _config = SlideshowConfig.Load();
            if (!string.IsNullOrEmpty(currentFolderPath) && Directory.Exists(currentFolderPath))
                _config.FolderPath = currentFolderPath;
            _currentAlbumPhotos = currentAlbumPhotos ?? new List<string>();
            _currentSelectedPhotoPath = currentSelectedPhotoPath;

            InitializeComponent();
            try { this.Icon = AppleTheme.CreateRuntimeAppIcon(); } catch { }
        }

        private void InitializeComponent()
        {
            this.Text = "🎞️ 蘋果動態投影片 & iOS 時間天氣螢幕保護程式設定";
            this.Size = new Size(640, 560);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.BackColor = AppleTheme.BgWindow;
            this.ForeColor = AppleTheme.TextPrimary;
            this.Font = new Font("Microsoft JhengHei UI", 9.25f);

            int y = 18;
            Label lblTitle = new Label
            {
                Text = "🎞️ macOS 質感投影片輪播 & Windows 螢幕保護程式",
                Font = new Font("Microsoft JhengHei UI", 12.5f, FontStyle.Bold),
                ForeColor = AppleTheme.TextPrimary,
                Location = new Point(22, y),
                Size = new Size(580, 28)
            };
            this.Controls.Add(lblTitle);
            y += 32;

            Label lblSub = new Label
            {
                Text = "把您喜歡的相簿資料夾變成 60fps 電影級動態投影片或 Windows 螢幕保護程式，內建 iOS 鎖屏大時鐘與即時天氣！",
                Font = new Font("Microsoft JhengHei UI", 8.5f),
                ForeColor = AppleTheme.TextSecondary,
                Location = new Point(22, y),
                Size = new Size(585, 22)
            };
            this.Controls.Add(lblSub);
            y += 32;

            // Folder picker
            Label lblDir = new Label { Text = "相簿資料夾來源：", Location = new Point(22, y + 4), Size = new Size(116, 22), Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold) };
            _txtFolder = new TextBox { Location = new Point(140, y), Size = new Size(376, 26), Text = _config.FolderPath };
            AppleButton btnBrowse = new AppleButton { Text = "瀏覽…", Location = new Point(522, y - 2), Size = new Size(82, 30), CornerRadius = 8f };
            btnBrowse.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = "選擇投影片 / 螢幕保護程式的照片資料夾", SelectedPath = _txtFolder.Text })
                {
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                        _txtFolder.Text = fbd.SelectedPath;
                }
            };
            this.Controls.AddRange(new Control[] { lblDir, _txtFolder, btnBrowse });
            y += 40;

            // Effect selector & Timing
            Label lblEff = new Label { Text = "轉場與動態特效：", Location = new Point(22, y + 4), Size = new Size(116, 22), Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold) };
            _cbEffect = new ComboBox { Location = new Point(140, y), Size = new Size(276, 26), DropDownStyle = ComboBoxStyle.DropDownList };
            _cbEffect.Items.AddRange(new object[]
            {
                "🎲 全部炫酷特效隨機輪播",
                "🍎 macOS 電影緩慢推鏡 + 柔光溶鏡 (Ken Burns)",
                "🌅 蘋果視差平滑推入 (Parallax Slide)",
                "✨ 炫彩景深縮放轉場 (Zoom Ripple)",
                "⭕ 圓形光圈擴散展開 (Iris Radial)",
                "🎭 雙向劇院光簾拉開 (Cinema Split)",
                "🌸 基本柔和淡入淡出 (純淨賞圖·推薦)",
                "⚡ 無轉場直接切換 (最俐落)"
            });
            _cbEffect.SelectedIndex = Math.Max(0, Math.Min(_cbEffect.Items.Count - 1, (int)_config.EffectMode));

            Label lblSec = new Label { Text = "停留秒數：", Location = new Point(428, y + 4), Size = new Size(70, 22) };
            _numInterval = new NumericUpDown { Location = new Point(500, y + 1), Size = new Size(64, 26), Minimum = 1, Maximum = 60, Value = Math.Max(1, _config.IntervalSec) };
            Label lblSecUnit = new Label { Text = "秒", Location = new Point(570, y + 4), Size = new Size(28, 22) };
            this.Controls.AddRange(new Control[] { lblEff, _cbEffect, lblSec, _numInterval, lblSecUnit });
            y += 42;

            // Options Card: iOS Clock, Weather & Visual Ambiance
            Panel card = new Panel { Location = new Point(22, y), Size = new Size(582, 168), BackColor = Color.White };
            card.Paint += (s, e) =>
            {
                using (Pen p = new Pen(AppleTheme.BorderSubtle, 1f))
                    e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
            };

            Label lblCardH = new Label { Text = "⌚ iOS 鎖定畫面時間 · 即時天氣 · 視覺氛圍設定", Location = new Point(14, 10), Size = new Size(420, 22), Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold), ForeColor = AppleTheme.AccentBlue };
            _chkIosClock = new CheckBox { Text = "顯示 iOS 大字體日期與時間（頂部柔和陰影，不擋相片主體）", Location = new Point(16, 40), Size = new Size(460, 24), Checked = _config.ShowIosClock };
            _chkIosWeather = new CheckBox { Text = "顯示 iOS 毛玻璃即時天氣膠囊（自動偵測當地氣溫與天氣圖示）", Location = new Point(16, 68), Size = new Size(480, 24), Checked = _config.ShowIosWeather };

            Label lblCity = new Label { Text = "指定城市（空白＝自動定位）：", Location = new Point(36, 99), Size = new Size(188, 22), ForeColor = AppleTheme.TextSecondary };
            _txtCity = new TextBox { Location = new Point(226, 96), Size = new Size(170, 24), Text = _config.WeatherCity };
            Label lblCityHint = new Label { Text = "例：Taipei / Taichung", Location = new Point(402, 99), Size = new Size(160, 22), ForeColor = AppleTheme.TextSecondary, Font = new Font("Microsoft JhengHei UI", 8.25f) };

            _chkShuffle = new CheckBox { Text = "隨機順序輪播照片", Location = new Point(16, 132), Size = new Size(160, 24), Checked = _config.Shuffle };
            _chkBokeh = new CheckBox { Text = "啟用夢幻散景漂浮光點特效 (Bokeh Particles)", Location = new Point(190, 132), Size = new Size(340, 24), Checked = _config.EnableBokehParticles };

            card.Controls.AddRange(new Control[] { lblCardH, _chkIosClock, _chkIosWeather, lblCity, _txtCity, lblCityHint, _chkShuffle, _chkBokeh });
            this.Controls.Add(card);
            y += 182;

            // Play Slideshow Now Buttons (Dual: From Current Photo + Full Album)
            bool hasCurrentPhoto = !string.IsNullOrEmpty(_currentSelectedPhotoPath) && File.Exists(_currentSelectedPhotoPath);
            if (hasCurrentPhoto)
            {
                AppleButton btnPlayFromCurrent = new AppleButton
                {
                    Text = "▶ 從目前照片開始播放 (Shift+F5)",
                    IconType = AppleIconType.Play,
                    Location = new Point(22, y),
                    Size = new Size(302, 46),
                    IsPrimary = true,
                    BaseColor = AppleTheme.AccentBlue,
                    HoverColor = AppleTheme.AccentBlueHover,
                    CornerRadius = 11f,
                    Font = new Font("Microsoft JhengHei UI", 9.75f, FontStyle.Bold)
                };
                btnPlayFromCurrent.Click += (s, e) => LaunchSlideshow(false, true);

                AppleButton btnPlayAll = new AppleButton
                {
                    Text = "🎞️ 從頭 / 隨機播整本相簿",
                    Location = new Point(332, y),
                    Size = new Size(272, 46),
                    CornerRadius = 11f,
                    Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold)
                };
                btnPlayAll.Click += (s, e) => LaunchSlideshow(false, false);

                this.Controls.Add(btnPlayFromCurrent);
                this.Controls.Add(btnPlayAll);
            }
            else
            {
                AppleButton btnPlayNow = new AppleButton
                {
                    Text = "▶  立即全螢幕播放蘋果動態投影片（帶 iOS 時間天氣）",
                    IconType = AppleIconType.Play,
                    Location = new Point(22, y),
                    Size = new Size(582, 46),
                    IsPrimary = true,
                    BaseColor = AppleTheme.AccentBlue,
                    HoverColor = AppleTheme.AccentBlueHover,
                    CornerRadius = 11f,
                    Font = new Font("Microsoft JhengHei UI", 10.25f, FontStyle.Bold)
                };
                btnPlayNow.Click += (s, e) => LaunchSlideshow(false, false);
                this.Controls.Add(btnPlayNow);
            }
            y += 58;

            // Windows Screensaver Install Section
            Panel scrCard = new Panel { Location = new Point(22, y), Size = new Size(582, 114), BackColor = Color.FromArgb(240, 249, 255) };
            scrCard.Paint += (s, e) =>
            {
                using (Pen p = new Pen(Color.FromArgb(186, 230, 253), 1f))
                    e.Graphics.DrawRectangle(p, 0, 0, scrCard.Width - 1, scrCard.Height - 1);
            };

            Label lblScrT = new Label { Text = "🖥️ 將這個照片資料夾設為「Windows 系統螢幕保護程式」", Location = new Point(14, 10), Size = new Size(460, 22), Font = new Font("Microsoft JhengHei UI", 9.5f, FontStyle.Bold), ForeColor = Color.FromArgb(3, 105, 161) };
            Label lblIdle = new Label { Text = "電腦閒置幾分鐘後自動啟動：", Location = new Point(14, 38), Size = new Size(176, 22) };
            _numIdleMin = new NumericUpDown { Location = new Point(192, 35), Size = new Size(58, 24), Minimum = 1, Maximum = 120, Value = _config.IdleTimeoutMinutes };
            Label lblMinU = new Label { Text = "分鐘", Location = new Point(256, 38), Size = new Size(40, 22) };

            AppleButton btnInstallScr = new AppleButton
            {
                Text = "✨ 一鍵設為 Windows 螢幕保護程式",
                IconType = AppleIconType.DesktopMac,
                Location = new Point(14, 68),
                Size = new Size(276, 36),
                IsPrimary = true,
                BaseColor = AppleTheme.AccentGreen,
                HoverColor = AppleTheme.AccentGreenHover,
                CornerRadius = 9f,
                Font = new Font("Microsoft JhengHei UI", 9.0f, FontStyle.Bold)
            };
            btnInstallScr.Click += BtnInstallScr_Click;

            AppleButton btnPreviewScr = new AppleButton
            {
                Text = "預覽螢幕保護",
                Location = new Point(298, 68),
                Size = new Size(116, 36),
                CornerRadius = 9f
            };
            btnPreviewScr.Click += (s, e) => LaunchSlideshow(true, false);

            AppleButton btnWinScrSettings = new AppleButton
            {
                Text = "系統螢幕保護設定",
                Location = new Point(422, 68),
                Size = new Size(146, 36),
                CornerRadius = 9f
            };
            btnWinScrSettings.Click += (s, e) =>
            {
                try { Process.Start("control.exe", "desk.cpl,,@screensaver"); } catch { }
            };

            scrCard.Controls.AddRange(new Control[] { lblScrT, lblIdle, _numIdleMin, lblMinU, btnInstallScr, btnPreviewScr, btnWinScrSettings });
            this.Controls.Add(scrCard);
        }

        private SlideshowConfig CollectConfigFromUI()
        {
            _config.FolderPath = _txtFolder.Text.Trim();
            _config.EffectMode = (SlideshowEffectMode)Math.Max(0, _cbEffect.SelectedIndex);
            _config.IntervalSec = (int)_numInterval.Value;
            _config.IdleTimeoutMinutes = (int)_numIdleMin.Value;
            _config.ShowIosClock = _chkIosClock.Checked;
            _config.ShowIosWeather = _chkIosWeather.Checked;
            _config.WeatherCity = _txtCity.Text.Trim();
            _config.Shuffle = _chkShuffle.Checked;
            _config.EnableBokehParticles = _chkBokeh.Checked;
            _config.Save();
            return _config;
        }

        private void LaunchSlideshow(bool asScreensaverPreview, bool startFromCurrent)
        {
            SlideshowConfig cfg = CollectConfigFromUI();
            List<string> paths = new List<string>();
            if (!string.IsNullOrEmpty(cfg.FolderPath) && Directory.Exists(cfg.FolderPath))
            {
                string[] files = Directory.GetFiles(cfg.FolderPath);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (string f in files)
                    if (ImageProcessor.IsSupportedImageFile(f)) paths.Add(f);
            }
            if (paths.Count == 0 && _currentAlbumPhotos.Count > 0)
                paths.AddRange(_currentAlbumPhotos);

            string startPath = startFromCurrent ? _currentSelectedPhotoPath : null;
            using (SlideshowPlayerForm player = new SlideshowPlayerForm(paths, cfg, asScreensaverPreview, startPath))
            {
                player.ShowDialog(this);
            }
        }

        private void BtnInstallScr_Click(object sender, EventArgs e)
        {
            SlideshowConfig cfg = CollectConfigFromUI();
            if (string.IsNullOrEmpty(cfg.FolderPath) || !Directory.Exists(cfg.FolderPath))
            {
                MessageBox.Show(this, "請先選擇一個有效的照片資料夾！", "LightView 螢幕保護程式", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string err;
            string scrPath = WindowsScreensaverInstaller.InstallAndActivate(cfg, out err);
            if (!string.IsNullOrEmpty(scrPath))
            {
                MessageBox.Show(
                    this,
                    string.Format("✅ 已成功將此資料夾設為 Windows 系統螢幕保護程式！\n\n📁 相簿資料夾：{0}\n⏱️ 閒置等待：{1} 分鐘\n⌚ 顯示項目：{2}\n📦 系統保護檔：{3}\n\n您現在可以點擊「預覽螢幕保護」立即感受效果！",
                        cfg.FolderPath,
                        cfg.IdleTimeoutMinutes,
                        (cfg.ShowIosClock ? "iOS 時鐘 " : "") + (cfg.ShowIosWeather ? "+ 即時天氣" : ""),
                        scrPath),
                    "LightView 螢幕保護程式安裝完成",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show(this, "設定螢幕保護程式失敗：" + err, "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
