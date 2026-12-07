[CmdletBinding()]
param(
    [ValidateSet("all", "naturalia", "cargofix", "mechanica", "mechanica-with-cargofix", "interop")]
    [string]$Profile = "all",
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

$StageRoot = Join-Path $RepoRoot ".vs-test-data\staged-mods\client-$Profile"
if (Test-Path $StageRoot) {
    Remove-Item $StageRoot -Recurse -Force
}
New-Item -ItemType Directory -Path $StageRoot -Force | Out-Null

$ModsToStage = switch ($Profile) {
    "naturalia" { @(@("Naturalia", "naturalia")) }
    "cargofix" { @(@("CargoFix", "cargofix")) }
    "mechanica" { @(@("Mechanica", "mechanica")) }
    "mechanica-with-cargofix" { @(@("CargoFix", "cargofix"), @("Mechanica", "mechanica")) }
    "interop" { @(@("Naturalia", "naturalia"), @("Mechanica", "mechanica")) }
    default { @(@("Naturalia", "naturalia"), @("Mechanica", "mechanica"), @("Astronautica", "astronautica")) }
}

foreach ($entry in $ModsToStage) {
    $projName = $entry[0]
    $modId = $entry[1]
    $srcDir = Join-Path $RepoRoot "src\$projName\bin\Debug\Mods\$modId"
    if (-not (Test-Path (Join-Path $srcDir "modinfo.json"))) {
        throw "Built mod '$modId' not found at $srcDir"
    }
    $destDir = Join-Path $StageRoot $modId
    New-Item -ItemType Directory -Path $destDir -Force | Out-Null
    Copy-Item -Path (Join-Path $srcDir "*") -Destination $destDir -Recurse -Force
}

$DataPath = Join-Path $RepoRoot ".vs-test-data\client-dev"
$LogPath = Join-Path $DataPath "Logs"
New-Item -ItemType Directory -Path $DataPath -Force | Out-Null
New-Item -ItemType Directory -Path $LogPath -Force | Out-Null

Write-Host "[client] Launching Vintagestory.exe (profile=$Profile) with isolated dataPath=$DataPath"
Write-Host "[client] Staged mods path: $StageRoot"
Write-Host "[client] Client log will be written under: $LogPath\client-main.log"

Start-Process -FilePath $ClientExe `
    -ArgumentList @("--dataPath", $DataPath, "--addModPath", $StageRoot) `
    -WorkingDirectory $env:VINTAGE_STORY
