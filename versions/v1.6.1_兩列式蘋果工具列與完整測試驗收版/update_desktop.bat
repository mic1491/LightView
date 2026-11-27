@echo off
chcp 65001 >nul
echo 正在關閉舊版視窗並更新桌面上的 LightView_Apple清新版.exe ...
taskkill /F /IM "LightView_Apple清新版.exe" >nul 2>&1
timeout /t 1 /nobreak >nul
copy /Y "%~dp0LightView_Apple清新版.exe" "%USERPROFILE%\Desktop\LightView_Apple清新版.exe"
if %ERRORLEVEL% EQU 0 (
    echo ✅ 桌面上的 LightView_Apple清新版.exe 已更新為最新 v1.4.0 全能影音版！
    start "" "%USERPROFILE%\Desktop\LightView_Apple清新版.exe"
) else (
    echo ⚠️ 請先手動關閉正在執行的 LightView_Apple清新版.exe 後再試一次。
    pause
)
