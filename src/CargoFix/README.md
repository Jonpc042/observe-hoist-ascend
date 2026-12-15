# Cargo Fix

Lightweight bugfix mod for *Vintage Story* (`1.22.7`) that fixes control collisions, interaction hint issues, and missing visual feedback on containers stowed in vanilla sailboat Cargo Slots (and other `EntityBehaviorAttachable` carriers).

---

## Vanilla Bugs Fixed (Enabled by Default)

1. **Food & Consumable Collision Fix:** Holding edible items (such as carrots or bread) or usable items and pressing **Shift + Right-Click** on a stowed crate inserts into the crate cleanly instead of accidentally eating or triggering the held item.
2. **Ctrl-as-Sprint Bulk Transfer Fix:** Using `Ctrl` as your Sprint key no longer breaks single-item or bulk crate transfers (`Shift + RMB` vs `Shift + Ctrl + RMB`).
3. **Safe Empty-Hand Detach:** `Ctrl + RMB` with an empty hand only detaches **empty** stowed crates; clicking a non-empty crate withdraws a stack (or bulk stack) without dropping the crate.
4. **Full Custom Keybind Support:** Respects remapped `Shift`/`Sneak` and `Ctrl`/`Sprint` controls (including binding Sprint/Bulk to `Alt`) with zero hardcoded physical keys.
5. **Accurate Stowed Hover Help:** Displays contextual controls (`RMB` take, `Shift+RMB` store, `Ctrl` bulk, `Ctrl+RMB` empty-hand detach) matching placed vanilla crates.
6. **Open-Crate Contents Rendering:** Open stowed crates render their stored contents cleanly even while moving or rocking on sailboat waves.
7. **Ground-Parity Mouse-Over Info Text:** Hovering stowed crates, chests, storage vessels (or barrels when enabled) replaces the vehicle label with the container's own title and vanilla ground info text (crate contents, perish speed multiplier, and block description).
8. **Inherited Container Sounds:** Stowed crates play their vanilla place sound cleanly on insert/take, and stowed chests, storage vessels, and baskets play their vanilla open/close sounds when opened or closed.
9. **Ground-Parity Container GUIs:** Opening stowed chests, reed chests, and storage vessels renders the exact placed-container inventory window (6px inset border, vanilla spacing/titles, column counts, and 7-row scrollbar cap when needed).
10. **Ground-Parity Stowed Container Animations:** Opening or closing stowed chests, labeled chests, reed/papyrus baskets, and storage vessels plays their exact vanilla lid open/close animations seamlessly while sailing, turning, or rocking on waves (including multi-viewer sync in multiplayer).
11. **Clean Detached Empty Container Stacking & Handbook Lookup:** Opening an attached chest, labeled chest, storage vessel, basket, or crate in vanilla leaves an empty `"backpack"` inventory attribute behind, preventing detached empty containers from stacking with fresh vanilla containers, adding a stray `"Empty"` tooltip line, and breaking their Handbook link. Cargo Fix automatically scrubs empty `"backpack"` attributes on detach and carrier death so detached containers stay 100% vanilla-clean.

---

## Stowed Crate Controls

| Action | Stowed Crate (Vanilla Fix Active) |
|---|---|
| `RMB` | Take 1 stack / item |
| `Ctrl + RMB` (non-empty) | Bulk take |
| `Ctrl + RMB` (empty hand, empty crate) | Detach crate to inventory/ground |
| `Shift + RMB` (holding matching item) | Store 1 item (never eats food) |
| `Shift + Ctrl + RMB` (holding item) | Bulk store matching items |

---

## Configuration (`ModConfig/cargofix.json`)

Default configuration (generated automatically on first launch) ships **pure vanilla bugfixes only**:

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
- `EnableStowedOpenCrateContentsRender` (`true`): Renders stored items inside open stowed crates (client visual preference).
- `EnableStowedContainerInfoText` (`true`): Replaces stowed container hover text with the container's vanilla title, ground info lines, and perish speed multiplier (client visual preference).
- `EnableStowedContainerAnimations` (`true`): Plays vanilla lid open/close animations on stowed chests, baskets, and storage vessels on moving/rocking vehicles (client visual preference).
- `EnableBoatableBarrels` (`false`, **opt-in tweak**): Lets barrels be placed into vanilla sailboat cargo slots, poured/scooped with buckets in place, opened via GUI, and complete sealed recipes while stowed.
- `EnableRotatableStowedCargo` (`false`, **opt-in tweak**): Faces stowed 1×1 cargo containers toward the player in 90° increments upon placement (respecting any vehicle shape or attachment-bone rotation). Disabled by default to preserve clean uninstall hygiene (`ohaSlotRotY` is scrubbed automatically on detach/death).
- **Multiplayer Sync:** Servers push `EnableStowedCrateControlFixes`, `EnableBoatableBarrels`, and `EnableRotatableStowedCargo` to connecting clients on join so client behavior always matches server rules.

---

## Compatibility

- **Zero dependencies** beyond vanilla *Vintage Story* `1.22.7`.
- **Coexists with Mechanica:** Safe to install alongside *Mechanica* (which bundles the same shared fix layer). Both mods coordinate automatically at runtime so Harmony patches and network handlers never duplicate, and *Mechanica*'s boatable barrels remain active when both are loaded.

---

## Changelog

### 1.1.0
- Recreates vanilla ground open/close lid animations for stowed chests, labeled chests, reed/papyrus baskets, storage vessels, and compatible modded containers on rocking and moving sailboats, rafts, and attachable carriers.
- Preserves live lid animations without flickering when moving items inside an open stowed container and syncs open lid viewer counts across players in multiplayer.
- Adds `EnableStowedContainerAnimations` client preference (defaults to `true`).
- Fixes detached empty opened containers failing to stack with vanilla containers, displaying an extraneous `"Empty"` tooltip line, and losing their Handbook entry by stripping vanilla's lingering empty `"backpack"` attribute on detach/death.
- Adds opt-in `EnableRotatableStowedCargo` tweak (defaults to `false` in standalone Cargo Fix; enabled by default in Mechanica) for player-relative 90° facing on attach.

### 1.0.1
- Fixes stowed barrels (`EnableBoatableBarrels`) bypassing Vintage Story 1.22 barrel recipe trait locks (`requiresTrait` / `IEventAPI.MatchesRecipe`) for both timed sealing and instant recipes, and persists the sealed recipe code across ticks/reloads.
- Filters out stale detach interaction prompts for non-detachable stowed slots and adds shared non-detachable slot predicate support for companion mods.

### 1.0.0
- Initial public release for *Vintage Story* `1.22.7`.
- Fixes stowed crate consumable/Sprint/detach collisions, custom keybind handling, hover hints, ground-parity mouse-over info text & container GUIs, inherited container sounds, and open-crate rendering.
- Adds opt-in `EnableBoatableBarrels` configuration option and multiplayer server→client config sync.
