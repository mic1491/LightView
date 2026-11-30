@echo off
set WPFDIR=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF
set FXDIR=C:\Windows\Microsoft.NET\Framework64\v4.0.30319
set WINMD=C:\Windows\System32\WinMetadata
echo Compiling LightView v3.6.0 (Designed by Matt) ...
"%FXDIR%\csc.exe" /nologo /target:winexe /optimize+ /platform:anycpu /win32icon:"%~dp0app.ico" /out:"%~dp0LightView.exe" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xaml.dll /r:System.Xml.dll /r:Microsoft.VisualBasic.dll /r:"%FXDIR%\System.Runtime.dll" /r:"%FXDIR%\System.Runtime.WindowsRuntime.dll" /r:"%WPFDIR%\WindowsBase.dll" /r:"%WPFDIR%\PresentationCore.dll" /r:"%WPFDIR%\PresentationFramework.dll" /r:"%WPFDIR%\WindowsFormsIntegration.dll" /r:"%WINMD%\Windows.Data.winmd" /r:"%WINMD%\Windows.Foundation.winmd" /r:"%WINMD%\Windows.Storage.winmd" "%~dp0Program.cs" "%~dp0AppleUI.cs" "%~dp0Models.cs" "%~dp0WallpaperDialog.cs" "%~dp0ToolsDialogs.cs" "%~dp0MediaAndAssocDialogs.cs" "%~dp0Mp4Muxer.cs" "%~dp0ScreenStudioDialog.cs" "%~dp0ScreenshotDialog.cs" "%~dp0CustomizeToolbarDialog.cs" "%~dp0PhotoPrintDialog.cs" "%~dp0SlideshowAndScreensaver.cs" "%~dp0PhotoAnnotateAndCropDialog.cs" "%~dp0ProPhotoUtilities.cs" "%~dp0GifEncoderAndDialog.cs" "%~dp0FolderBrowserPanel.cs" "%~dp0AppleThumbnailGrid.cs" "%~dp0DocumentThumbnailEngine.cs" "%~dp0DocumentPreviewHost.cs" "%~dp0DocumentPrintDialog.cs" "%~dp0UniversalConverterDialog.cs" "%~dp0MainForm.cs"
if %ERRORLEVEL% NEQ 0 (
  echo [ERROR] Build failed!
  exit /b 1
)
echo [SUCCESS] Built LightView.exe
exit /b 0