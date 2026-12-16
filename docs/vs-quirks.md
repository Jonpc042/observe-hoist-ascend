# Vintage Story 1.22.7 Technical Quirks and Notes

Verified engine behaviors, tooling quirks, and gotchas found during development. Record verified facts here rather than re-discovering or guessing them.

## 1. Toolchain and Runtime Environment
- **Target Vintage Story:** `1.22.7`, targeting `net10.0` (per `$(VINTAGE_STORY)\Vintagestory.runtimeconfig.json`), built with .NET SDK `10.0.404`.
- **Installation path:** `$env:VINTAGE_STORY` defaults to `C:\Users\jonpc\AppData\Roaming\Vintagestory`.
- **Official mod template:** `dotnet new vsmod` sets `<OutputPath>bin\$(Configuration)\Mods\mod</OutputPath>` with `<AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>`, plus a `CakeBuild` packaging project and root `build.ps1`/`build.sh`. By default it copies `modinfo.json` and `modicon.png` to `OutputPath` but omits `assets/`. In this four-mod solution, each mod targets `src/<Mod>/bin\$(Configuration)\Mods\<modid>` and includes `<Content Include="assets\**\*">` (`PreserveNewest`) so `--addModPath` loads it self-contained.

## 2. Reference Sources and API Verification
- **Local clones (`refs/`, gitignored):** `refs/vsapi`, `refs/vssurvivalmod`, `refs/vsessentialsmod`.
- **Branching and version lag:** `anegostudios/*` repos track `stable` without semver tags like `1.22.7`. `refs/vsapi/Config/GameVersion.cs` reported `OverallVersion = "1.20.11"` while the installed binary is `1.22.7`, so always verify exact signatures against `$(VINTAGE_STORY)\VintagestoryAPI.xml` or the installed DLLs.

## 3. Headless Server and Isolated Dev Data
- **Server executable:** `$(VINTAGE_STORY)\VintagestoryServer.exe` (`1.22.7`).
- **Key CLI flags:**
  - `--dataPath <dir>`: isolates `Saves/`, `Logs/`, `serverconfig.json`, `ModConfig/` away from `%APPDATA%\VintagestoryData`.
  - `--logPath <absolute-dir>`: overrides log directory (must be absolute).
  - `--addModPath <dir>`: parent folder containing unpacked or zipped mods.
  - `--ip 127.0.0.1 --port <port> --maxclients 1 --reducedthreads`: keeps headless runs local and light.
- **PowerShell `Start-Process` exit code:** `WaitForExit(timeoutMs)` leaves `$proc.ExitCode` as `$null` on Windows unless `$null = $proc.Handle` is read before exit and parameterless `$proc.WaitForExit()` runs once finished.
- **Immediate `ShutDown()` in `EnumServerRunPhase.RunGame`:** Logs a harmless ~13s `Server suspend requested, but reached max wait time` warning while background threads finish init, then exits with `0`.
- **Windows sandbox:** Commands touching `C:\Users\jonpc\AppData\Roaming\Vintagestory`, NuGet/template caches (`%USERPROFILE%\.templateengine`), GitHub, or `VintagestoryServer.exe` need `BypassSandbox: true`.

## 4. Shapes and JSON Assets
- **`game:multiblock` vertical range:** `assets/game/blocktypes/multiblock.json` defines `dy` states `["n2", "n1", "0", "p1", "p2", "p3"]`, so a `1x4x1` multiblock with `cposition: { x: 0, y: 0, z: 0 }` works without custom filler blocks.
- **`AssetLocation.ToShortString()` vs `ToString()`:** `ToShortString()` drops `"game:"` on vanilla codes (`"plank-oak"`), while `ToString()` returns `"game:plank-oak"`. Use `ToString()` (or `AssetLocation.Create`) when comparing full codes.

