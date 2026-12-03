---
name: vs-dev-loop
description: >-
  Runbook for building GalacticStoryCore, executing pure-C# unit tests, running
  the autonomous Vintage Story 1.22.7 headless server smoke test, inspecting
  logs, refreshing local VS reference repos, and launching the isolated dev client.
  Use this skill whenever building, testing, debugging, or verifying changes.
---

# Vintage Story Dev & Autonomous Test Loop

Use this workflow after editing C# code or JSON/shape assets in `GalacticStoryCore`.

> **Windows Sandbox Note:** Commands that access `C:\Users\jonpc\AppData\Roaming\Vintagestory`, NuGet caches, GitHub, or launch `VintagestoryServer.exe` / `Vintagestory.exe` require `BypassSandbox: true` when invoked by an agent.

## 1. Build & Tier 1 Unit Tests
Builds `GalacticStoryCore.sln` (`Debug`) and runs `GalacticStoryCore.Tests`:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/build.ps1
```

- Pass `-Configuration Release` for release builds, or `-SkipTests` to build only.
- Output unpacked mod lands at `GalacticStoryCore\bin\Debug\Mods\mod\`.

## 2. Tier 2 Headless Server Smoke Test (Autonomous)
Builds `Debug` (unless `-SkipBuild`), boots `VintagestoryServer.exe` `1.22.7` against isolated `.vs-test-data\headless-smoke`, loads `galacticstorycore` via `--addModPath`, triggers the debug smoke-test hook (`GS_SMOKE_TEST=1`), asserts clean shutdown + zero mod/asset errors:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/headless-smoke-test.ps1
```

- Default timeout is `120` seconds (`-TimeoutSeconds`) on port `42425` (`-Port`).
- Inspect logs directly if a failure occurs:
  - `.vs-test-data\headless-smoke\Logs\server-main.log`
  - `.vs-test-data\headless-smoke\Logs\server-debug.log`
  - `.vs-test-data\headless-smoke\Logs\smoke-stdout.log` / `smoke-stderr.log`

## 3. Tier 3 Isolated Dev Client (Visual & Control Verification)
Builds `Debug` and launches `Vintagestory.exe` with an isolated `--dataPath` (`.vs-test-data\client-dev`) so your personal saves and mod folder are untouched:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/launch-client.ps1
```

- After testing in-game, inspect `.vs-test-data\client-dev\Logs\client-main.log` for shape, texture, or rendering warnings.

## 4. Refresh Official Reference Repos (`refs/`)
Clones or updates shallow checkouts of `anegostudios/vsapi`, `vssurvivalmod`, and `vsessentialsmod` (`stable` branch):

```powershell
powershell -ExecutionPolicy Bypass -File scripts/update-refs.ps1
```

- Remember: `refs/` tracks `stable` and may slightly lag `1.22.7`; verify exact signatures against `$env:VINTAGE_STORY\VintagestoryAPI.xml`.
