param(
    [string]$GameExe = 'N:\downloads\GTA6.Xbox.v1.0.2.1\game_scarlett_master.exe',
    [ValidatePattern('^\d{3,4}x\d{3,4}$')]
    [string]$Resolution = '1600x900',
    [ValidateRange(20, 120)]
    [int]$FrameRate = 30
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$runtime = Join-Path $root 'runtime\vodka'
$vodka = Join-Path $runtime 'vodka.exe'
$titleRoot = Split-Path -Parent $GameExe

foreach ($path in @($vodka, (Join-Path $runtime 'D3D12\D3D12Core.dll'), $GameExe)) {
    if (-not (Test-Path -LiteralPath $path)) { throw "Required file not found: $path" }
}
if (Get-Process vodka -ErrorAction SilentlyContinue) { throw 'Vodka is already running.' }

# Use the title-local data tree when it already has saves. Earlier stable
# sessions used this location; choosing it prevents a new empty profile from
# hiding the user's existing progress. New installs retain the packaged data
# directory until the title creates its own data tree.
$titleData = Join-Path $titleRoot 'data'
$env:LARP_DATA_DIR = if (Test-Path -LiteralPath (Join-Path $titleData '7952987A\saves')) { $titleData } else { Join-Path $runtime 'data' }
$env:LARP_CACHE_DIR = if ($env:LARP_DATA_DIR -eq $titleData) { Join-Path $titleRoot 'cache' } else { Join-Path $runtime 'cache' }
$env:LARP_RESOLUTION = $Resolution
$env:LARP_FRAME_RATE = $FrameRate.ToString()

New-Item -ItemType Directory -Force -Path $env:LARP_CACHE_DIR, $env:LARP_DATA_DIR | Out-Null
& $vodka run $GameExe --execute --console series-s
exit $LASTEXITCODE
