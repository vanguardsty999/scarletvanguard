param(
    [string]$GameExe = 'N:\downloads\GTA6.Xbox.v1.0.2.1\game_scarlett_master.exe'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$runtime = Join-Path $root 'runtime\vodka'
$vodka = Join-Path $runtime 'vodka.exe'

foreach ($path in @($vodka, (Join-Path $runtime 'D3D12\D3D12Core.dll'), $GameExe)) {
    if (-not (Test-Path -LiteralPath $path)) { throw "Required file not found: $path" }
}
if (Get-Process vodka -ErrorAction SilentlyContinue) { throw 'Vodka is already running.' }

# Keep Vodka's cache and save/config data independent from the game's files
# and from the existing Victory runtime, so either backend can be updated or
# tested without contaminating the other one's shader and pipeline caches.
$env:LARP_CACHE_DIR = Join-Path $runtime 'cache'
$env:LARP_DATA_DIR = Join-Path $runtime 'data'
$env:LARP_RESOLUTION = '1920x1080'
$env:LARP_FRAME_RATE = '60'

New-Item -ItemType Directory -Force -Path $env:LARP_CACHE_DIR, $env:LARP_DATA_DIR | Out-Null
& $vodka run $GameExe --execute --console series-s
exit $LASTEXITCODE
