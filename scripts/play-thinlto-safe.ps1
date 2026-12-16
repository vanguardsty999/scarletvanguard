param(
    [string]$GameExe = 'N:\downloads\GTA6.Xbox.v1.0.2.1\game_scarlett_master.exe'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$runtime = Join-Path $root 'src\victory-fork\target\release\VanguardScarletX.exe'

if (-not (Test-Path -LiteralPath $runtime)) { throw "ThinLTO runtime not found: $runtime" }
if (-not (Test-Path -LiteralPath $GameExe)) { throw "Game executable not found: $GameExe" }
if (Get-Process VanguardScarletX -ErrorAction SilentlyContinue) { throw 'VanguardScarletX is already running.' }

$arguments = @(
    'play', ('"' + $GameExe + '"'), '--series-s', '--dlss', 'off', '--fps', '1000', '--no-framegen-ready',
    '--set', 'VICTORY_ADAPTER=nvidia', '--set', 'VICTORY_TEXTURE_ROOM_PERCENT=80',
    '--set', 'VICTORY_TEXTURE_STAGE_MS=16', '--set', 'VICTORY_TEXTURE_CATCHUP=0',
    '--set', 'VICTORY_PIPELINE_BOOK=1', '--set', 'VICTORY_PIPELINE_WAIT_ONCE=0',
    '--set', 'VICTORY_BVH_BUILDER=1', '--set', 'VICTORY_WATER_LIGHT=',
    '--set', 'VICTORY_AMBIENT=0.8', '--set', 'VICTORY_AMBIENT_AIR=1.5', '--set', 'VICTORY_AMBIENT_SPECULAR=1',
    '--set', 'VICTORY_EARLY_DEPTH=1', '--set', 'VICTORY_BUILT_MEMORY=1', '--set', 'VICTORY_TEXTURE_FILL=1',
    '--set', 'VICTORY_VIEW_BYTES=1', '--set', 'VICTORY_FIXED_CACHE=1', '--set', 'VICTORY_COPY_WIDE=1',
    '--set', 'VICTORY_RELAY=0', '--set', 'VICTORY_ASYNC_SUBMIT=1', '--set', 'VICTORY_LAND_ASIDE=1',
    '--set', 'VICTORY_CARD_BUFFERS=0', '--set', 'VICTORY_CARD_STEPS=2', '--set', 'VICTORY_UPLOAD_AHEAD=0',
    '--set', 'VICTORY_SHOW_AFTER=1', '--set', 'VICTORY_INDIRECT_BATCH=2',
    '--set', 'VICTORY_CARD_BUFFERS_MIN_KB=1024', '--set', 'VICTORY_PSO_SERIAL=1',
    '--set', 'VICTORY_PIPELINE_WAIT_MS=500', '--set', 'VICTORY_SCREEN_WAIT_MS=10000',
    '--set', 'VICTORY_MENU_CONSOLE=series-s', '--set', 'VICTORY_MENU_RES=1080to1440',
    '--set', 'VICTORY_MENU_DLSS=off', '--set', 'VICTORY_MENU_FRAMEGEN=0',
    '--set', 'VICTORY_MENU_FPS=1000', '--set', 'VICTORY_FRAME_INTERVAL_MS=0', '--set', 'VICTORY_LOG=info'
)

$start = [System.Diagnostics.ProcessStartInfo]::new()
$start.FileName = $runtime
$start.Arguments = $arguments -join ' '
$start.WorkingDirectory = $root
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.Environment['VICTORY_GAME_DIR'] = Split-Path -Parent $GameExe
$start.Environment['VICTORY_CACHE_DIR'] = Join-Path $root 'runtime\cache'
$start.Environment['VICTORY_DATA_DIR'] = Join-Path $root 'runtime\data'
$start.Environment['VICTORY_MENU_FILE'] = Join-Path $root 'runtime\config\vanguard-nvidia.txt'
$start.Environment['VICTORY_MENU_PLAY'] = 'thinlto-safe'
$start.Environment['VICTORY_PIPELINE_WORKERS'] = '1'

$process = [System.Diagnostics.Process]::Start($start)
Write-Host "ThinLTO safe profile started (PID $($process.Id))." -ForegroundColor Green
