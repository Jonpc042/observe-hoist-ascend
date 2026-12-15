# Shared Vanilla Cargo Fixes Architecture (`CargoFix`)

> **Status:** Permanent Architecture Standard
> **Glossary:** [Universal Glossary](./glossary.md) | **Cargo System:** [Cargo System Architecture](./cargo-system.md)

---

## 1. Purpose & Dual-Packaging Model

Fixes for vanilla *Vintage Story* stowed-container bugs (such as stowed crate control collisions, `Sprint`-key bulk transfer bugs, missing hover interaction help, and open-crate interior fill rendering) live in a single shared source module (`src/Shared/CargoFix/`) compiled into two independent mods:

1. **`CargoFix`** (`modid: cargofix`, `src/CargoFix/`) — Lightweight standalone Mod DB release depending **only** on `game: 1.22.7`.
2. **`Mechanica`** (`modid: mechanica`, `src/Mechanica/`) — Bundles and compiles the exact same shared source directly; `Mechanica` has **zero dependency** on `cargofix`.

### Strict Dependency Boundary
- `src/Shared/CargoFix/` must contain **zero** references to `Mechanica.*` types, assets, mod IDs, or network channels.
- Integration hooks needed by *Mechanica* (such as input suppression while operating a crane or pulling a Hand Cart, or triggering barrel ticks/GUI closes during atomic Cargo transfers) use **BCL-only delegates and dictionaries** in `api.ObjectCache`.

---

## 2. Vanilla Bugfixes vs. Vanilla Behavior Tweaks

| Category | Features | Standalone (`cargofix`) Default | `Mechanica` |
| :--- | :--- | :--- | :--- |
| **Objective Bugfixes** | Stowed crate `RMB`/`Shift+RMB`/`Ctrl+RMB`/`Ctrl+Shift+RMB` parity & food-eat collision fix; `Sprint`-key bulk fix; accurate hover `WorldInteraction` hints; open-crate fill rendering; ground-parity hover info text, GUIs, inherited sounds, & stowed container lid animations; detached empty container stacking/handbook cleanup (`"backpack"` attribute sanitization) | **Enabled (`true`)** | **Always Enabled (`true`)** |
| **Behavior Tweaks** | Boatable Barrels (`game:barrel` attachable to Sailboat `LStore1..4` / `RStore1..4` Cargo Slots, in-slot liquid transfers, stowed barrel GUI, recipe auto-unseal); Rotatable Stowed Cargo (player-relative 90° facing on attach) | **Opt-in (`false` in `ModConfig/cargofix.json`)** | **Always Enabled (`true`)** |

- Opt-in tweaks are **never** shipped as unconditional JSON patches in `CargoFix` or `Mechanica`. Instead, the elected runtime winner applies `CollectibleBehaviorBoatableBarrel` and boat slot `"barrel"` tags dynamically during `AssetsFinalize` *only* when the effective merged config enables them.

### Clean Uninstall Behavior by Default (Standalone `CargoFix`)
- **Rule:** All default-enabled bugfixes in standalone `CargoFix` must maintain **clean uninstall behavior**—leaving world saves and `ItemStack`s 100% vanilla-clean with zero custom persistent attributes or schema mutations, so uninstalling standalone `CargoFix` leaves zero lingering save artifacts.
- Any feature that persists custom attributes onto `ItemStack`s or modifies vanilla entity schemas (such as `EnableBoatableBarrels` or `EnableRotatableStowedCargo` with `ohaSlotRotY`) **must** be gated behind an opt-in tweak flag defaulting to `false` in standalone `CargoFix` (while defaulting to `true` in `Mechanica`, where clean uninstall is out of scope).
- Even when `EnableRotatableStowedCargo` is enabled, `ohaSlotRotY` is omitted at default `0°` facing and scrubbed automatically on detach, carrier death, or crane extraction so detached items stack cleanly with vanilla items.

---

## 3. Multi-Mod Co-Installation & Version Skew Design

1. **Zero C# Namespace / Type Collisions:**
   - `CargoFix.props` compiles `src/Shared/CargoFix/**/*.cs` into each assembly under a host-scoped namespace (`CARGOFIX_HOST_STANDALONE` -> `CargoFix.Runtime`, `CARGOFIX_HOST_MECHANICA` -> `Mechanica.EmbeddedCargoFix`).
   - All shared types are `internal`, preventing CLR symbol or cast conflicts across DLLs.

2. **Two-Phase Per-World Election & Capability Merge (`api.ObjectCache`):**
   - `StartPre` (`ExecuteOrder <= 0.10`): Every loaded host writes a candidate entry to `api.ObjectCache["oha.cargofix.candidates"]` using **only BCL primitives** (`Dictionary<string, object>` with `modId`, `patchVersion`, `protocolVersion`, `enableBoatableBarrels`).
   - `Start` (`ExecuteOrder > 0.10` or second-pass check — note VS runs all `StartPre` before any `Start`): Deterministic election selects the highest `patchVersion` (tie-breaking in favor of standalone `cargofix`). Effective tweak flags use **logical OR** across all candidates, so installing standalone (`false`) + *Mechanica* (`true`) runs one unified runtime with *Mechanica*'s tweaks enabled.
   - Only the elected winner registers the `"oha:cargofix"` network channel, client input/renderer, server ticks, and `AssetsFinalize` patches, and publishes BCL delegate hooks in `api.ObjectCache["oha.cargofix.activeRuntime"]`.

3. **Process-Global Harmony Ref-Counting (`AppDomain`):**
   - Harmony is process-global, while `ICoreAPI` is per-world/per-side (singleplayer runs both client & server `ICoreAPI` in one process).
   - `CargoFixHarmonyManager` tracks `{ harmonyId, patchVersion, refCount }` under `AppDomain.CurrentDomain` with a shared lock object.
   - Patches are applied on first acquire (or upgraded if a higher `patchVersion` arrives) and `UnpatchAll` runs **only when `refCount` returns to `0`** during `Dispose()`. Every Harmony patch checks an O(1) active-world flag in `api.ObjectCache` so unopted/vanilla servers are unaffected.

4. **Wire & Save-Data Forward Compatibility:**
   - Dedicated network channel `"oha:cargofix"` with strictly append-only message registration order and append-only Protobuf `[ProtoMember]` tags (`CargoFixConfigSyncPacket` #4 pushes the server's active `EnableStowedCrateControlFixes`, `EnableBoatableBarrels`, and `EnableRotatableStowedCargo` flags to joining clients on `PlayerNowPlaying` while preserving each client's local render preferences).
   - Stowed barrel state uses the neutral attribute key `"ohaBarrelTree"` with transparent read-fallback for legacy `"mechanicaBarrelTree"` saves.
