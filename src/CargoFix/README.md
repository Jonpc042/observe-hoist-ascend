# Cargo Fix

Lightweight bugfix mod for *Vintage Story* (`1.22.7`) that fixes controls, hover hints, sounds, animations, and visuals on Cargo stowed in vanilla sailboat Cargo Slots and other carriers.

## Vanilla Bugs Fixed (Enabled by Default)

1. Storing edible or usable items in a stowed crate (`Shift + RMB`) inserts them into the crate instead of eating or using them.
2. Remapping Sprint to `Ctrl` no longer breaks single-item or bulk crate transfers (`Shift + RMB` vs `Shift + Ctrl + RMB`).
3. `Ctrl + RMB` with an empty hand only detaches empty stowed crates. Clicking a non-empty crate withdraws items instead of dropping the crate.
4. Respects remapped `Shift`/Sneak and `Ctrl`/Sprint controls (including `Alt`), with no hardcoded physical keys.
5. Stowed crate hover help shows the real controls (`RMB` take, `Shift + RMB` store, `Ctrl` bulk, `Ctrl + RMB` detach when empty).
6. Open stowed crates render their stored contents while moving or rocking on waves.
7. Hovering stowed crates, chests, storage vessels (or barrels when enabled) shows the container's own title, contents, perish rate, and description instead of the carrier name.
8. Stowed crates play their place sound on insert/take, and stowed chests, storage vessels, and baskets play their open/close sounds.
9. Opening stowed chests, reed chests, and storage vessels uses the same inventory window layout as placed containers (inset border, spacing, columns, and 7-row scrollbar cap).
10. Stowed chests, labeled chests, reed/papyrus baskets, and storage vessels play their normal lid open/close animations while sailing, turning, or rocking on waves, synced in multiplayer.
11. Detaching an empty container that was opened while stowed no longer breaks stacking with fresh containers, adds a stray `"Empty"` tooltip line, or loses its Handbook entry.

## Stowed Crate Controls

| Action | Stowed Crate (Fix Active) |
|---|---|
| `RMB` | Take 1 stack / item |
| `Ctrl + RMB` (non-empty) | Bulk take |
| `Ctrl + RMB` (empty hand, empty crate) | Detach crate to inventory/ground |
| `Shift + RMB` (holding matching item) | Store 1 item (never eats food) |
| `Shift + Ctrl + RMB` (holding item) | Bulk store matching items |

## Configuration (`ModConfig/cargofix.json`)

The default config (generated on first launch) enables vanilla bugfixes only:

```json
{
  "EnableStowedCrateControlFixes": true,
  "EnableStowedOpenCrateContentsRender": true,
  "EnableStowedContainerInfoText": true,
  "EnableStowedContainerAnimations": true,
  "EnableBoatableBarrels": false,
  "EnableRotatableStowedCargo": false
}
```

- `EnableStowedCrateControlFixes` (`true`): Fixes stowed crate interaction collisions and hover hints.
- `EnableStowedOpenCrateContentsRender` (`true`): Renders stored items inside open stowed crates (client preference).
- `EnableStowedContainerInfoText` (`true`): Replaces stowed container hover text with the container's vanilla title, info lines, and perish speed multiplier (client preference).
- `EnableStowedContainerAnimations` (`true`): Plays vanilla lid open/close animations on stowed chests, baskets, and storage vessels on moving/rocking carriers (client preference).
- `EnableBoatableBarrels` (`false`, opt-in tweak): Lets barrels be placed into vanilla sailboat Cargo Slots, poured/scooped with buckets in place, opened via GUI, and complete sealed recipes while stowed.
- `EnableRotatableStowedCargo` (`false`, opt-in tweak): Faces stowed 1x1 Cargo toward the player in 90-degree steps when attached. Disabled by default so uninstalling leaves no extra item attributes behind.
- **Multiplayer sync:** Servers push `EnableStowedCrateControlFixes`, `EnableBoatableBarrels`, and `EnableRotatableStowedCargo` to joining clients so gameplay rules match.

## Compatibility

- Requires only vanilla *Vintage Story* `1.22.7`.
- Safe to install alongside *Mechanica*, which bundles the same shared fix layer. Both mods coordinate at runtime so patches and network handlers never duplicate, and *Mechanica*'s boatable barrels stay active when both are loaded.

## Changelog

### 1.1.0
- Added vanilla lid open/close animations for stowed chests, labeled chests, reed/papyrus baskets, storage vessels, and compatible modded containers on moving or rocking carriers.
- Kept live lid animations smooth when moving items inside an open stowed container, with viewer counts synced in multiplayer.
- Added `EnableStowedContainerAnimations` client preference (defaults to `true`).
- Fixed detached empty opened containers failing to stack with vanilla containers, showing a stray `"Empty"` tooltip line, and losing their Handbook entry.
- Added opt-in `EnableRotatableStowedCargo` tweak (defaults to `false` in standalone Cargo Fix, `true` in Mechanica) for 90-degree player-relative facing on attach.

### 1.0.1
- Fixed stowed barrels (`EnableBoatableBarrels`) bypassing Vintage Story 1.22 barrel recipe trait locks (`requiresTrait` / `IEventAPI.MatchesRecipe`) for timed and instant recipes, and persisted the sealed recipe code across ticks and reloads.
- Filtered out stale detach prompts on non-detachable stowed slots and added shared predicate support for companion mods.

### 1.0.0
- Initial public release for *Vintage Story* `1.22.7`.
- Fixed stowed crate consumable/Sprint/detach collisions, custom keybind handling, hover hints, container info text and GUIs, container sounds, and open-crate contents rendering.
- Added opt-in `EnableBoatableBarrels` config option and server-to-client config sync.
