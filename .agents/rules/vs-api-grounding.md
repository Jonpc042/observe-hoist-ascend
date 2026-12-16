# Vintage Story API Grounding and Architecture Rules

## 1. Verify Before Writing
- Inspect `refs/vsapi`, `refs/vssurvivalmod`, `refs/vsessentialsmod`, and `$(VINTAGE_STORY)\VintagestoryAPI.xml` before using any engine type, event, block behavior, entity seat, or `BlockEntity` attribute key.
- Never invent `Vintagestory.*` APIs, `ModSystem` hooks, or JSON asset properties from memory.
- If `refs/` is missing on a fresh clone, run `scripts/update-refs.ps1`.

## 2. Server-Authoritative and Multiplayer-Safe Design
- Keep gameplay state server-authoritative (crane/davit pose and Cargo, diving bell sealing/air, launch rail aim/fuse, rocket flight, field recording/station processing).
- Never mutate world blocks or container inventories on the client only. Sync state through entity watched attributes or network packets registered in `ModSystem.Start`.
- Handle `ICoreAPI.Side` (`EnumAppSide.Server` vs. `EnumAppSide.Client`) explicitly, and guard `ICoreClientAPI` code so dedicated servers never hit type-load failures or `NullReferenceException`.

## 3. Pure-C# Logic for Tier 1 Unit Testing
- Keep pure kinematic math, ballistics, lens-grinding rules, bounds/clamping (4-block jib range, 32-block depth limit), angle normalization, and grid-snap calculations in pure C# classes with no `ICoreClientAPI` or rendering dependencies so `dotnet test` runs them directly.

## 4. Acyclic Cross-Mod Boundaries
- `Naturalia` and `Mechanica` must stay standalone (`dependencies: { "game": "1.22.7" }`). Never add hard compile-time or `modinfo.json` dependencies between them.
- Gate optional `Naturalia` <-> `Mechanica` features with JSON patches using `"dependsOn": [{ "modid": "..." }]` and runtime `api.ModLoader.IsModEnabled("...")` checks.
- `Astronautica` may depend on `naturalia` and `mechanica` in `modinfo.json`. See `docs/vs-quirks.md` for the safe compile-only reference pattern so `modinfo.json` and `assets/` never overwrite downstream outputs.

## 5. Cargo Losslessness
- When lifting or placing Container Cargo (single Chest, Crate, Storage Vessel, Barrel), save and restore the full `BlockEntity` state (`TreeAttribute`) and block orientation/variant so items, perishables, and barrel liquids are never lost.
- Validate target placement on the server before clearing Suspended Cargo.
