# Znake CPU/GPU first-divergence harness.
#
# Design: keep a single CPU-produced checkpoint as the common reference. For each
# tick k, clone that checkpoint twice, run exactly one tick on CPU and one on GPU,
# and diff the resulting worlds. The GPU run therefore always starts from the CPU
# reference state at k-1, so divergence cannot compound and the first divergent
# tick is unambiguous.
#
# Exit 0 = CPU/GPU parity held for every probed tick.
# Exit 1 = first divergence found (prints tick, entity and field).
# Exit 2 = setup/build/hardware error.
#
# This is diagnostic only. It does not modify simulation code.

[CmdletBinding()]
param(
    [string]$RepoRoot = "D:\znake-widget-trial\source",
    [string]$Adapter = "NVIDIA GeForce RTX 2060",
    [int]$BaseSteps = 12,
    [int]$ProbeTicks = 8,
    [uint32]$Seed = 20261127,
    [int]$Cast = 4,
    [int]$Square = 8,
    [string]$Spawn = "edge",
    [string]$WorkRoot = "C:\Users\and_v\AppData\Local\Temp\opencode\parity-harness"
)

$ErrorActionPreference = "Stop"
$stepSeconds = 0.08
$exe = Join-Path $RepoRoot "screensaver\out\ZnakeHeadless.exe"
$background = Join-Path $RepoRoot "screensaver\out\show-final.png"
if (!(Test-Path -LiteralPath $exe)) { Write-Error "Missing $exe. Run screensaver/build.ps1 -Headless first."; exit 2 }
if (!(Test-Path -LiteralPath $background)) { Write-Error "Missing $background."; exit 2 }
if (Test-Path -LiteralPath $WorkRoot) { Remove-Item -Recurse -Force -LiteralPath $WorkRoot }
New-Item -ItemType Directory -Force -Path $WorkRoot | Out-Null

function Run-Headless([string]$device, [string]$folder, [double]$seconds, [switch]$Resume) {
    $arguments = @("--simulation-device", $device, "--seconds", $seconds.ToString("0.######", [Globalization.CultureInfo]::InvariantCulture),
        "--no-replay", "--folder", $folder, "--background", $background)
    if ($Resume) { $arguments += "--resume" }
    else {
        $arguments += @("--cast", "$Cast", "--square", "$Square", "--spawn", $Spawn, "--seed", "$Seed")
    }
    if ($device -eq "gpu") { $arguments += @("--gpu-adapter", $Adapter) }
    $output = & $exe @arguments 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Host ($output | Out-String)
        throw "headless $device run failed with exit $LASTEXITCODE"
    }
}

function Clone-Run([string]$source, [string]$destination) {
    if (Test-Path -LiteralPath $destination) { Remove-Item -Recurse -Force -LiteralPath $destination }
    Copy-Item -Recurse -Force -LiteralPath $source -Destination $destination
}

function Read-World([string]$folder) {
    return (Get-Content -Raw -LiteralPath (Join-Path $folder "world.json") | ConvertFrom-Json).world
}

function Compare-World($cpu, $gpu, [string]$path = "") {
    $diffs = New-Object System.Collections.Generic.List[string]
    if ($null -eq $cpu -and $null -eq $gpu) { return $diffs }
    if ($null -eq $cpu -or $null -eq $gpu) {
        $diffs.Add("$path : CPU=$cpu GPU=$gpu"); return $diffs
    }
    if ($cpu -is [System.Management.Automation.PSCustomObject]) {
        $names = @($cpu.PSObject.Properties.Name) + @($gpu.PSObject.Properties.Name) | Sort-Object -Unique
        foreach ($name in $names) {
            if ($path -eq "" -and $name -eq "ShowLogOffset") { continue } # log byte offset is downstream of state
            foreach ($diff in (Compare-World $cpu.$name $gpu.$name "$path.$name")) { $diffs.Add($diff) }
        }
        return $diffs
    }
    if ($cpu -is [System.Array] -or $gpu -is [System.Array]) {
        $ca = @($cpu); $ga = @($gpu)
        if ($ca.Count -ne $ga.Count) { $diffs.Add("$path : count CPU=$($ca.Count) GPU=$($ga.Count)"); return $diffs }
        for ($i = 0; $i -lt $ca.Count; $i++) {
            foreach ($diff in (Compare-World $ca[$i] $ga[$i] "$path[$i]")) { $diffs.Add($diff) }
        }
        return $diffs
    }
    if ("$cpu" -ne "$gpu") { $diffs.Add("$path : CPU=$cpu GPU=$gpu") }
    return $diffs
}

