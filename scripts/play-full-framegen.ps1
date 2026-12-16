# Starts the current fork with NVIDIA DLSS Super Resolution and DLSS Frame
# Generation from the DLLs kept in this repository's git-ignored nvidia-sdk
# folder. Everything is passed with `play --set`: no user/profile environment
# variable is changed and no file beside the title is touched.
param(
    [Parameter(Mandatory)][string]$GameExe,
    [string]$StreamlineDir = '',
    [ValidateSet('dlaa', 'quality', 'balanced', 'performance')][string]$DlssMode = 'quality',
    [ValidateRange(2, 6)][int]$FrameGenX = 2
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$repo = Join-Path $root 'src\victory-fork'
$victory = Join-Path $repo 'target\release\VanguardScarletX.exe'
$bin = if ($StreamlineDir) { $StreamlineDir } else { Join-Path $repo 'nvidia-sdk\Streamline\bin\x64' }

if (-not (Test-Path -LiteralPath $GameExe)) {
    throw "Game executable not found: $GameExe"
}
if (-not (Test-Path -LiteralPath $victory)) {
    throw "Runtime not built: $victory (run scripts/build.ps1 -Component victory-fork first)"
}
if (-not (Test-Path -LiteralPath (Join-Path $bin 'sl.interposer.dll'))) {
    throw "NVIDIA Streamline is absent: $bin (run src\victory-fork\Get-NVIDIA-DLSS.cmd first)"
}
$sig = Get-AuthenticodeSignature -LiteralPath (Join-Path $bin 'sl.interposer.dll')
if ($sig.Status -ne 'Valid') {
    throw "sl.interposer.dll is not validly signed: $($sig.Status)"
}
# `play` refuses to run two instances; this also avoids competing with a preload.
$running = @(Get-Process -Name victory, VanguardScarletX -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    throw "A victory process is already running ($($running.Id -join ', ')). Close it before starting another."
}

$sets = @(
    'VICTORY_ADAPTER=nvidia'
    'VICTORY_TEXTURE_ROOM_PERCENT=80'
    'VICTORY_TEXTURE_STAGE_MS=16'
    'VICTORY_TEXTURE_CATCHUP=0'
    'VICTORY_ONE_PAD=1'
    'VICTORY_PIPELINE_BOOK=1'
    'VICTORY_BVH_BUILDER=1'
    'VICTORY_WATER_LIGHT=1'
    'VICTORY_AMBIENT=0.8'
    'VICTORY_AMBIENT_AIR=1.5'
    'VICTORY_AMBIENT_SPECULAR=1'
    'VICTORY_EARLY_DEPTH=1'
    'VICTORY_BUILT_MEMORY=1'
    'VICTORY_TEXTURE_FILL=1'
    'VICTORY_VIEW_BYTES=1'
    'VICTORY_WC_NO_BACK=0'
    'VICTORY_FIXED_CACHE=1'
    'VICTORY_COPY_WIDE=1'
    'VICTORY_DESC_RECOVER=1'
    "VICTORY_STREAMLINE_DIR=$bin"
    # Per-invocation only: the best measured waits, not a changed environment.
    'VICTORY_PIPELINE_WAIT_MS=24'
    'VICTORY_SCREEN_WAIT_MS=100'
)

$argv = @('play', $GameExe, '--series-s', '--dlss', $DlssMode, '--framegen', "$FrameGenX", '--fps', '1000')
foreach ($s in $sets) { $argv += @('--set', $s) }

Write-Host "NVIDIA files: $bin" -ForegroundColor Cyan
Write-Host "DLSS $DlssMode + frame generation ${FrameGenX}x; full RT and texture settings." -ForegroundColor Cyan
Write-Host 'Frames shown by frame generation are not rendered frames: measure the title rate separately.' -ForegroundColor DarkCyan

Push-Location $repo
try {
    & $victory @argv
    if ($LASTEXITCODE -ne 0) { throw "Victory exited with $LASTEXITCODE" }
} finally {
    Pop-Location
}
