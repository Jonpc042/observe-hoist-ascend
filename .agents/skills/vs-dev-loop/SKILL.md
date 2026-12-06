---
name: vs-dev-loop
description: >-
  Runbook for building ObserveHoistAscend.sln (Naturalia, Mechanica, Astronautica),
  executing Tier 1 unit tests, running the autonomous Vintage Story 1.22.7 headless
  server smoke tests, inspecting logs, refreshing local VS reference repos, and
  launching the isolated dev client. Use this skill whenever building, testing,
  debugging, or verifying changes.
---

# Vintage Story Dev & Autonomous Test Loop

Use this workflow after editing C# code or JSON/shape assets in `src/Naturalia`, `src/Mechanica`, or `src/Astronautica`.

> **Windows Sandbox Note:** Commands that access `C:\Users\jonpc\AppData\Roaming\Vintagestory`, NuGet caches, GitHub, or launch `VintagestoryServer.exe` / `Vintagestory.exe` require `BypassSandbox: true` when invoked by an agent.

## 1. Build & Tier 1 Unit Tests
Builds `ObserveHoistAscend.sln` (`Debug`) and runs all 3 unit test suites (`Naturalia.Tests`, `Mechanica.Tests`, `Astronautica.Tests`):

```powershell
powershell -ExecutionPolicy Bypass -File scripts/build.ps1
```

- Pass `-Mod naturalia|mechanica|astronautica` to test a single mod, `-Configuration Release` for release builds, or `-SkipTests` to build only.
- Unpacked built mods land at `src/<Mod>/bin/Debug/Mods/<modid>/`.

## 2. Tier 2 Headless Server Smoke Test (Autonomous)
Builds `Debug` (unless `-SkipBuild`), stages isolated mod folders under `.vs-test-data/staged-mods/`, and runs `VintagestoryServer.exe` `1.22.7` with `VS_SMOKE_TEST_TARGET=<profile>`:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/headless-smoke-test.ps1 -Profile all
```

- `-Profile all` runs 3 sequential isolation passes:
  1. `naturalia` standalone (proves zero hidden dependency on `mechanica`/`astronautica`)
  2. `mechanica` standalone (proves zero hidden dependency on `naturalia`/`astronautica`)
  3. `astronautica` full stack (`naturalia` + `mechanica` + `astronautica`)
- Pass `-Profile naturalia|mechanica|astronautica` to target a single pass, `-TimeoutSeconds` (default `120`), or `-Port` (default `42425`).
- Inspect logs directly per profile if a failure occurs:
  - `.vs-test-data\headless-smoke-<profile>\Logs\server-main.log`
  - `.vs-test-data\headless-smoke-<profile>\Logs\server-debug.log`
  - `.vs-test-data\headless-smoke-<profile>\Logs\smoke-stdout.log` / `smoke-stderr.log`

## 3. Tier 3 Isolated Dev Client (Visual & Control Verification)
Builds `Debug` and launches `Vintagestory.exe` with an isolated `--dataPath` (`.vs-test-data\client-dev`) and staged mods:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/launch-client.ps1 -Profile all
```

- Pass `-Profile all|naturalia|mechanica|interop` (`interop` loads `naturalia` + `mechanica` without `astronautica`).
- After testing in-game, inspect `.vs-test-data\client-dev\Logs\client-main.log` for shape, texture, or rendering warnings.

## 4. Release Packaging (`CakeBuild`)
Validates JSON across selected mods and creates standalone `.zip` releases under `Releases/`:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

- Pass `--mod=naturalia|mechanica|astronautica` to package a single mod.

## 5. Refresh Official Reference Repos (`refs/`)
Clones or updates shallow checkouts of `anegostudios/vsapi`, `vssurvivalmod`, and `vsessentialsmod` (`stable` branch):

```powershell
powershell -ExecutionPolicy Bypass -File scripts/update-refs.ps1
```

- Remember: `refs/` tracks `stable` and may slightly lag `1.22.7`; verify exact signatures against `$env:VINTAGE_STORY\VintagestoryAPI.xml`.