Write-Host "Znake CPU/GPU first-divergence harness"
Write-Host "  repo=$RepoRoot adapter=$Adapter baseSteps=$BaseSteps probeTicks=$ProbeTicks seed=$Seed"
Write-Host "  work=$WorkRoot"

# 1. Common CPU reference checkpoint.
$common = Join-Path $WorkRoot "common-t$BaseSteps"
$baseSeconds = $BaseSteps * $stepSeconds
Run-Headless "cpu" $common $baseSeconds
Write-Host "  base checkpoint: t=$BaseSteps ticks=$((Read-World $common).Ticks) moves=$((Read-World $common).ShowMoves) rng=$((Read-World $common).RandomState)"

$firstDivergence = $null
for ($k = 1; $k -le $ProbeTicks; $k++) {
    $tick = $BaseSteps + $k
    $target = $tick * $stepSeconds
    $cpuDir = Join-Path $WorkRoot "cpu-t$tick"
    $gpuDir = Join-Path $WorkRoot "gpu-t$tick"
    Clone-Run $common $cpuDir
    Clone-Run $common $gpuDir

    $commonHash = (Get-FileHash -LiteralPath (Join-Path $common "world.json") -Algorithm SHA256).Hash
    $cpuStartHash = (Get-FileHash -LiteralPath (Join-Path $cpuDir "world.json") -Algorithm SHA256).Hash
    $gpuStartHash = (Get-FileHash -LiteralPath (Join-Path $gpuDir "world.json") -Algorithm SHA256).Hash
    if ($commonHash -ne $cpuStartHash -or $commonHash -ne $gpuStartHash) { throw "cloned starting states differ at t=$tick" }

    Run-Headless "cpu" $cpuDir $target -Resume
    Run-Headless "gpu" $gpuDir $target -Resume

    $cpuWorld = Read-World $cpuDir
    $gpuWorld = Read-World $gpuDir
    $diffs = Compare-World $cpuWorld $gpuWorld
    Write-Host ("  t={0}: CPU moves={1} rng={2} | GPU moves={3} rng={4} | diffs={5}" -f `
        $tick, $cpuWorld.ShowMoves, $cpuWorld.RandomState, $gpuWorld.ShowMoves, $gpuWorld.RandomState, $diffs.Count)

    if ($diffs.Count -gt 0) {
        $firstDivergence = [pscustomobject]@{ Tick = $tick; CpuDir = $cpuDir; GpuDir = $gpuDir; Diffs = $diffs }
        break
    }
    $common = $cpuDir # CPU and GPU agree, so either is a valid next reference.
}

if ($null -eq $firstDivergence) {
    Write-Host "PARITY OK: CPU and GPU agreed for $ProbeTicks tick(s) from t=$BaseSteps."
    exit 0
}

Write-Host ""
Write-Host "FIRST DIVERGENCE at tick $($firstDivergence.Tick)"
Write-Host "  CPU checkpoint: $($firstDivergence.CpuDir)"
Write-Host "  GPU checkpoint: $($firstDivergence.GpuDir)"
$limit = [Math]::Min(40, $firstDivergence.Diffs.Count)
for ($i = 0; $i -lt $limit; $i++) { Write-Host "  $($firstDivergence.Diffs[$i])" }
if ($firstDivergence.Diffs.Count -gt $limit) {
    Write-Host "  ... $($firstDivergence.Diffs.Count - $limit) more differing field(s)"
}
Write-Host ""
Write-Host "Interpretation: inspect .Snakes[*].Body/.Moves/.Heading first; those are gameplay decisions."
Write-Host "LayerOrder/RecentPath/Entering and ShowLogOffset are downstream or normalization artifacts."
exit 1
