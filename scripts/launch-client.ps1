[CmdletBinding()]
param(
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"

if (-not $env:VINTAGE_STORY) {
    $env:VINTAGE_STORY = Join-Path $env:APPDATA "Vintagestory"
}

$ClientExe = Join-Path $env:VINTAGE_STORY "Vintagestory.exe"
if (-not (Test-Path $ClientExe)) {
    throw "Vintagestory.exe not found at $ClientExe"
}

$RepoRoot = Split-Path -Parent $PSScriptRoot

if (-not $SkipBuild) {
    & (Join-Path $PSScriptRoot "build.ps1") -Configuration "Debug" -SkipTests
}

$ModSearchPath = Join-Path $RepoRoot "GalacticStoryCore\bin\Debug\Mods"
$DataPath = Join-Path $RepoRoot ".vs-test-data\client-dev"
$LogPath = Join-Path $DataPath "Logs"
New-Item -ItemType Directory -Path $DataPath -Force | Out-Null
New-Item -ItemType Directory -Path $LogPath -Force | Out-Null

Write-Host "[client] Launching Vintagestory.exe with isolated dataPath=$DataPath"
Write-Host "[client] Client log will be written under: $LogPath\client-main.log"

Start-Process -FilePath $ClientExe `
    -ArgumentList @("--dataPath", $DataPath, "--addModPath", $ModSearchPath) `
    -WorkingDirectory $env:VINTAGE_STORY
