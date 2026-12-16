# Creates the public Windows x64 ZIP without game content or user data.
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo 'scripts\launcher-wpf\ScarletVanguardLauncher.Wpf.csproj'
$runtime = Join-Path $repo 'bin\VanguardScarletX.exe'
$stableRuntime = Join-Path $repo 'runtime\vodka'
$readme = Join-Path $repo 'scripts\public-package-readme.txt'
$version = '0.3.5'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$stage = Join-Path $repo ("dist\.stage-scarlet-vanguard-" + $stamp)
$package = Join-Path $repo ("dist\ScarletVanguard-Launcher-v" + $version + "-win-x64.zip")

if (-not (Test-Path -LiteralPath $runtime)) { throw "runtime not found: $runtime" }
if (-not (Test-Path -LiteralPath (Join-Path $stableRuntime 'vodka.exe'))) { throw "stable runtime not found: $stableRuntime" }
if (-not (Test-Path -LiteralPath (Join-Path $stableRuntime 'D3D12\D3D12Core.dll'))) { throw "stable D3D12 runtime not found: $stableRuntime" }
New-Item -ItemType Directory -Path (Join-Path $stage 'bin') -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $stage 'assets\branding') -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $stage 'runtime\vodka') -Force | Out-Null

# Standalone launcher: no separately installed .NET Desktop Runtime required.
& dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true --nologo -o (Join-Path $stage 'bin')
if ($LASTEXITCODE -ne 0) { throw "dotnet publish exited $LASTEXITCODE" }
Get-ChildItem -LiteralPath $stage -Recurse -Filter '*.pdb' | Remove-Item -Force

Copy-Item -LiteralPath $runtime -Destination (Join-Path $stage 'bin\VanguardScarletX.exe') -Force
Copy-Item -LiteralPath (Join-Path $stableRuntime 'vodka.exe') -Destination (Join-Path $stage 'runtime\vodka\vodka.exe') -Force
Copy-Item -LiteralPath (Join-Path $stableRuntime 'bindings.ini') -Destination (Join-Path $stage 'runtime\vodka\bindings.ini') -Force
Copy-Item -LiteralPath (Join-Path $stableRuntime 'D3D12') -Destination (Join-Path $stage 'runtime\vodka\D3D12') -Recurse -Force
foreach ($folder in @('shader-replace')) {
    $source = Join-Path $stableRuntime $folder
    if (Test-Path -LiteralPath $source) { Copy-Item -LiteralPath $source -Destination (Join-Path (Join-Path $stage 'runtime\vodka') $folder) -Recurse -Force }
}
Get-ChildItem -LiteralPath $stableRuntime -File -Filter 'LICENSE*' | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path (Join-Path $stage 'runtime\vodka') $_.Name) -Force }
Copy-Item -LiteralPath $readme -Destination (Join-Path $stage 'README.txt') -Force
Copy-Item -LiteralPath (Join-Path $repo 'src\victory-fork\LICENSE') -Destination (Join-Path $stage 'LICENSE-Victory') -Force
Copy-Item -LiteralPath (Join-Path $repo 'assets\branding\scarlet-vanguard-banner.png') -Destination (Join-Path $stage 'assets\branding\scarlet-vanguard-banner.png') -Force

New-Item -ItemType Directory -Path (Split-Path -Parent $package) -Force | Out-Null
if (Test-Path -LiteralPath $package) { Remove-Item -LiteralPath $package -Force }
& tar.exe -a -c -f $package -C $stage .
if ($LASTEXITCODE -ne 0) { throw "tar.exe exited $LASTEXITCODE" }
Write-Output "PACKAGE=$package"
Write-Output "BYTES=$((Get-Item -LiteralPath $package).Length)"
Write-Output "SHA256=$((Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash)"
