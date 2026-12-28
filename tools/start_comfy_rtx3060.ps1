# Fronteris Local ComfyUI Server Launcher (RTX 3060 12GB VRAM-Safe Profile)
# Uses isolated Python 3.12 venv at C:\Users\yt\ComfyUI\.venv and disables DynamicVRAM
# to prevent Windows desktop VRAM oversubscription / PCIe shared-memory thrashing.

param(
    [string]$Listen = "127.0.0.1",
    [int]$Port = 8188
)

$ErrorActionPreference = "Stop"

$VenvPython   = "C:\Users\yt\ComfyUI\.venv\Scripts\python.exe"
$ComfyMain    = "C:\Users\yt\AppData\Local\Programs\ComfyUI\resources\ComfyUI\main.py"
$BaseDir      = "C:\Users\yt\ComfyUI"
$ExtraModels  = "C:\Users\yt\ComfyUI\extra_model_paths.yaml"
$FrontEndRoot = "C:\Users\yt\AppData\Local\Programs\ComfyUI\resources\ComfyUI\web_custom_versions\desktop_app"

if (-not (Test-Path $VenvPython))   { throw "Missing ComfyUI venv Python: $VenvPython" }
if (-not (Test-Path $ComfyMain))    { throw "Missing ComfyUI main.py: $ComfyMain" }
if (-not (Test-Path $ExtraModels))  { throw "Missing extra_model_paths.yaml: $ExtraModels" }
if (-not (Test-Path $FrontEndRoot)) { throw "Missing bundled frontend root: $FrontEndRoot" }

$env:PYTHONIOENCODING = "utf-8"

Write-Host "[ComfyUI RTX 3060] Starting server on http://${Listen}:${Port} (LOW_VRAM, DynamicVRAM disabled)..."
& $VenvPython $ComfyMain `
    --listen $Listen `
    --port $Port `
    --base-directory $BaseDir `
    --extra-model-paths-config $ExtraModels `
    --front-end-root $FrontEndRoot `
    --disable-dynamic-vram `
    --lowvram `
    --reserve-vram 1.5 `
    --disable-auto-launch
