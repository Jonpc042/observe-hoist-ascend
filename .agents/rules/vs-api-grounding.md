# Vintage Story API Grounding & Architecture Rules

## 1. Verify Before Writing
- Always inspect `refs/vsapi`, `refs/vssurvivalmod`, `refs/vsessentialsmod`, and `$(VINTAGE_STORY)\VintagestoryAPI.xml` before referencing any engine type, event, block behavior, entity seat, or `BlockEntity` attribute key.
- Never invent `Vintagestory.*` APIs, `ModSystem` lifecycle hooks, or JSON asset properties from memory.
- If `refs/` is missing on a fresh clone, run `scripts/update-refs.ps1`.

## 2. Server-Authoritative & Multiplayer-Safe Design
- Treat the **server as authoritative** for all gameplay state (e.g., crane/davit pose & payloads, diving bell sealing/air, launch rail aim/fuse, rocket flight, and field recording/station processing).
- Never mutate world blocks or container inventories on the client only. Sync state cleanly via entity watched attributes or explicit network packets registered in `ModSystem.Start`.
- Handle `ICoreAPI.Side` (`EnumAppSide.Server` vs `EnumAppSide.Client`) explicitly; guard client-only rendering/input APIs (`ICoreClientAPI`) so dedicated headless servers never fail type-loading or hit `NullReferenceException`.

## 3. Decoupled Pure-C# Logic for Tier 1 Unit Testing
- Keep pure kinematic math, ballistics, lens-grinding rules, bounds/clamping (e.g., 4-block jib range, 32-block depth limit), angle normalization, and grid-snap calculations in pure C# classes with zero `ICoreClientAPI`/rendering dependencies so per-mod test suites (`tests/Naturalia.Tests`, `tests/Mechanica.Tests`, `tests/Astronautica.Tests`) can test them directly with `dotnet test`.

## 4. Acyclic Cross-Mod Boundaries & Soft Compatibility
- `Naturalia` and `Mechanica` must remain 100% standalone (`dependencies: { "game": "1.22.7" }`). Never introduce hard compile-time or `modinfo.json` dependencies between them.
- Gate optional `Naturalia` ↔ `Mechanica` features using native JSON patches with `"dependsOn": [{ "modid": "..." }]` and runtime `api.ModLoader.IsModEnabled("...")` checks (plus lightweight `TreeAttribute` / reflection / shared contracts if needed).
- `Astronautica` may depend on both `naturalia` and `mechanica` in `modinfo.json`. When referencing `Naturalia` or `Mechanica` C# types from `Astronautica`, see `docs/vs-quirks.md` for the safe compile-only reference pattern so `modinfo.json` and `assets/` never overwrite downstream outputs.

## 5. Container Losslessness
- When lifting or placing containers (single Chest, Crate, Storage Vessel, Barrel), serialize and restore the full `BlockEntity` state (`TreeAttribute`) and block orientation/variant so items, perishables, and barrel liquids are never lost or corrupted.
- Always validate target placement on the server before clearing the suspended payload.
