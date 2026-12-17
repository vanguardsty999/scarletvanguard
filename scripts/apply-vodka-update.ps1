param(
    [string]$TargetVersion = '0.7.7'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$runtime = Join-Path $root 'runtime\vodka'
$stage = Join-Path $root ("runtime\vodka-update-stage\v" + $TargetVersion + "\extracted")
$backupRoot = Join-Path $root 'runtime\vodka-update-backups'

foreach ($path in @($runtime, $stage, (Join-Path $stage 'vodka.exe'))) {
    if (-not (Test-Path -LiteralPath $path)) { throw "Arquivo necessário não encontrado: $path" }
}

while (Get-Process vodka, game_scarlett_master -ErrorAction SilentlyContinue) {
    Start-Sleep -Seconds 2
}

$reportedVersion = (& (Join-Path $stage 'vodka.exe') --version 2>&1 | Out-String).Trim()
if ($reportedVersion -notmatch "vodka $([regex]::Escape($TargetVersion))") {
    throw "O pacote preparado não é VODKA ${TargetVersion}: $reportedVersion"
}

$backup = Join-Path $backupRoot ("before-v" + $TargetVersion + "-" + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $backup -Force | Out-Null

# Backup only files supplied by the VODKA release. User state (data, cache,
# save-recovery and D3D12 runtimes) is intentionally neither moved nor removed.
Get-ChildItem -LiteralPath $stage -Force | ForEach-Object {
    $existing = Join-Path $runtime $_.Name
    if (Test-Path -LiteralPath $existing) {
        Copy-Item -LiteralPath $existing -Destination $backup -Recurse -Force
    }
}

Copy-Item -Path (Join-Path $stage '*') -Destination $runtime -Recurse -Force
$installedVersion = (& (Join-Path $runtime 'vodka.exe') --version 2>&1 | Out-String).Trim()
if ($installedVersion -notmatch "vodka $([regex]::Escape($TargetVersion))") {
    throw "A verificação após a cópia falhou: $installedVersion"
}

Set-Content -LiteralPath (Join-Path $backup 'UPDATE-SUCCESS.txt') -Value @(
    "Updated to: $installedVersion"
    "Backup: $backup"
    "Preserved: data, cache, save-recovery, D3D12"
) -Encoding utf8
Write-Output "Updated successfully: $installedVersion"
Write-Output "Backup: $backup"
