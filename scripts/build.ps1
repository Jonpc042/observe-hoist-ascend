[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"

if (-not $env:VINTAGE_STORY) {
    $env:VINTAGE_STORY = Join-Path $env:APPDATA "Vintagestory"
}

if (-not (Test-Path $env:VINTAGE_STORY)) {
    throw "Vintage Story installation directory not found: $env:VINTAGE_STORY"
}

$RepoRoot = Split-Path -Parent $PSScriptRoot
$SlnPath = Join-Path $RepoRoot "GalacticStoryCore.sln"
$TestProjPath = Join-Path $RepoRoot "GalacticStoryCore.Tests\GalacticStoryCore.Tests.csproj"

Write-Host "[build] Building solution ($Configuration) with VINTAGE_STORY=$env:VINTAGE_STORY"
dotnet build $SlnPath -c $Configuration
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed with exit code $LASTEXITCODE"
}

if (-not $SkipTests) {
    Write-Host "[build] Running Tier 1 unit tests ($Configuration)..."
    dotnet test $TestProjPath -c $Configuration --no-build
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet test failed with exit code $LASTEXITCODE"
    }
}

Write-Host "[build] Build and tests succeeded."