## 5. BlockEntities and Containers
- **Silent removal vs breaking:** `BlockEntityContainer.OnBlockBroken` drops inventory into the world, whereas `IBlockAccessor.SetBlock(0, pos)` calls `OnBlockRemoved` without drops. Close open player inventories (`InventoryManager.CloseInventory` + `EnumBlockEntityPacketId.Close`) before calling `SetBlock(0, pos)`.
- **`EnumBlockEntityPacketId` namespace:** Lives in `Vintagestory.API.Client`, even when used server-side for `SendBlockEntityPacket`.
- **Single-block vs trunk chests:** Double chests use `BlockGenericTypedContainerTrunk` (implements `IMultiBlockColSelBoxes`). Single chests (`BlockGenericTypedContainer`) and crates (`BlockCrate`) store Y-rotation in `TreeAttribute` float `"meshAngle"` (radians).
- **Barrels:** `BlockEntityBarrel` stores solid input in `Inventory[0]`, liquid in `Inventory[1]` (`game:waterportion`, etc.), and seal state in `"sealed"` / `"sealedSinceTotalHours"`. All survive `ToTreeAttributes`/`FromTreeAttributes`.
- **Crates (`BlockCrate` / `BlockEntityCrate`):** Default `capi.Tesselator.TesselateBlock` leaves crate `curType` unset so wood textures fail to bind. Tesselate carried crates with `BlockCrate.GenMesh(capi, contentStack, type, label, lidState, crate.Props[type].Shape, new Vec3f())`, reading `"type"`, `"label"`, `"lidState"`, and the first non-empty stack when `lidState != "closed"`.
- **`BlockEntityCrate.FromTreeAttributes` ordering (`1.22.7`):** `BlockEntityCrate.FromTreeAttributes` calls `loadOrCreateMesh()` before `base.FromTreeAttributes` loads `inventory`. Schedule a ~50ms follow-up `MarkDirty(true)` after programmatic placement so clients re-tesselate open crate contents.

## 6. Mounts and Input Controls
- **`IMountable` in VS `1.22.7`:** Adds `double StepPitch { get; }` and `EntityControls? ControllingControls { get; }` compared to `refs/vsapi` (`1.20.11`).
- **`BlockBehaviorMultiblock` with `SetBlock`:** `IBlockAccessor.SetBlock` does not trigger `Block.OnBlockPlaced` in tests; call `block.OnBlockPlaced(world, pos)` after spawning multiblocks from code.
- **Minimap `PrefersUngrabbedMouse` trap:** `GuiDialogWorldMap` stays in `capi.OpenedGuis` in HUD mode while returning `PrefersUngrabbedMouse => true`. Gate gameplay input on `capi.Input.MouseGrabbed && !capi.IsGamePaused` instead of scanning `OpenedGuis`.
- **Seat input routing:** While mounted on an `IMountableSeat`, movement, jump, and sneak go to `IMountableSeat.Controls` (boolean fields and `Controls.OnAction`), bypassing `capi.Input.InWorldAction`. Mouse clicks still go through `capi.Input.InWorldAction`. Read both via `EnumEntityAction`/`EntityControls` so custom keybinds work.
- **`EntityControls.AttemptToggleAction` `PreventDefault` trap:** Returning `EnumHandling.PreventDefault` inside `Controls.OnAction` aborts before `flags[(int)action] = on`, suppressing key-release (`on == false`) events. Leave `handled = EnumHandling.PassThrough` in `OnSeatControls` whenever release edges matter.

## 7. Client / Server Sync
- **Network channel registration order:** Client and server must call `RegisterMessageType<T>()` in the exact same order on each channel (`mechanica:crane`, `astronautica:rocket`, `oha:cargofix`).
- **`IInputAPI.OpenedGuis`:** Typed as `IEnumerable<object>` in `1.22.7` (requires LINQ for counts).

