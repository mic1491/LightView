@echo off
cd /d "C:\Users\kfshuser\.gemini\antigravity\scratch\LightView"
echo ==========================================================
echo   LightView v1.6.4 - Push to GitHub (mic1491/LightView)
echo ==========================================================
echo.
echo Pushing to https://github.com/mic1491/LightView ...
"C:\Program Files\Git\cmd\git.exe" branch -M main
"C:\Program Files\Git\cmd\git.exe" push -u origin main --tags
if %ERRORLEVEL% EQU 0 (
  echo.
  echo [SUCCESS] Pushed to https://github.com/mic1491/LightView
) else (
  echo.
  echo [ERROR] Push failed. Please sign in as mic1491.
)
pause
