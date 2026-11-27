using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: AssemblyTitle("LightView 明暗看圖 & 影音播放")]
[assembly: AssemblyDescription("LightView 清新蘋果風格看圖、智慧置中桌布、影片/音樂/DVD/藍光全能播放器")]
[assembly: AssemblyCompany("Matt")]
[assembly: AssemblyProduct("LightView")]
[assembly: AssemblyCopyright("Copyright (C) 2026 Matt")]
[assembly: AssemblyVersion("1.5.0.0")]
[assembly: AssemblyFileVersion("1.5.0.0")]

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

            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string initialPath = (args != null && args.Length > 0) ? args[0] : null;
            Application.Run(new MainForm(initialPath));
        }
    }
}
