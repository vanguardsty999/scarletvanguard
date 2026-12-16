param(
    [int]$ProcessId = 0,
    [int]$Seconds = 10,
    [string]$OutputDirectory = "$PSScriptRoot\..\measurements\runtime"
)

$ErrorActionPreference = 'Stop'
if ($ProcessId -eq 0) {
    # The packaged Scarlet runtime is VanguardScarletX.exe; development
    # builds may still use victory.exe. Prefer either so a fresh capture does
    # not silently fail just because the launcher changed the executable name.
    $candidate = Get-Process VanguardScarletX, victory -ErrorAction SilentlyContinue |
        Sort-Object StartTime -Descending | Select-Object -First 1
    if ($null -eq $candidate) { throw 'Nenhum processo VanguardScarletX.exe ou victory.exe ativo.' }
    $ProcessId = $candidate.Id
}
$process = Get-Process -Id $ProcessId
$startCpu = $process.CPU
$start = Get-Date
$gpuStart = (Get-Counter '\GPU Engine(*)\Utilization Percentage' -ErrorAction SilentlyContinue).CounterSamples |
    Where-Object { $_.InstanceName -match "pid_$ProcessId`_" }
Start-Sleep -Seconds ([Math]::Max(1, $Seconds))
$process.Refresh()
$gpuEnd = (Get-Counter '\GPU Engine(*)\Utilization Percentage' -ErrorAction SilentlyContinue).CounterSamples |
    Where-Object { $_.InstanceName -match "pid_$ProcessId`_" }
$os = Get-CimInstance Win32_OperatingSystem
$byEngine = $gpuEnd | Group-Object InstanceName | ForEach-Object {
    [pscustomobject]@{
        engine = $_.Name
        utilizationPercent = [Math]::Round(($_.Group | Measure-Object CookedValue -Maximum).Maximum, 2)
    }
} | Sort-Object utilizationPercent -Descending
$modules = $process.Modules | Where-Object {
    $_.ModuleName -match 'd3d12|dxgi|nvngx|streamline|(^|\.)sl\.'
} | ForEach-Object { [pscustomobject]@{ name = $_.ModuleName; path = $_.FileName } }
$record = [ordered]@{
    collectedAt = (Get-Date).ToString('o')
    sampleSeconds = $Seconds
    process = [ordered]@{
        id = $process.Id; path = $process.Path; cpuSeconds = [Math]::Round($process.CPU - $startCpu, 3)
        threads = $process.Threads.Count; workingSetBytes = $process.WorkingSet64; privateBytes = $process.PrivateMemorySize64
    }
    system = [ordered]@{ freePhysicalMiB = [Math]::Round($os.FreePhysicalMemory / 1024); totalPhysicalMiB = [Math]::Round($os.TotalVisibleMemorySize / 1024) }
    gpuEngines = @($byEngine)
    graphicsModules = @($modules)
    scope = 'Metadata only: process counters and loaded graphics modules. No game code, assets, memory contents, keys, or network payloads are collected.'
}
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$file = Join-Path $OutputDirectory ("runtime-{0}-{1}.json" -f $process.Id, (Get-Date -Format 'yyyyMMdd-HHmmss'))
$record | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $file -Encoding utf8
Write-Output $file