## 8. Entities and Underwater Breathing (`1.22.7`)
- **`Entity.ServerPos` / `Entity.SidedPos` deprecation:** Marked `[Obsolete("Use Pos instead.")]` in `1.22.7`; use `entity.Pos`.
- **`Entity.LocalEyePos` vs `IMountableSeat.LocalEyePos`:** `Entity` uses `Vec3d`, while `IMountableSeat` uses `Vec3f`. Implement `Vec3f IMountableSeat.LocalEyePos` explicitly on `Entity` subclasses.
- **Crane-latched rideable entities (`EntityBehaviorInterpolatePosition`):** `BehaviorInterpolatePosition` skips updates when `mountableSupplier.Controller == localPlayer`. Omitting `interpolateposition` and updating `entity.Pos` directly in `CraneRenderer` (`EnumRenderStage.Before`) keeps the hook, cage/bell mesh, and rider camera locked together.
- **Pitch glue and underwater breath:** `game:glueportion-pitch-hot` can sit inside `IBlockMealContainer` (cooking pot/bowl), `BlockLiquidContainerBase` (bucket), or raw item stacks. Refilling rider breath inside a sealed diving bell uses `EntityBehaviorBreathe` (`HasAir = true; Oxygen = MaxOxygen`) with `1000` oxygen units per second.
- **`EntityBehaviorRepulseAgents` on custom entities:** Needs `public override bool IsCreature => true;` for `EntityPartitioning`, plus calling `AfterPhysicsTick?.Invoke()` during `OnGameTick` and synced crane moves when skipping `passivephysics` (otherwise `ownPosRepulseX/Y/Z` stays zero).
- **Scroll-wheel input gating:** `IClientEventAPI.MouseWheelMove` passes `MouseWheelEventArgs` (`deltaPrecise`/`delta`, `e.SetHandled(true)`). Setting `e.SetHandled(true)` while mounted stops hotbar cycling during trolley scroll.
- **Left-clicking nonliving entities:** Without health/damage behaviors, attacks hit `Entity.OnInteract(..., EnumInteractMode.Attack)` rather than `ReceiveDamage`. Handle both for Creative and Survival dismantling.
- **`EntityBehaviorAttachable` index alignment:** `GetInteractionHelp` and `TryAttach` index `wearableSlots[es.SelectionBoxIndex - 1]` against `selectionboxes.selectionBoxes`. Any extra or reordered box causes `IndexOutOfRangeException` on hover or slot mismatches on `Ctrl+RMB`. Keep `selectionBoxes[i]` aligned 1-to-1 with `wearableSlots[i].attachmentPointCode`.
- **`EntityBehaviorAttachable.OnInteract` pass-through:** Even after `IAttachedInteractions` handles an interaction, `EntityBehaviorAttachable.OnInteract` can return `EnumHandling.PassThrough` when `!CtrlKey`. Gate custom entity right-clicks on `SelectionBoxIndex` so Cargo Slot clicks never leak into vehicle controls.
- **`ServerSystemInventory.HandleHandInteraction` drops `SelectionBoxIndex` (`1.22.7`):** `HandleHandInteraction` constructs the server `EntitySelection` with `SelectionBoxIndex == 0`, preserving only `HitPosition` (relative to `entity.Pos.XYZ`). Server-side `CollectibleBehavior.OnHeldInteract*` hooks must fall back to `EntitySelection.HitPosition` when `SelectionBoxIndex <= 0`.
- **`EntityBehaviorContainer.addGearToShape` render gate (`1.22.7`):** Skips step-parenting attached items whose `IAttachableToEntity.IsAttachable` returns `false`. Multi-stage in-slot attachables (like `ItemSailboatDavit`) must return `true` from `IsAttachable` for all stages and enforce placement rules in `IAttachedInteractions.OnTryAttach`.
- **Vehicle-attached barrel/crate contents:** `EntityBehaviorAttachable` and `EntityBehaviorRideableAccessories` only step-parent outer container shells onto `ParentElement` (`apap.AnimModelMatrix` maps `(0..1)` block space to `ParentElement.From`), skipping fill meshes. `StowedCargoContentsRenderer` (`src/Shared/CargoFix/Fixes/StowedCargoContentsRenderer.cs`, shared by `CargoFix` and `Mechanica`) renders unsealed barrel fills and open-crate contents on `EntityHandCart` and `EntityBoat`.
- **`EntityBehaviorSelectionBoxes.IntersectsRay` bugs (`1.22.7`):** Vanilla returns `hitPositionAABBSpace.Length()` (distance from entity origin instead of `ray.origin`) and sets `EnumHandling.PreventDefault` instead of `PreventSubsequent`, letting trailing behaviors overwrite `intersectionDistance = 0.0`. `CargoFixHarmonyPatches` postfixes it to compute `ray.origin.SquareDistanceTo(intersectionTester.hitPosition)` and set `EnumHandling.PreventSubsequent`.
- **Moving entities without `passivephysics` chunk lag (`1.22.7`):** `RayTraceForSelection` queries per-chunk `chunk.Entities`, while `ClientSystemEntities.UpdateEvery1000ms` only updates `InChunkIndex3d` once per second. Entities updating `Pos` directly (like `EntityHandCart`) must call `World.UpdateEntityChunk(this, newChunkIdx)` on tick whenever `ChunkIndex3D(Pos) != InChunkIndex3d`.

