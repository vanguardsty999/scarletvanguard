# Build the Scarlet Vanguard DX12 port launcher.
# ASCII only: PowerShell 5.1 without BOM mangles accented characters.
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$source = Join-Path $repo 'scripts\launcher\ScarletVanguardLauncher.cs'
$out = Join-Path $repo 'ScarletVanguard-Launcher.exe'
$brand = Join-Path $repo 'assets\branding\scarlet-vanguard-banner.png'
$wpfProject = Join-Path $repo 'scripts\launcher-wpf\ScarletVanguardLauncher.Wpf.csproj'

if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }
if (-not (Test-Path -LiteralPath $source)) { throw "source not found: $source" }
New-Item -ItemType Directory -Path (Split-Path -Parent $out) -Force | Out-Null

$refs = @(
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Management.dll',
    '/r:System.Windows.Forms.dll'
)
& $csc /nologo /target:winexe /platform:x64 /optimize+ /out:$out @refs $source
if ($LASTEXITCODE -ne 0) { throw "csc.exe exited $LASTEXITCODE" }
if (-not (Test-Path -LiteralPath $brand)) { throw "brand asset not found: $brand" }
# Keep the legacy bin entry point in sync for existing shortcuts.
New-Item -ItemType Directory -Path (Join-Path $repo 'bin') -Force | Out-Null
Copy-Item -LiteralPath $out -Destination (Join-Path $repo 'bin\ScarletVanguard-Launcher.exe') -Force

# Publish the WPF shell over the legacy WinForms entry point. It remains
# framework-dependent on the installed .NET desktop runtime, not Java.
if (Test-Path -LiteralPath $wpfProject) {
    & dotnet publish $wpfProject -c Release --nologo --no-restore --self-contained false -o (Join-Path $repo 'bin')
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish exited $LASTEXITCODE" }
    # Existing desktop shortcuts target the repository root. Keep that entry
    # point on the WPF shell too, rather than leaving a stale WinForms copy.
    foreach ($name in @('ScarletVanguard-Launcher.exe', 'ScarletVanguard-Launcher.dll', 'ScarletVanguard-Launcher.deps.json', 'ScarletVanguard-Launcher.runtimeconfig.json', 'ScarletVanguard-Launcher.pdb')) {
        $published = Join-Path (Join-Path $repo 'bin') $name
        if (Test-Path -LiteralPath $published) { Copy-Item -LiteralPath $published -Destination (Join-Path $repo $name) -Force }
    }
}

# The launcher dispatches to the selected compatibility backend from the portable bin folder.
# It is built separately because Rust owns the emulator, but packaging keeps both artifacts
# together so a shortcut never accidentally starts a stale target\release binary.
$victory = Join-Path $repo 'src\victory-fork\target\release\VanguardScarletX.exe'
if (Test-Path -LiteralPath $victory) {
    try {
        Copy-Item -LiteralPath $victory -Destination (Join-Path $repo 'bin\VanguardScarletX.exe') -Force
        Write-Output "VICTORY=$(Join-Path $repo 'bin\VanguardScarletX.exe')"
    }
    catch {
        Write-Warning 'VanguardScarletX.exe is in use; keeping the active runtime binary.'
    }
}

$launcher = Join-Path $repo 'bin\ScarletVanguard-Launcher.exe'
$hash = (Get-FileHash -LiteralPath $launcher -Algorithm SHA256).Hash
Write-Output "LAUNCHER=$launcher"
Write-Output "BYTES=$((Get-Item -LiteralPath $launcher).Length)"
Write-Output "SHA256=$hash"
