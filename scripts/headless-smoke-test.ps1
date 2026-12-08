[CmdletBinding()]
param(
    [ValidateSet("all", "naturalia", "cargofix", "mechanica", "mechanica-with-cargofix", "astronautica")]
    [string]$Profile = "all",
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

function Copy-BuiltModToStage {
    param(
        [string]$ProjectDirName,
        [string]$ModId,
        [string]$StageRoot
    )

    $BuiltModDir = Join-Path $RepoRoot "src\$ProjectDirName\bin\Debug\Mods\$ModId"
    $ModInfoPath = Join-Path $BuiltModDir "modinfo.json"
    if (-not (Test-Path $ModInfoPath)) {
        throw "Built mod '$ModId' not found at $ModInfoPath"
    }

    $DestDir = Join-Path $StageRoot $ModId
    New-Item -ItemType Directory -Path $DestDir -Force | Out-Null
    Copy-Item -Path (Join-Path $BuiltModDir "*") -Destination $DestDir -Recurse -Force
}

function Invoke-SmokeProfile {
    param(
        [string]$TargetProfile,
        [int]$ProfilePort
    )

    $StageRoot = Join-Path $RepoRoot ".vs-test-data\staged-mods\smoke-$TargetProfile"
    if (Test-Path $StageRoot) {
        Remove-Item $StageRoot -Recurse -Force
    }
    New-Item -ItemType Directory -Path $StageRoot -Force | Out-Null

    switch ($TargetProfile) {
        "naturalia" {
            Copy-BuiltModToStage -ProjectDirName "Naturalia" -ModId "naturalia" -StageRoot $StageRoot
            $smokeTargetMod = "naturalia"
            $expectedMarker = "[Naturalia:SmokeTest] PASS"
            $errorPattern = "naturalia|Naturalia|ModLoader|AssetManager"
        }
        "cargofix" {
            Copy-BuiltModToStage -ProjectDirName "CargoFix" -ModId "cargofix" -StageRoot $StageRoot
            $smokeTargetMod = "cargofix"
            $expectedMarker = "[CargoFix:SmokeTest] PASS"
            $errorPattern = "cargofix|CargoFix|ModLoader|AssetManager"
        }
        "mechanica" {
            Copy-BuiltModToStage -ProjectDirName "Mechanica" -ModId "mechanica" -StageRoot $StageRoot
            $smokeTargetMod = "mechanica"
            $expectedMarker = "[Mechanica:SmokeTest] PASS"
            $errorPattern = "mechanica|Mechanica|ModLoader|AssetManager"
        }
        "mechanica-with-cargofix" {
            Copy-BuiltModToStage -ProjectDirName "CargoFix" -ModId "cargofix" -StageRoot $StageRoot
            Copy-BuiltModToStage -ProjectDirName "Mechanica" -ModId "mechanica" -StageRoot $StageRoot
            $smokeTargetMod = "mechanica"
            $expectedMarker = "[Mechanica:SmokeTest] PASS"
            $errorPattern = "cargofix|CargoFix|mechanica|Mechanica|ModLoader|AssetManager"
        }
        "astronautica" {
            Copy-BuiltModToStage -ProjectDirName "Naturalia" -ModId "naturalia" -StageRoot $StageRoot
            Copy-BuiltModToStage -ProjectDirName "Mechanica" -ModId "mechanica" -StageRoot $StageRoot
            Copy-BuiltModToStage -ProjectDirName "Astronautica" -ModId "astronautica" -StageRoot $StageRoot
            $smokeTargetMod = "astronautica"
            $expectedMarker = "[Astronautica:SmokeTest] PASS"
            $errorPattern = "naturalia|Naturalia|mechanica|Mechanica|astronautica|Astronautica|ModLoader|AssetManager"
        }
        default {
            throw "Unsupported smoke profile: $TargetProfile"
        }
    }

    $DataPath = Join-Path $RepoRoot ".vs-test-data\headless-smoke-$TargetProfile"
    $LogPath = Join-Path $DataPath "Logs"
    New-Item -ItemType Directory -Path $DataPath -Force | Out-Null
    New-Item -ItemType Directory -Path $LogPath -Force | Out-Null

    Get-ChildItem -Path $LogPath -Filter "server-*.log" -ErrorAction SilentlyContinue | Remove-Item -Force
    $StdOutLog = Join-Path $LogPath "smoke-stdout.log"
    $StdErrLog = Join-Path $LogPath "smoke-stderr.log"
    Remove-Item $StdOutLog, $StdErrLog -ErrorAction SilentlyContinue

    if ($TargetProfile -eq "cargofix" -or $TargetProfile -eq "mechanica-with-cargofix") {
        $smokeCargoFixCfg = Join-Path $DataPath "ModConfig\cargofix.json"
        if (Test-Path $smokeCargoFixCfg) {
            Remove-Item $smokeCargoFixCfg -Force
        }
    }

    $ServerConfigPath = Join-Path $DataPath "serverconfig.json"
    if (-not (Test-Path $ServerConfigPath)) {
        Write-Host "[smoke:$TargetProfile] Generating isolated serverconfig.json..."
        & $ServerExe --dataPath "$DataPath" --genconfig | Out-Null
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path $ServerConfigPath)) {
            throw "Failed to generate serverconfig.json via VintagestoryServer.exe --genconfig"
        }

        $cfg = Get-Content $ServerConfigPath -Raw | ConvertFrom-Json
        $cfg.AdvertiseServer = $false
        $cfg.VerifyPlayerAuth = $false
        $cfg.MaxClients = 1
        $cfg.Port = $ProfilePort
        $cfg.ServerName = "ObserveHoistAscend Smoke ($TargetProfile)"
        if ($null -ne $cfg.WorldConfig) {
            $cfg.WorldConfig.PlayStyle = "creativebuilding"
            $cfg.WorldConfig.WorldType = "superflat"
        }
        $cfg | ConvertTo-Json -Depth 10 | Set-Content -Path $ServerConfigPath -Encoding UTF8
    }

    $ServerArgs = @(
        "--dataPath", $DataPath,
        "--logPath", $LogPath,
        "--addModPath", $StageRoot,
        "--ip", "127.0.0.1",
        "--port", "$ProfilePort",
        "--maxclients", "1",
        "--reducedthreads"
    )

    Write-Host "[smoke:$TargetProfile] Launching headless VintagestoryServer.exe (timeout=${TimeoutSeconds}s, port=$ProfilePort)..."
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $previousSmokeTarget = $env:VS_SMOKE_TEST_TARGET
    $proc = $null
    $timedOut = $false

    try {
        $env:VS_SMOKE_TEST_TARGET = $smokeTargetMod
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
            Write-Warning "[smoke:$TargetProfile] Server exceeded ${TimeoutSeconds}s timeout; terminating process $($proc.Id)."
            Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
            $proc.WaitForExit()
        }
        else {
            $proc.WaitForExit()
        }
    }
    finally {
        if ($null -eq $previousSmokeTarget) {
            Remove-Item Env:VS_SMOKE_TEST_TARGET -ErrorAction SilentlyContinue
        }
        else {
            $env:VS_SMOKE_TEST_TARGET = $previousSmokeTarget
        }
    }

    $sw.Stop()
    $durationSec = [Math]::Round($sw.Elapsed.TotalSeconds, 2)
    $MainLog = Join-Path $LogPath "server-main.log"

    if ($timedOut) {
        if (Test-Path $MainLog) {
            Write-Host "[smoke:$TargetProfile] Last 30 lines of server-main.log:"
            Get-Content $MainLog -Tail 30 | ForEach-Object { Write-Host "  $_" }
        }
        throw "Headless smoke test ($TargetProfile) timed out after ${TimeoutSeconds}s."
    }

    if (-not (Test-Path $MainLog)) {
        throw "Expected log file not found: $MainLog"
    }

    $mainLines = Get-Content $MainLog
    $passLines = $mainLines | Select-String -SimpleMatch $expectedMarker
    $modErrorLines = $mainLines | Where-Object {
        ($_ -match '\[(Error|Fatal)\]') -and ($_ -match $errorPattern)
    }

    $exitCode = $proc.ExitCode
    Write-Host "[smoke:$TargetProfile] Server exited with code $exitCode in ${durationSec}s. Log: $MainLog"

    if ($modErrorLines) {
        Write-Host "[smoke:$TargetProfile] Mod/Asset errors detected:"
        $modErrorLines | ForEach-Object { Write-Host "  $_" }
    }

    if (-not $passLines -or $modErrorLines -or $exitCode -ne 0) {
        Write-Host "[smoke:$TargetProfile] Last 30 lines of server-main.log:"
        $mainLines | Select-Object -Last 30 | ForEach-Object { Write-Host "  $_" }
        throw "Headless smoke test ($TargetProfile) FAILED (passMarker=$($null -ne $passLines), exitCode=$exitCode)."
    }

    Write-Host "[smoke:$TargetProfile] PASS — loaded cleanly and shut down in ${durationSec}s."
}

$ProfilesToRun = if ($Profile -eq "all") {
    @("naturalia", "cargofix", "mechanica", "mechanica-with-cargofix", "astronautica")
}
else {
    @($Profile)
}

for ($i = 0; $i -lt $ProfilesToRun.Count; $i++) {
    Invoke-SmokeProfile -TargetProfile $ProfilesToRun[$i] -ProfilePort ($Port + $i)
}

Write-Host "[smoke] ALL PROFILES PASSED ($($ProfilesToRun -join ', '))."