## 9. Optics, Grinding Wheel, and Rocket Entities (`1.22.7`)
- **Grinding wheel patching and power check:** `game:blocktypes/mechanics/grindingwheel.json` uses `BEBehaviorMPConsumer`. Check `blockEntity.GetBehavior<BEBehaviorMPConsumer>()?.TrueSpeed` for powered grinding while leaving sword sharpening intact when sand/quartz are absent.
- **Client settings keys:** Vanilla spells mouse sensitivity `"mouseSensivity"` (missing the third `i`) alongside `"fieldOfView"` in `capi.Settings.Int`. Save and restore both on spyglass zoom exit, pause, `LeaveWorld`, and `Dispose`.
- **Verified vanilla `1.22.7` codes:** Brass sheet texture is `game:block/metal/sheet-plain/brass3` (no `brass1`), quartz glass is `game:block/glass/quartz` (`glass-quartz`), plain linen block is `game:linen-normal-down` (`"type": "block"`), and `sapi.WorldManager.LandClaims` replaces deprecated `ISaveGame.LandClaims`.
- **`EntityShapeRenderer` rotation order:** Applies `+90°` to `entity.Pos.Yaw`, evaluates `RotateX(bodyPitch)` before `RotateY(yaw)`, then `esr.xangle` after `RotateY(yaw)`. Setting `"rotateY": -90` in the entity shape with `Pos.Yaw = yawRad` and `esr.xangle = MathF.PI * 0.5f - pitchRad` aligns `+Y` rocket meshes with 3D velocity vectors.
- **Shadow-pass sampler name:** `RenderMultiTextureMesh` binds `"tex"` in `EnumRenderStage.Opaque`, but `EnumRenderStage.ShadowNear`/`ShadowFar` requires `"tex2d"` (otherwise `KeyNotFoundException`).
- **Offhand sand, tool racks, and wall leaning (`1.22.7`):** Vanilla `sand.json` lacks offhand `storageFlags`; patching `/storageFlags` to `257` (`General | Offhand`) enables offhand carry. Tool-rackable/wall-leaning items need `"rackable": true`, `"toolrackTransform"`, `"groundStorageTransform"`, and `"GroundStorable"` (`layout: "WallHalves", wallOffY: 1, ctrlKey: true`), and must call `base.OnHeldInteractStart` first (see [handheld-tool.md](./conventions/handheld-tool.md)). `BEToolrack` scales by `0.6`, offsets `Y` by `0.433f`, and rotates `(0, 0, PI/2)` so item `+Y` points outward toward `+Z`; in `WallHalves` `BEGroundStorage`, the wall sits toward `+Z = 1.0`.
- **`BlockGrindingWheel` skips `BlockBehavior` interact hooks (`1.22.7`):** `BlockGrindingWheel.OnBlockInteractStart` returns `true` directly and `OnBlockInteractStep` skips `base.OnBlockInteract*`. Subclass `BlockGrindingWheel` and patch `/class` rather than relying on a `BlockBehavior` alone.
- **`CollectibleObject.OnHeldInteractStep` eat fallthrough (`1.22.7`):** Base `OnHeldInteractStep` falls through to `tryEatStep`, returning `false` on non-food items and canceling hold interactions every frame. Do not call `base.OnHeldInteractStep` on non-food hold items.
- **`CreateExplosion` inside a solid block (`1.22.7`):** Detonating at a solid `hitBlockPos` applies that block's blast resistance to every ray and suppresses small explosions (`1.5-2.4` radius). Always detonate at `lastAirPos` (matching `BlockEntityBomb.Combust`).

## 10. Multi-Mod Solution and Packaging Quirks (`1.22.7`)
- **`<ProjectReference>` + `<Content>` overwrite trap:** Referencing a mod `.csproj` that marks `modinfo.json` and `assets\**\*` as `CopyToOutputDirectory="PreserveNewest"` copies the upstream `modinfo.json` and `assets\` into the downstream output folder even with `<Private>false</Private>`. Reference the built DLL via `<Reference HintPath="...">` with `<Private>false</Private>` (or exclude content assets) and confirm only one `modinfo.json` lands in `bin/`.
- **Smoke test shutdown race (`VS_SMOKE_TEST_TARGET`):** Multiple mods calling `sapi.Server.ShutDown()` on `RunGame` race each other. Gate each mod's `#if DEBUG` shutdown hook on `VS_SMOKE_TEST_TARGET=<modid>` and stage separate mod subsets in `scripts/headless-smoke-test.ps1`.
- **Sailboat sail state and Harmony:** `EntityBoat` stores sail state in `WatchedAttributes.GetInt("sailPosition", 0)` (`0` furled, `1` half, `2` full) and toggles it via `LowerMastAP`. Harmony lives at `$(VINTAGE_STORY)\Lib\0Harmony.dll`; because singleplayer runs client and server in one process, ref-count Harmony patches in `AppDomain.CurrentDomain` instead of unpatching on single-side `Dispose()`.
- **Dynamic `CollectibleBehavior` serialization (`1.22.7`):** Any `CollectibleBehavior` attached during `AssetsFinalize` (such as `CollectibleBehaviorBoatableBarrel` / `CargoFixConstants.BoatableBarrelBehaviorName` on `game:barrel`) must be `public` with a `(CollectibleObject)` constructor, registered on both sides via `RegisterCollectibleBehaviorClass` in `Start()`, and initialized via `Initialize(new JsonObject(new JObject()))` before `OnLoaded(api)`, or `BlockTypeNet.ReadBlockTypePacket` throws `ArgumentNullException` on client join.
