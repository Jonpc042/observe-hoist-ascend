# Convention: Interactive Placeable and Mechanism

Baseline defaults for interactive placeable mechanisms, workstations, rails, and world-mounted props (`launchrail`, `timbercrane`, patched `grindingwheel`, drafting desk, tripod optics, survey rods, compressors).

## Vanilla Reference Counterparts (VS 1.22.7)
- `$env:VINTAGE_STORY\assets\survival\blocktypes\mechanics\grindingwheel.json`
- `$env:VINTAGE_STORY\assets\survival\blocktypes\metal\lantern.json`
- Repo patterns: `BlockLaunchRail`, `BlockTimberCrane`, `BlockLensGrindingWheel`.

## Baseline (Default On)
- **Block physics and rendering:** Set `blockmaterial`, tuned `resistance` (hand-breakable portable rigs `~0.4-1.0`, heavy timber `~3.5`), `lightAbsorption: 0` and `sidesolid`/`sideopaque` `{ "all": false }` for non-full blocks, `rainPermeable: true` for open frames, and explicit `selectionbox`/`collisionbox`.
- **Audio, inventory, and handbook:** Define `sounds` (`place`, `break`, `hit`, `walk`), `guiTransform`/`groundTransform`/`tpHandTransform`, `creativeinventory` (`general` plus `mechanics` or `decorative`), `lang/en.json` (`block-*`, `blockdesc-*`), `handbook.groupBy`, and `drops` normalized to a canonical orientation when using `HorizontalOrientable`.
- **In-world info and help:** Keep `GetPlacedBlockInfo`/`GetInfoText` focused on short live status (carried item, seal %, stage) without repeating static control lists. Put control prompts in `GetPlacedBlockInteractionHelp`/`GetInteractionHelp` (cache static stacks with `ObjectCacheUtil.GetOrCreate`, setting `MouseButton`, `RequireFreeHand`, `HotKeyCode`, and `Itemstacks`), scoped to the targeted `SelectionBoxIndex`. Never repeat the entity/block name in selection-box labels (`"Handles"`, `"Cargo Bed"`), and filter out misleading vanilla `attachableentity-detach` tips when a slot holds non-pocketable Cargo.
- **Clear errors:** Return localized feedback on denied interactions (land claims, missing power, occupied seat, blocked space) instead of failing silently.
- **Safe teardown:** Never void stored items or Cargo on break. Return unloaded/stored items via `GetDrops` (like `BlockLaunchRail`) or block breaking via a server `BreakBlock` guard while loaded (like `BlockTimberCrane`).

## Apply If Relevant
- **Sub-part hitboxes:** Use multi-box `GetSelectionBoxes` (`SelectionBoxIndex`) to separate conflicting interactions (`BlockLaunchRail` main chute vs. side Aiming Lever, `EntityHandCart` handles vs. cargo bed), and gate `OnInteract` on `SelectionBoxIndex` so slot interactions do not fall through into mechanism controls.
- **Placeable-item interactions:** Set `PlacedPriorityInteract = true` in `OnLoaded` when players `Shift+RMB` with placeable blocks (such as plain glass on `BlockLensGrindingWheel`) so block placement does not override station use.
- **Ignition (`IIgnitable`):** Support Lit Torch `OnBlockInteractStep` (with sparks) and `IIgnitable` (`OnTryIgniteBlock` / `OnTryIgniteBlockOver`) for Firestarters; expose igniters in help via `BlockBehaviorCanIgnite.CanIgniteStacks(api, false)`.
- **Mounted controls (`IMountableSeat`):** Read `EnumEntityAction`/`EntityControls` (never hardcoded keys), leave `handled = EnumHandling.PassThrough` in `Controls.OnAction` when key-release edges matter, and gate client input on `capi.Input.MouseGrabbed && !capi.IsGamePaused`.
- **Mechanical power:** Gate powered work on `blockEntity.GetBehavior<BEBehaviorMPConsumer>()?.TrueSpeed`, and check whether the vanilla block class bypasses `BlockBehavior` interact hooks (subclass and `/class` patch if so).

## See Also
- [docs/vs-quirks.md](../vs-quirks.md) (§4 multiblock range, §5 container serialization, §6 mount/input traps, §9 `BlockGrindingWheel` `/class` subclassing).
