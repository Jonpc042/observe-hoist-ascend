[CmdletBinding()]
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",
    [ValidateSet("all", "naturalia", "mechanica", "cargofix", "astronautica")]
    [string]$Mod = "all",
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
$SlnPath = Join-Path $RepoRoot "ObserveHoistAscend.sln"

Write-Host "[build] Building solution ($Configuration) with VINTAGE_STORY=$env:VINTAGE_STORY"
dotnet build $SlnPath -c $Configuration
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed with exit code $LASTEXITCODE"
}

if (-not $SkipTests) {
    $TestProjects = switch ($Mod) {
        "naturalia" { @("tests\Naturalia.Tests\Naturalia.Tests.csproj") }
        "mechanica" { @("tests\Mechanica.Tests\Mechanica.Tests.csproj") }
        "cargofix" { @("tests\CargoFix.Tests\CargoFix.Tests.csproj") }
        "astronautica" { @("tests\Astronautica.Tests\Astronautica.Tests.csproj") }
        default {
            @(
                "tests\Naturalia.Tests\Naturalia.Tests.csproj",
                "tests\Mechanica.Tests\Mechanica.Tests.csproj",
                "tests\CargoFix.Tests\CargoFix.Tests.csproj",
                "tests\Astronautica.Tests\Astronautica.Tests.csproj"
            )
        }
    }

    foreach ($relProj in $TestProjects) {
        $projPath = Join-Path $RepoRoot $relProj
        Write-Host "[build] Running Tier 1 unit tests ($Configuration): $relProj..."
        dotnet test $projPath -c $Configuration --no-build
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet test failed for $relProj with exit code $LASTEXITCODE"
        }
    }
}

Write-Host "[build] Build and tests succeeded."
