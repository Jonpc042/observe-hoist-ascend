# Observe. Hoist. Ascend. — Repository Agent Instructions

## 1. Project Identity & Scope
- **Trilogy Vision & North Star:** [docs/trilogy-vision.md](./docs/trilogy-vision.md) (Jules Verne / "lite Jonaspunk" trilogy for *Vintage Story*).
- **Four-Mod Solution (`ObserveHoistAscend.sln`):**
  1. **`Naturalia`** (`modid: naturalia`, `src/Naturalia/`) — **Standalone** field science, optics, physical recording media (wax tablets, notebooks/sketchbooks, Jonas Data Cylinders), clay assaying cupels, telescopes, and atmospheric/field telemetry. Depends only on `game: 1.22.7`.
  2. **`Mechanica`** (`modid: mechanica`, `src/Mechanica/`) — **Standalone** mechanical engineering, cranes, elevator cages, diving bells, hand carts, drilling rigs, and pressurized air systems. Depends only on `game: 1.22.7`. Bundles shared vanilla cargo fixes (`src/Shared/CargoFix/`).
  3. **`CargoFix`** (`modid: cargofix`, `src/CargoFix/`) — **Standalone** lightweight Mod DB release compiling `src/Shared/CargoFix/` with pure vanilla cargo bugfixes enabled by default (tweaks opt-in). Depends only on `game: 1.22.7`.
  4. **`Astronautica`** (`modid: astronautica`, `src/Astronautica/`) — **Capstone** rocketry and lunar spaceflight mod (`dependencies: { "game": "1.22.7", "naturalia": "0.1.0-dev", "mechanica": "0.1.0-dev" }`), starting with Bronze black-powder rockets and culminating in lunar expeditions.
- **Acyclic Dependency Rule:** `Naturalia`, `Mechanica`, and `CargoFix` must **never** list each other in `modinfo.json` `dependencies` or take compile-time dependencies on each other. Optional cross-mod features enabled when both `Naturalia` and `Mechanica` are present use native JSON patches (`"dependsOn": [{ "modid": "..." }]`) and runtime `api.ModLoader.IsModEnabled(...)`. `Mechanica` and `CargoFix` share source via `src/Shared/CargoFix/` and deduplicate at runtime without hard dependencies.
- **Permanent Architecture Standards:**
  - [docs/architecture/glossary.md](./docs/architecture/glossary.md)
  - [docs/architecture/cargo-system.md](./docs/architecture/cargo-system.md)
  - [docs/architecture/shared-vanilla-fixes.md](./docs/architecture/shared-vanilla-fixes.md)
- **Per-Mod Roadmaps & Specs:**
  - [docs/naturalia/roadmap.md](./docs/naturalia/roadmap.md)
  - [docs/mechanica/roadmap.md](./docs/mechanica/roadmap.md)
  - [docs/astronautica/roadmap.md](./docs/astronautica/roadmap.md)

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
1. Run `scripts/build.ps1` (builds `ObserveHoistAscend.sln` + runs `Naturalia.Tests`, `Mechanica.Tests`, `CargoFix.Tests`, and `Astronautica.Tests`).
2. Run `scripts/headless-smoke-test.ps1 -Profile all` (boots headless `VintagestoryServer.exe` `1.22.7` across `naturalia`, `cargofix`, `mechanica`, `mechanica-with-cargofix`, and `astronautica`, verifying `[<Mod>:SmokeTest] PASS` and zero mod/asset errors).
3. Activate `.agents/skills/vs-dev-loop/SKILL.md` for full build, test, log-reading, and client-launch procedures.

## 5. Vanilla Convention Alignment
- When introducing a **new reusable gameplay asset** (handheld tool/item, container, workstation, wearable, projectile, or interactive placeable), activate `.agents/skills/vs-conventions/SKILL.md` and apply the matching sheet in `docs/conventions/` as baseline defaults (active spec overrides always win).
- Do not invent new convention sheets for one-off hero contraptions or simple crafting intermediates; borrow relevant traits from existing sheets instead.
- If a reusable archetype has no sheet yet, follow the skill's audit procedure to draft a `Status: Draft` sheet (<80 lines) from 2–3 `1.22.7` vanilla counterparts (`$(VINTAGE_STORY)\assets\survival\` + `refs/vssurvivalmod`) and flag it in your summary for user review.

## 6. Companion Guides (Read On Demand)
The `.agents/rules/*.md` files below are reference guides read on demand rather than auto-injected into every turn:
- [.agents/rules/vs-api-grounding.md](./.agents/rules/vs-api-grounding.md)
- [.agents/rules/vs-assets-and-shapes.md](./.agents/rules/vs-assets-and-shapes.md)
- [.agents/rules/multi-agent-workflow.md](./.agents/rules/multi-agent-workflow.md)
