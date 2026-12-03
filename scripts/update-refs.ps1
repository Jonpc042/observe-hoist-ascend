[CmdletBinding()]
param(
    [string]$Branch = "stable"
)

$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path -Parent $PSScriptRoot
$RefsDir = Join-Path $RepoRoot "refs"
if (-not (Test-Path $RefsDir)) {
    New-Item -ItemType Directory -Path $RefsDir | Out-Null
}

$Repos = @(
    @{ Name = "vsapi"; Url = "https://github.com/anegostudios/vsapi.git" },
    @{ Name = "vssurvivalmod"; Url = "https://github.com/anegostudios/vssurvivalmod.git" },
    @{ Name = "vsessentialsmod"; Url = "https://github.com/anegostudios/vsessentialsmod.git" }
)

foreach ($repo in $Repos) {
    $target = Join-Path $RefsDir $repo.Name
    if (Test-Path (Join-Path $target ".git")) {
        Write-Host "[update-refs] Updating $($repo.Name) ($Branch)..."
        git -C $target fetch --depth 1 origin $Branch
        if ($LASTEXITCODE -ne 0) { throw "git fetch failed for $($repo.Name)" }
        git -C $target checkout -B $Branch "origin/$Branch"
        if ($LASTEXITCODE -ne 0) { throw "git checkout failed for $($repo.Name)" }
    }
    else {
        Write-Host "[update-refs] Cloning $($repo.Name) ($Branch)..."
        git clone --depth 1 --branch $Branch $repo.Url $target
        if ($LASTEXITCODE -ne 0) { throw "git clone failed for $($repo.Name)" }
    }
}

Write-Host "[update-refs] Reference repositories ready in $RefsDir"
