[CmdletBinding()]
param(
    [switch]$SkipBuild,
    [int]$TimeoutSeconds = 120,
    [int]$Port = 42425
)

$ErrorActionPreference = "Stop"

if (-not $env:VINTAGE_STORY) {
    $env:VINTAGE_STORY = Join-Path $env:APPDATA "Vintagestory"
}

$ServerExe = Join-Path $env:VINTAGE_STORY "VintagestoryServer.exe"
if (-not (Test-Path $ServerExe)) {
    throw "VintagestoryServer.exe not found at $ServerExe"
}

$RepoRoot = Split-Path -Parent $PSScriptRoot

if (-not $SkipBuild) {
    & (Join-Path $PSScriptRoot "build.ps1") -Configuration "Debug" -SkipTests
}

$ModSearchPath = Join-Path $RepoRoot "GalacticStoryCore\bin\Debug\Mods"
$ModInfoPath = Join-Path $ModSearchPath "mod\modinfo.json"
if (-not (Test-Path $ModInfoPath)) {
    throw "Built mod not found at $ModInfoPath"
}

$DataPath = Join-Path $RepoRoot ".vs-test-data\headless-smoke"
$LogPath = Join-Path $DataPath "Logs"
New-Item -ItemType Directory -Path $DataPath -Force | Out-Null
New-Item -ItemType Directory -Path $LogPath -Force | Out-Null

# Remove previous logs so assertions only inspect the current run
Get-ChildItem -Path $LogPath -Filter "server-*.log" -ErrorAction SilentlyContinue | Remove-Item -Force
$StdOutLog = Join-Path $LogPath "smoke-stdout.log"
$StdErrLog = Join-Path $LogPath "smoke-stderr.log"
Remove-Item $StdOutLog, $StdErrLog -ErrorAction SilentlyContinue

$ServerConfigPath = Join-Path $DataPath "serverconfig.json"
if (-not (Test-Path $ServerConfigPath)) {
    Write-Host "[smoke] Generating isolated serverconfig.json..."
    & $ServerExe --dataPath "$DataPath" --genconfig | Out-Null
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $ServerConfigPath)) {
        throw "Failed to generate serverconfig.json via VintagestoryServer.exe --genconfig"
    }

    $cfg = Get-Content $ServerConfigPath -Raw | ConvertFrom-Json
    $cfg.AdvertiseServer = $false
    $cfg.VerifyPlayerAuth = $false
    $cfg.MaxClients = 1
    $cfg.Port = $Port
    $cfg.ServerName = "GalacticStory Smoke Test"
    if ($null -ne $cfg.WorldConfig) {
        $cfg.WorldConfig.PlayStyle = "creativebuilding"
        $cfg.WorldConfig.WorldType = "superflat"
    }
    $cfg | ConvertTo-Json -Depth 10 | Set-Content -Path $ServerConfigPath -Encoding UTF8
}

$ServerArgs = @(
    "--dataPath", $DataPath,
    "--logPath", $LogPath,
    "--addModPath", $ModSearchPath,
    "--ip", "127.0.0.1",
    "--port", "$Port",
    "--maxclients", "1",
    "--reducedthreads"
)

Write-Host "[smoke] Launching headless VintagestoryServer.exe (timeout=${TimeoutSeconds}s, port=$Port)..."
$sw = [System.Diagnostics.Stopwatch]::StartNew()
$previousSmokeEnv = $env:GS_SMOKE_TEST
$proc = $null
$timedOut = $false

try {
    $env:GS_SMOKE_TEST = "1"
    $proc = Start-Process -FilePath $ServerExe `
        -ArgumentList $ServerArgs `
        -WorkingDirectory $env:VINTAGE_STORY `
        -RedirectStandardOutput $StdOutLog `
        -RedirectStandardError $StdErrLog `
        -NoNewWindow `
        -PassThru
    $null = $proc.Handle

    if (-not $proc.WaitForExit($TimeoutSeconds * 1000)) {
        $timedOut = $true
        Write-Warning "[smoke] Server exceeded ${TimeoutSeconds}s timeout; terminating process $($proc.Id)."
        Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
        $proc.WaitForExit()
    }
    else {
        $proc.WaitForExit()
    }
}
finally {
    if ($null -eq $previousSmokeEnv) {
        Remove-Item Env:GS_SMOKE_TEST -ErrorAction SilentlyContinue
    }
    else {
        $env:GS_SMOKE_TEST = $previousSmokeEnv
    }
}

$sw.Stop()
$durationSec = [Math]::Round($sw.Elapsed.TotalSeconds, 2)
$MainLog = Join-Path $LogPath "server-main.log"

if ($timedOut) {
    if (Test-Path $MainLog) {
        Write-Host "[smoke] Last 30 lines of server-main.log:"
        Get-Content $MainLog -Tail 30 | ForEach-Object { Write-Host "  $_" }
    }
    throw "Headless smoke test timed out after ${TimeoutSeconds}s."
}

if (-not (Test-Path $MainLog)) {
    throw "Expected log file not found: $MainLog"
}

$mainLines = Get-Content $MainLog
$passLines = $mainLines | Select-String -SimpleMatch "[GalacticStoryCore:SmokeTest] PASS"
$modErrorLines = $mainLines | Where-Object {
    ($_ -match '\[(Error|Fatal)\]') -and ($_ -match 'galacticstorycore|GalacticStoryCore|ModLoader|AssetManager')
}

$exitCode = $proc.ExitCode
Write-Host "[smoke] Server exited with code $exitCode in ${durationSec}s. Log: $MainLog"

if ($modErrorLines) {
    Write-Host "[smoke] Mod/Asset errors detected:"
    $modErrorLines | ForEach-Object { Write-Host "  $_" }
}

if (-not $passLines -or $modErrorLines -or $exitCode -ne 0) {
    Write-Host "[smoke] Last 30 lines of server-main.log:"
    $mainLines | Select-Object -Last 30 | ForEach-Object { Write-Host "  $_" }
    throw "Headless smoke test FAILED (passMarker=$($null -ne $passLines), exitCode=$exitCode)."
}

Write-Host "[smoke] PASS — galacticstorycore loaded cleanly and shut down in ${durationSec}s."
