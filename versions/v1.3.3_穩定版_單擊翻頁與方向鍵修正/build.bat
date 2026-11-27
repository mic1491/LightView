@echo off
chcp 65001 >nul
echo 正在編譯清新蘋果風格 LightView.exe ...
"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /platform:anycpu /win32icon:"%~dp0app.ico" /out:"%~dp0LightView.exe" /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.VisualBasic.dll "%~dp0Program.cs" "%~dp0AppleUI.cs" "%~dp0Models.cs" "%~dp0WallpaperDialog.cs" "%~dp0ToolsDialogs.cs" "%~dp0MainForm.cs"
if %ERRORLEVEL% EQU 0 (
    echo ✅ 編譯成功：%~dp0LightView.exe
) else (
    echo ❌ 編譯失敗！
)
