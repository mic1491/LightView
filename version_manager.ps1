$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$versionsDir = Join-Path $projectRoot "versions"

if (-not (Test-Path $versionsDir)) {
    New-Item -ItemType Directory -Force -Path $versionsDir | Out-Null
}

function Show-Menu {
    Clear-Host
    Write-Host "==========================================================" -ForegroundColor Cyan
    Write-Host "   LightView 明暗看圖 — 本地版本控制與一鍵還原系統" -ForegroundColor Cyan
    Write-Host "==========================================================" -ForegroundColor Cyan
    Write-Host ""
    Write-Host "  [1] 查看所有已儲存的版本紀錄 (List Versions)" -ForegroundColor White
    Write-Host "  [2] 將目前狀態建立為新版本備份 (Backup Current Version)" -ForegroundColor Green
    Write-Host "  [3] 選擇歷史版本並一鍵還原 (Restore Version)" -ForegroundColor Yellow
    Write-Host "  [4] 重新編譯目前程式碼 (Run build.bat)" -ForegroundColor White
    Write-Host "  [Q] 離開 (Exit)" -ForegroundColor Gray
    Write-Host ""
}

function Get-VersionFolders {
    return @(Get-ChildItem -Path $versionsDir -Directory | Sort-Object LastWriteTime -Descending)
}

while ($true) {
    Show-Menu
    $choice = Read-Host "請輸入選項 (1/2/3/4/Q)"
    switch ($choice.ToUpper()) {
        "1" {
            Write-Host "`n📂 目前已儲存的版本快照：" -ForegroundColor Cyan
            $folders = Get-VersionFolders
            if ($folders.Count -eq 0) {
                Write-Host "  (尚無任何版本備份)" -ForegroundColor Gray
            } else {
                for ($i = 0; $i -lt $folders.Count; $i++) {
                    $f = $folders[$i]
                    Write-Host ("  [{0}] {1}   (儲存時間: {2})" -f ($i + 1), $f.Name, $f.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss")) -ForegroundColor White
                }
            }
            Write-Host ""
            Read-Host "按 Enter 鍵返回選單..."
        }
        "2" {
            Write-Host ""
            $tag = Read-Host "請輸入新版本名稱或備註 (例如: v1.3.4_介面微調)"
            if ([string]::IsNullOrWhiteSpace($tag)) {
                $tag = "snapshot_" + (Get-Date -Format "yyyyMMdd_HHmmss")
            }
            # 清理非法檔名元字元
            $safeTag = $tag -replace '[\\/:*?"<>|]', '_'
            $targetDir = Join-Path $versionsDir $safeTag
            New-Item -ItemType Directory -Force -Path $targetDir | Out-Null

            Copy-Item -Path (Join-Path $projectRoot "*.cs"), (Join-Path $projectRoot "*.ico"), (Join-Path $projectRoot "*.bat"), (Join-Path $projectRoot "*.exe") -Destination $targetDir -Force -ErrorAction SilentlyContinue
            Write-Host "`n✅ 已成功建立版本備份：versions\$safeTag" -ForegroundColor Green
            Read-Host "按 Enter 鍵返回選單..."
        }
        "3" {
            $folders = Get-VersionFolders
            if ($folders.Count -eq 0) {
                Write-Host "`n⚠️ 尚無可還原的版本！" -ForegroundColor Yellow
                Read-Host "按 Enter 鍵返回選單..."
                continue
            }
            Write-Host "`n🔄 請選擇要還原的歷史版本：" -ForegroundColor Yellow
            for ($i = 0; $i -lt $folders.Count; $i++) {
                $f = $folders[$i]
                Write-Host ("  [{0}] {1}   ({2})" -f ($i + 1), $f.Name, $f.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss")) -ForegroundColor White
            }
            Write-Host ""
            $sel = Read-Host "請輸入要還原的版本編號 (輸入 0 取消)"
            $idx = 0
            if ([int]::TryParse($sel, [ref]$idx) -and $idx -ge 1 -and $idx -le $folders.Count) {
                $chosen = $folders[$idx - 1]
                # 還原前先自動備份當前檔案
                $autoBackup = Join-Path $versionsDir ("restore_safety_backup_" + (Get-Date -Format "yyyyMMdd_HHmmss"))
                New-Item -ItemType Directory -Force -Path $autoBackup | Out-Null
                Copy-Item -Path (Join-Path $projectRoot "*.cs"), (Join-Path $projectRoot "*.ico"), (Join-Path $projectRoot "*.exe") -Destination $autoBackup -Force -ErrorAction SilentlyContinue

                # 複製選定的版本回根目錄
                Copy-Item -Path (Join-Path $chosen.FullName "*.cs"), (Join-Path $chosen.FullName "*.ico"), (Join-Path $chosen.FullName "*.exe") -Destination $projectRoot -Force -ErrorAction SilentlyContinue

                # 重新編譯並同步更新桌面執行檔
                & (Join-Path $projectRoot "build.bat")
                Copy-Item -Path (Join-Path $projectRoot "LightView.exe") -Destination (Join-Path $projectRoot "LightView_Apple清新版.exe") -Force -ErrorAction SilentlyContinue
                $desktopExe = Join-Path ([Environment]::GetFolderPath("Desktop")) "LightView_Apple清新版.exe"
                try {
                    Copy-Item -Path (Join-Path $projectRoot "LightView_Apple清新版.exe") -Destination $desktopExe -Force
                    Write-Host "✅ 已同步更新桌面上的 LightView_Apple清新版.exe！" -ForegroundColor Green
                } catch {
                    Write-Host "ℹ️ 若桌面程式正在執行中，請先關閉後再複製更新。" -ForegroundColor Yellow
                }

                Write-Host ("`n🎉 已成功還原至版本：{0}" -f $chosen.Name) -ForegroundColor Green
                Write-Host ("   (還原前的狀態已自動保護備份於：versions\{0})" -f (Split-Path -Leaf $autoBackup)) -ForegroundColor Gray
            }
            Read-Host "按 Enter 鍵返回選單..."
        }
        "4" {
            Write-Host ""
            & (Join-Path $projectRoot "build.bat")
            Copy-Item -Path (Join-Path $projectRoot "LightView.exe") -Destination (Join-Path $projectRoot "LightView_Apple清新版.exe") -Force -ErrorAction SilentlyContinue
            Read-Host "按 Enter 鍵返回選單..."
        }
        "Q" { break }
    }
}
