param(
    [switch]$RecordShowcase
)

$ErrorActionPreference = "Stop"
$godot = "C:\Users\yt\OneDrive\바탕 화면\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe"
$gameDir = "d:\Fronteris\game"
$scriptPath = "d:\Fronteris\tools\record_enet_coop_e2e.gd"
$baseDir = "d:\Fronteris\captures\enet_party_multiplayer"
$syncDir = Join-Path $baseDir "_sync"
$rawDir = Join-Path $baseDir "stills\_raw_panels"
$recFramesDir = Join-Path $baseDir "recordings\tmp_frames"

New-Item -ItemType Directory -Force -Path $baseDir, $syncDir, $rawDir, (Join-Path $baseDir "recordings") | Out-Null

# Locate Godot user://saves directory on Windows
$userSavesDir = Join-Path $env:APPDATA "Godot\app_userdata\Fronteris\saves"
New-Item -ItemType Directory -Force -Path $userSavesDir | Out-Null
$guestSentinelPath = Join-Path $userSavesDir "host_world_enet_guest_sentinel.json"
$hostE2eSavePath = Join-Path $userSavesDir "host_world_enet_host_e2e.json"

# Clean previous E2E sync flags & stale host_e2e save
Get-ChildItem -Path $syncDir -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
if (Test-Path $hostE2eSavePath) { Remove-Item -Force $hostE2eSavePath }

# Create sentinel Guest local save and capture SHA-256 BEFORE joining Host!
$sentinelJson = @'
{
  "schemaVersion": 2,
  "worldName": "게스트 본인의 로컬 월드",
  "hostPlayerName": "아처 여행자",
  "inviteCode": "GST777",
  "defaultWaystoneScope": "Personal",
  "maxPartySize": 4,
  "gold": 777,
  "adventurerRankIndex": 1,
  "contribution": 120
}
'@
[System.IO.File]::WriteAllText($guestSentinelPath, $sentinelJson, (New-Object System.Text.UTF8Encoding($false)))
$guestHashBefore = (Get-FileHash -Path $guestSentinelPath -Algorithm SHA256).Hash
Write-Output "[RUN-2P] Guest sentinel save SHA256 BEFORE: $guestHashBefore"

# 1) N1 UI Fixes single-process capture
Write-Output "=== 1. Capturing N1 UI Fixes (y=2.95m Boss Popup & No-Clip Guild Board) ==="
& $godot --path $gameDir --rendering-driver vulkan --resolution 1280x720 --script $scriptPath -- --role=ui_fixes
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# 2) Live 2-Process Simultaneous ENet E2E (Host + Guest over real UDP :24560 + LAN Beacon :24561)
Write-Output "=== 2. Launching Simultaneous 2-Process Live ENet E2E (Host + Guest) ==="
$hostLog = Join-Path $baseDir "e2e_host.log"
$guestLog = Join-Path $baseDir "e2e_guest.log"
$hostErr = Join-Path $baseDir "e2e_host.err.log"
$guestErr = Join-Path $baseDir "e2e_guest.err.log"

$hostArgs = @("--path", $gameDir, "--rendering-driver", "vulkan", "--resolution", "1280x720", "--position", "40,40", "--script", $scriptPath, "--", "--role=host", "--mode=e2e")
$guestArgs = @("--path", $gameDir, "--rendering-driver", "vulkan", "--resolution", "1280x720", "--position", "140,90", "--script", $scriptPath, "--", "--role=guest", "--mode=e2e")

$pHost = Start-Process -FilePath $godot -ArgumentList $hostArgs -PassThru -RedirectStandardOutput $hostLog -RedirectStandardError $hostErr
Start-Sleep -Milliseconds 600
$pGuest = Start-Process -FilePath $godot -ArgumentList $guestArgs -PassThru -RedirectStandardOutput $guestLog -RedirectStandardError $guestErr

