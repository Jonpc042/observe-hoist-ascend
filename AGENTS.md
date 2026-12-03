# Galactic Story — Repository Agent Instructions

## 1. Project Identity & Scope
- **Creative North Star:** [docs/vision.md](./docs/vision.md) (Jules Verne / "lite Jonaspunk" mechanical & exploration mod for *Vintage Story*).
- **Active Spec:** [docs/milestone-1.md](./docs/milestone-1.md) — **Tier 1 Pivoting Timber Derrick Crane** (`GalacticStoryCore`, single-block vanilla containers only, zero worldgen).
- **Mod Split Boundary:** `GalacticStoryCore` (`modid`: `galacticstorycore`) covers terrestrial engineering only. Lunar expansion / rocketry belongs in a separate downstream mod later.

## 2. Target Platform & Environment Truth
- **Vintage Story:** `1.22.7`
- **Target Framework:** `.NET 10` (`net10.0`)
- **Install Path Variable:** `$env:VINTAGE_STORY` (default `C:\Users\jonpc\AppData\Roaming\Vintagestory`)
- **Living Quirks Log:** [docs/vs-quirks.md](./docs/vs-quirks.md)

## 3. Anti-Hallucination & API Grounding Mandate
- **Never guess `VintagestoryAPI`, `VSSurvivalMod`, or `VSEssentials` types, signatures, or JSON fields.**
- Verify against `refs/vsapi`, `refs/vssurvivalmod`, `refs/vsessentialsmod`, or `$(VINTAGE_STORY)\VintagestoryAPI.xml` before writing code or JSON assets.
- Note that `refs/*` tracks the `stable` branch of Anego's GitHub repos and may slightly lag `1.22.7`; when in doubt, verify exact signatures against `$(VINTAGE_STORY)\VintagestoryAPI.xml` or the installed assemblies.

## 4. Verification Mandate
After any C# or asset edit:
1. Run `scripts/build.ps1` (builds solution + runs `GalacticStoryCore.Tests`).
2. Run `scripts/headless-smoke-test.ps1` (boots headless `VintagestoryServer.exe` `1.22.7` against isolated `.vs-test-data/headless-smoke`, checks `server-main.log` for `[GalacticStoryCore:SmokeTest] PASS` and zero mod/asset errors).
3. Activate `.agents/skills/vs-dev-loop/SKILL.md` for full build, test, log-reading, and client-launch procedures.

## 5. Companion Rules & Guides
- [.agents/rules/vs-api-grounding.md](./.agents/rules/vs-api-grounding.md)
- [.agents/rules/vs-assets-and-shapes.md](./.agents/rules/vs-assets-and-shapes.md)
- [.agents/rules/multi-agent-workflow.md](./.agents/rules/multi-agent-workflow.md)
