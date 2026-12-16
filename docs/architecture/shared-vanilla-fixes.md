# Shared Vanilla Cargo Fixes Architecture (`CargoFix`)

Permanent design for the shared `CargoFix` layer compiled into both `cargofix` and `mechanica`. Related: [glossary.md](./glossary.md) | [cargo-system.md](./cargo-system.md).

## 1. Purpose and Dual-Packaging Model

Fixes for vanilla *Vintage Story* stowed-container bugs (control collisions, `Sprint`-key bulk transfer bugs, missing hover hints, open-crate fill rendering, animations, and container stacking cleanup) live in one shared source folder (`src/Shared/CargoFix/`) compiled into two independent mods:

1. **`CargoFix`** (`modid: cargofix`, `src/CargoFix/`): Standalone Mod DB release depending only on `game: 1.22.7`.
2. **`Mechanica`** (`modid: mechanica`, `src/Mechanica/`): Compiles the same shared source directly with zero dependency on `cargofix`.

### Dependency Boundary
- `src/Shared/CargoFix/` must contain zero references to `Mechanica.*` types, assets, mod IDs, or network channels.
- Integration hooks needed by *Mechanica* (input suppression during crane or Hand Cart use, barrel ticks, GUI close during atomic Cargo transfers) use BCL-only delegates and dictionaries in `api.ObjectCache`.

## 2. Bugfixes vs. Opt-In Tweaks

| Category | Features | Standalone (`cargofix`) Default | `Mechanica` |
| :--- | :--- | :--- | :--- |
| **Bugfixes** | Stowed crate `RMB`/`Shift+RMB`/`Ctrl+RMB`/`Ctrl+Shift+RMB` controls and food-eat collision fix; `Sprint`-key bulk fix; hover `WorldInteraction` hints; open-crate fill rendering; placed-style hover info text, GUIs, sounds, and lid animations; empty `"backpack"` attribute cleanup on detach/death | Enabled (`true`) | Always Enabled (`true`) |
| **Behavior Tweaks** | Boatable Barrels (`game:barrel` attachable to Sailboat `LStore1..4` / `RStore1..4` Cargo Slots, in-slot liquid transfers, stowed barrel GUI, recipe auto-unseal); Rotatable Stowed Cargo (90-degree player-relative facing on attach) | Opt-in (`false` in `ModConfig/cargofix.json`) | Always Enabled (`true`) |

- Opt-in tweaks never ship as unconditional JSON patches in `CargoFix` or `Mechanica`. The elected runtime winner applies `CollectibleBehaviorBoatableBarrel` and boat slot `"barrel"` tags during `AssetsFinalize` only when the merged config enables them.

### Clean Uninstall Behavior (Standalone `CargoFix`)
- Default-enabled bugfixes in standalone `CargoFix` must keep world saves and `ItemStack`s vanilla-clean (no custom persistent attributes or schema edits) so uninstalling leaves no save artifacts.
- Any feature that persists custom attributes onto `ItemStack`s or alters vanilla entity schemas (`EnableBoatableBarrels`, or `EnableRotatableStowedCargo` with `ohaSlotRotY`) must stay behind an opt-in flag defaulting to `false` in standalone `CargoFix` (and `true` in `Mechanica`).
- Even with `EnableRotatableStowedCargo` enabled, `ohaSlotRotY` is omitted at `0°` facing and stripped on detach, carrier death, or crane lift so detached items stack with vanilla items.

## 3. Co-Installation and Version Skew

1. **No C# Namespace/Type Collisions:** `CargoFix.props` compiles `src/Shared/CargoFix/**/*.cs` under a host-scoped namespace (`CARGOFIX_HOST_STANDALONE` -> `CargoFix.Runtime`, `CARGOFIX_HOST_MECHANICA` -> `Mechanica.EmbeddedCargoFix`). All shared types are `internal`.
2. **Two-Phase Per-World Election (`api.ObjectCache`):**
   - `StartPre` (`ExecuteOrder <= 0.10`): Each loaded host writes a candidate entry to `api.ObjectCache["oha.cargofix.candidates"]` using BCL primitives (`Dictionary<string, object>` with `modId`, `patchVersion`, `protocolVersion`, `enableBoatableBarrels`).
   - `Start` (`ExecuteOrder > 0.10` or second-pass check, since VS runs all `StartPre` before any `Start`): Deterministic election picks the highest `patchVersion` (tie-breaking toward standalone `cargofix`). Effective tweak flags use logical OR across candidates, so standalone (`false`) + *Mechanica* (`true`) runs one runtime with *Mechanica*'s tweaks active.
   - Only the elected winner registers `"oha:cargofix"`, client input/renderer, server ticks, and `AssetsFinalize` patches, and exposes BCL delegate hooks in `api.ObjectCache["oha.cargofix.activeRuntime"]`.
3. **Process-Global Harmony Ref-Counting (`AppDomain`):**
   - Harmony is process-global while `ICoreAPI` is per-world/per-side (singleplayer runs client and server in one process).
   - `CargoFixHarmonyManager` tracks `{ harmonyId, patchVersion, refCount }` under `AppDomain.CurrentDomain` with a shared lock.
   - Patches apply on first acquire (or upgrade on higher `patchVersion`) and `UnpatchAll` runs only when `refCount` hits `0` in `Dispose()`. Every Harmony patch checks an O(1) active-world flag in `api.ObjectCache` so vanilla servers stay untouched.
4. **Wire and Save Compatibility:**
   - Network channel `"oha:cargofix"` uses append-only message registration order and append-only Protobuf `[ProtoMember]` tags (`CargoFixConfigSyncPacket` #4 pushes the server's `EnableStowedCrateControlFixes`, `EnableBoatableBarrels`, and `EnableRotatableStowedCargo` flags on `PlayerNowPlaying` while keeping each client's local visual preferences).
   - Stowed barrel state uses `"ohaBarrelTree"` with read-fallback for legacy `"mechanicaBarrelTree"` saves.