$deadline = (Get-Date).AddSeconds(95)
while ((-not $pHost.HasExited -or -not $pGuest.HasExited) -and (Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 400
}
if (-not $pHost.HasExited) { Write-Warning "Host E2E timed out; terminating."; Stop-Process -Id $pHost.Id -Force }
if (-not $pGuest.HasExited) { Write-Warning "Guest E2E timed out; terminating."; Stop-Process -Id $pGuest.Id -Force }

Write-Output "--- Host E2E ExitCode=$($pHost.ExitCode) | Guest E2E ExitCode=$($pGuest.ExitCode) ---"
Write-Output "=== Host Log ==="
Get-Content $hostLog
Write-Output "=== Guest Log ==="
Get-Content $guestLog

# Verify Guest Local Save Isolation (bit-for-bit identical SHA-256!)
$guestHashAfter = (Get-FileHash -Path $guestSentinelPath -Algorithm SHA256).Hash
$guestSaveUnmodified = ($guestHashBefore -eq $guestHashAfter)
Write-Output "[RUN-2P] Guest sentinel save SHA256 AFTER:  $guestHashAfter | UNMODIFIED=$guestSaveUnmodified"
if (-not $guestSaveUnmodified) {
    Write-Error "GUEST SAVE ISOLATION FAILED! Sentinel save was modified!"
    exit 1
}

# 3) Compose N1-N6 Stills & clean up raw panels
Write-Output "=== 3. Composing N1~N6 Inspection Stills ==="
python "C:\Users\yt\.gemini\antigravity\brain\c877c2ea-4909-4f11-9cf6-23fb5fd6c070\scratch\compose_enet_stills.py"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
if (Test-Path $rawDir) { Remove-Item -Recurse -Force $rawDir }

# 4) Optional: Record 30fps ~22s Live 2P ENet Co-op Showcase
if ($RecordShowcase) {
    Write-Output "=== 4. Recording 30fps ~22s Live 2P ENet Co-op Showcase ==="
    Get-ChildItem -Path $syncDir -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
    if (Test-Path $recFramesDir) { Remove-Item -Recurse -Force $recFramesDir }
    New-Item -ItemType Directory -Force -Path $recFramesDir | Out-Null

    $recHostLog = Join-Path $baseDir "rec_host.log"
    $recGuestLog = Join-Path $baseDir "rec_guest.log"
    $recHostErr = Join-Path $baseDir "rec_host.err.log"
    $recGuestErr = Join-Path $baseDir "rec_guest.err.log"

    $rHostArgs = @("--path", $gameDir, "--rendering-driver", "vulkan", "--resolution", "1280x720", "--fixed-fps", "30", "--position", "40,40", "--script", $scriptPath, "--", "--role=host", "--mode=record")
    $rGuestArgs = @("--path", $gameDir, "--rendering-driver", "vulkan", "--resolution", "1280x720", "--position", "140,90", "--script", $scriptPath, "--", "--role=guest", "--mode=record")

    $rpHost = Start-Process -FilePath $godot -ArgumentList $rHostArgs -PassThru -RedirectStandardOutput $recHostLog -RedirectStandardError $recHostErr
    Start-Sleep -Milliseconds 600
    $rpGuest = Start-Process -FilePath $godot -ArgumentList $rGuestArgs -PassThru -RedirectStandardOutput $recGuestLog -RedirectStandardError $recGuestErr

    $recDeadline = (Get-Date).AddSeconds(210)
    while ((-not $rpHost.HasExited -or -not $rpGuest.HasExited) -and (Get-Date) -lt $recDeadline) {
        Start-Sleep -Milliseconds 500
    }
    if (-not $rpHost.HasExited) { Write-Warning "Host Record timed out; terminating."; Stop-Process -Id $rpHost.Id -Force }
    if (-not $rpGuest.HasExited) { Write-Warning "Guest Record timed out; terminating."; Stop-Process -Id $rpGuest.Id -Force }

    Get-Content $recHostLog
    Get-Content $recGuestLog

    Write-Output "=== 5. Encoding MP4 + GIF & Cleaning Up tmp_frames ==="
    python d:\Fronteris\tools\encode_showcase.py --frames-dir $recFramesDir --out-dir (Join-Path $baseDir "recordings") --prefix coop_enet_multiplayer_showcase --fps 30 --gif-fps 15 --gif-width 720 --cleanup-frames
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

# Cleanup temporary sync directory
if (Test-Path $syncDir) { Remove-Item -Recurse -Force $syncDir }
Write-Output "[RUN-2P] Done!"
