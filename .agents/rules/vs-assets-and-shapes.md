# Vintage Story Assets, Shapes, and JSON Rules

## 1. Domain and Layout
- Mod assets live under `src/<Mod>/assets/<modid>/` (`naturalia`, `mechanica`, `astronautica`, `cargofix`).
- Keep each `<Mod>.csproj` copying `assets\**\*` (`PreserveNewest`) into `bin\$(Configuration)\Mods\<modid>` so `--addModPath` loads each mod self-contained.
- Update `src/<Mod>/assets/<modid>/lang/en.json` whenever adding blocks, entities, items, or handbook entries.

## 2. Shape and Asset Conventions
- Before authoring a block/entity/item/shape JSON, inspect working `1.22.7` examples in `$(VINTAGE_STORY)\assets\survival\` and C# behavior classes in `refs/vssurvivalmod` to match Vintage Story's schema, origins, rotation pivots, and textures.
- For reusable gameplay assets, follow `.agents/skills/vs-conventions/SKILL.md` and the matching sheet in `docs/conventions/`.
- Keep JSON valid (no trailing commas or non-standard syntax that breaks `Newtonsoft.Json` / `CakeBuild` `ValidateJsonTask`).
- For optional `Naturalia` <-> `Mechanica` patches, add `"dependsOn": [{ "modid": "<other>" }]` on every patch entry so standalone installs log zero asset warnings.

## 3. Zero-Warning Log Verification
- After adding or editing any JSON asset, shape, or texture, run `scripts/headless-smoke-test.ps1 -Profile all` and check `Logs/server-main.log` (and `client-main.log` after visual checks) for zero asset parse errors, missing texture warnings, or missing lang keys.
