# Vintage Story Assets, Shapes & JSON Rules

## 1. Domain & Layout
- All mod assets live under `GalacticStoryCore/assets/galacticstorycore/` (e.g., `blocktypes/`, `entities/`, `itemtypes/`, `recipes/`, `shapes/`, `textures/`, `lang/`).
- Keep `GalacticStoryCore/GalacticStoryCore.csproj` copying `assets\**\*` (`PreserveNewest`) into the output `Mods\mod` folder so `--addModPath` loads assets self-contained.
- Always update `GalacticStoryCore/assets/galacticstorycore/lang/en.json` whenever adding new blocks, entities, items, or handbook entries.

## 2. Shape & Asset Conventions
- Before authoring a new block/entity/item/shape JSON, inspect working `1.22.7` examples in `$(VINTAGE_STORY)\assets\survival\` (and C# behavior classes in `refs/vssurvivalmod`) to match Vintage Story's exact schema, coordinate origins, rotation pivots, and texture dictionary conventions.
- For reusable gameplay asset archetypes, follow `.agents/skills/vs-conventions/SKILL.md` and the matching sheet in `docs/conventions/`.
- Keep JSON strictly valid (no trailing commas or non-standard syntax that breaks `Newtonsoft.Json` / `CakeBuild` `ValidateJsonTask`).

## 3. Zero-Warning Log Verification
- After adding or modifying any JSON asset, shape, or texture, run `scripts/headless-smoke-test.ps1` and check `Logs/server-main.log` (and `client-main.log` after visual checks) to ensure zero asset parse errors, missing texture warnings, or missing lang keys.
