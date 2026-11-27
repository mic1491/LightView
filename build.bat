@echo off
chcp 65001 >nul
echo ============================================================
echo   LightView v3.0.0 旗艦全能版 (Designed by Matt) — 本地編譯
echo ============================================================
set WPFDIR=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF
"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /platform:anycpu /win32icon:"%~dp0app.ico" /out:"%~dp0LightView.exe" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xaml.dll /r:Microsoft.VisualBasic.dll /r:"%WPFDIR%\WindowsBase.dll" /r:"%WPFDIR%\PresentationCore.dll" /r:"%WPFDIR%\PresentationFramework.dll" /r:"%WPFDIR%\WindowsFormsIntegration.dll" "%~dp0Program.cs" "%~dp0AppleUI.cs" "%~dp0Models.cs" "%~dp0WallpaperDialog.cs" "%~dp0ToolsDialogs.cs" "%~dp0MediaAndAssocDialogs.cs" "%~dp0Mp4Muxer.cs" "%~dp0ScreenStudioDialog.cs" "%~dp0ScreenshotDialog.cs" "%~dp0CustomizeToolbarDialog.cs" "%~dp0PhotoPrintDialog.cs" "%~dp0SlideshowAndScreensaver.cs" "%~dp0PhotoAnnotateAndCropDialog.cs" "%~dp0ProPhotoUtilities.cs" "%~dp0GifEncoderAndDialog.cs" "%~dp0MainForm.cs"
if %ERRORLEVEL% EQU 0 (
    copy /Y "%~dp0LightView.exe" "%~dp0LightView_Apple清新版.exe" >nul
    echo ✅ 編譯成功：%~dp0LightView.exe 與 LightView_Apple清新版.exe
) else (
    echo ❌ 編譯失敗！
)
