# Convention: Interactive Placeable & Mechanism

> **Status:** Active
> **Applies To:** Interactive placeable mechanisms, workstations, rails, and world-mounted props (e.g., `launchrail`, `timbercrane`, patched `grindingwheel`, future drafting desk, tripod optics, survey rods, compressors).

## Vanilla Reference Counterparts (VS 1.22.7)
- `$env:VINTAGE_STORY\assets\survival\blocktypes\mechanics\grindingwheel.json`
- `$env:VINTAGE_STORY\assets\survival\blocktypes\metal\lantern.json`
- Existing repo patterns: `BlockLaunchRail`, `BlockTimberCrane`, `BlockLensGrindingWheel`.

## Baseline (Default On)
- **Block physics & rendering:** Set `blockmaterial`, tuned `resistance` (hand-breakable portable rigs `~0.4–1.0`, heavy timber `~3.5`), `lightAbsorption: 0` + `sidesolid`/`sideopaque` `{ "all": false }` for non-full blocks, `rainPermeable: true` for open frames, and explicit `selectionbox`/`collisionbox`.
- **Audio, inventory & handbook:** Define `sounds` (`place`, `break`, `hit`, `walk`), `guiTransform`/`groundTransform`/`tpHandTransform`, `creativeinventory` (`general` + `mechanics` or `decorative`), `lang/en.json` (`block-*`, `blockdesc-*`), `handbook.groupBy`, and `drops` normalized to a canonical orientation when using `HorizontalOrientable`.
- **In-World Discoverability:** Override `GetPlacedBlockInfo` (live status + concise controls) and `GetPlacedBlockInteractionHelp` (cache with `ObjectCacheUtil.GetOrCreate`, specifying `MouseButton`, `RequireFreeHand`, `HotKeyCode`, and `Itemstacks`).
- **Actionable Errors:** Report clear localized feedback on denied interactions (land claims, missing power, occupied seat, obstructed placement) instead of failing silently.
- **Lossless Teardown:** Never silently void stored items or payloads on break — return unloaded/stored items via `GetDrops` (like `BlockLaunchRail`) or block breaking via a server `BreakBlock` guard while loaded (like `BlockTimberCrane`).

## Apply If Relevant
- **Sub-Part Hitboxes:** Use multi-box `GetSelectionBoxes` (`SelectionBoxIndex`) to separate conflicting interactions cleanly (e.g., `BlockLaunchRail` main chute vs. side Aiming Lever).
- **Placeable-Item Interactions:** Set `PlacedPriorityInteract = true` in `OnLoaded` when players `Shift+RMB` with placeable blocks (e.g., plain glass on `BlockLensGrindingWheel`) so block placement does not override station interaction.
- **Ignition (`IIgnitable`):** Support both smooth Lit Torch `OnBlockInteractStep` (with sparks) and `IIgnitable` (`OnTryIgniteBlock` / `OnTryIgniteBlockOver`) for Firestarters; expose igniters in help via `BlockBehaviorCanIgnite.CanIgniteStacks(api, false)`.
- **Mounted Controls (`IMountableSeat`):** Read `EnumEntityAction` / `EntityControls` (never hardcoded keys), leave `handled = EnumHandling.PassThrough` in `Controls.OnAction` when key-release edges matter, and gate client input on `capi.Input.MouseGrabbed && !capi.IsGamePaused`.
- **Mechanical Power:** Gate powered work on `blockEntity.GetBehavior<BEBehaviorMPConsumer>()?.TrueSpeed`, and verify whether the vanilla block class bypasses `BlockBehavior` interact hooks (subclass + `/class` patch if so).

## See Also
- [docs/vs-quirks.md](../vs-quirks.md) (§4 multiblock range, §5 container serialization, §6 mount/input traps, §9 `BlockGrindingWheel` `/class` subclassing).
