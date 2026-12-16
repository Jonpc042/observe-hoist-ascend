# Convention: Handheld Tool and Instrument

Baseline defaults for reusable handheld tools, optical instruments, field gadgets, and held utility items (`brassspyglass`, assay kits, spectroscopes, survey instruments).

## Vanilla Reference Counterparts (VS 1.22.7)
- `$env:VINTAGE_STORY\assets\survival\itemtypes\tool\knife.json`
- `$env:VINTAGE_STORY\assets\survival\itemtypes\tool\chisel.json`
- `$env:VINTAGE_STORY\assets\survival\blocktypes\metal\lantern.json`
- `refs/vssurvivalmod/BlockEntity/BEToolrack.cs`

## Baseline (Default On)
- **Core JSON properties:** `maxstacksize` (`1` for tools/instruments), `materialDensity`, and `creativeinventory` (`general`, `items`, plus `tools` when tool-like).
- **Display transforms:** `guiTransform`, `groundTransform`, and `tpHandTransform` (plus `tpOffHandTransform` when usable in offhand).
- **Localization and Handbook:** `item-*` and `itemdesc-*` keys in `lang/en.json`, plus `attributes.handbook.groupBy` when variant groups exist.
- **Hover and HUD hints:** Override `GetHeldItemInfo` for stats/usage and `GetHeldInteractionHelp` (cache with `ObjectCacheUtil.GetOrCreate` and append `base.GetHeldInteractionHelp(inSlot)`).

## Apply If Relevant
- **Tool Rack (`BEToolrack`):** Items without a JSON `"tool"` property must set `"rackable": true` in `attributes` (`BEToolrack.PutInSlot` checks `Tool != null || Attributes["rackable"].AsBool()`), plus `toolrackTransform`. `BEToolrack` rotates `(0, 0, PI/2)` so lower `translation.y` pulls outward from the wall (`brassspyglass` uses `y: 0.44`).
- **Wall Leaning (`GroundStorable`):** Add `GroundStorable` with `layout: "WallHalves"`, `wallOffY: 1`, `ctrlKey: true` (matching `knife.json`/`chisel.json` so `Shift+RMB` stays free) and `groundStorageTransform`.
- **Shelf Display (VS 1.22+):** Add `attributes.displayable.shelf` (`size`, `transform`) for shelf-storable tools.
- **Offhand Slot:** Set `storageFlags: 257` (`General | Offhand`, matching `lantern.json`) only when offhand carry is intended.
- **Hold-to-Use RMB:** Call `base.OnHeldInteractStart` first and abort if `handling != EnumHandHandling.NotHandled` or `slot` count dropped (prevents activation flicker when racking or leaning). Do not call `base.OnHeldInteractStep` on non-food items (vanilla falls through to `tryEatStep` and cancels). Always restore client state/settings on stop, cancel, slot swap, pause, and world leave.
- **Durability and Animations:** Add `durability` and `damagedby` only for wear items; set `heldTpIdleAnimation`, `heldRightReadyAnimation`, and `heldTpUseAnimation` from the closest vanilla tool.

## See Also
- [docs/vs-quirks.md](../vs-quirks.md) (§9: `BEToolrack` transform math, `OnHeldInteractStep` eat fallthrough, `mouseSensivity`/`fieldOfView` restoration).
