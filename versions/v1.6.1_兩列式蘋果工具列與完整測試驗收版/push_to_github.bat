@echo off
chcp 65001 >nul
cd /d "%~dp0"
set GIT="C:\Program Files\Git\cmd\git.exe"

echo ==========================================================
echo   LightView (Apple 清新全能版) — 一鍵推送至 GitHub 工具
echo ==========================================================
echo.

%GIT% remote get-url origin >nul 2>&1
if %ERRORLEVEL% NEQ 0 (
    echo 請輸入您的 GitHub 儲存庫網址 ^(例如: https://github.com/您的帳號/LightView.git^)：
    set /p REPO_URL="GitHub URL: "
    if "%REPO_URL%"=="" (
        echo ⚠️ 未輸入網址，已取消。
        pause
        exit /b 1
    )
    %GIT% remote add origin "%REPO_URL%"
)

echo.
echo 正在將所有程式碼與可直接下載的 LightView_Apple清新版.exe 推送至 GitHub (main 分支)...
%GIT% branch -M main
%GIT% push -u origin main --tags
if %ERRORLEVEL% EQU 0 (
    echo.
    echo ✅ 已成功推送至 GitHub！您現在可以直接在 GitHub 網頁上下載 LightView_Apple清新版.exe！
) else (
    echo.
    echo ⚠️ 推送失敗，請確認 GitHub 儲存庫網址是否正確以及是否已完成登入驗證。
)
pause
