# Vintage Story 1.22.7 Technical Quirks & Notes

Living knowledge base for verified engine behaviors, tooling quirks, and gotchas discovered during development.
**Rule:** Always record verified facts here instead of letting agents re-discover (or guess) them.

---

## 1. Toolchain & Runtime Environment
- **Target Vintage Story Version:** `1.22.7`
- **Target Framework:** `net10.0` (verified from `$(VINTAGE_STORY)\Vintagestory.runtimeconfig.json`).
- **Installed .NET SDK:** `10.0.404` (`dotnet` CLI).
- **Installation Path:** `$env:VINTAGE_STORY` defaults to `C:\Users\jonpc\AppData\Roaming\Vintagestory`.
- **Official Mod Template:** `dotnet new vsmod` creates:
  - `GalacticStoryCore/GalacticStoryCore.csproj` with `<OutputPath>bin\$(Configuration)\Mods\mod</OutputPath>` and `<AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>`.
  - `CakeBuild/` packaging project + root `build.ps1` / `build.sh`.
  - **Template gotcha:** By default, `dotnet new vsmod` copies `modinfo.json` and `modicon.png` to `OutputPath`, but does **not** copy `assets/` (relying on `--addOrigin` in `launchSettings.json`). We added `<Content Include="assets\**\*">` with `PreserveNewest` to `GalacticStoryCore.csproj` so `bin\$(Configuration)\Mods\mod` is a self-contained unpacked mod folder loadable via `--addModPath` alone.

---

## 2. Reference Sources & API Verification
- **Local Cloned Repos (`refs/`, gitignored):**
  - `refs/vsapi`, `refs/vssurvivalmod`, `refs/vsessentialsmod`
  - **Repo branching quirk:** The official `anegostudios/*` GitHub repos do **not** publish semver tags like `1.22.7`; releases track the `stable` branch.
  - **Version lag quirk:** As of bootstrap, `refs/vsapi/Config/GameVersion.cs` (`stable` branch) reported `OverallVersion = "1.20.11"`, while the installed binary is `1.22.7`. Treat `refs/*` as architectural reference and always double-check exact 1.22.7 method signatures against `$(VINTAGE_STORY)\VintagestoryAPI.xml` (or decompilation/reflection of `VintagestoryAPI.dll` / `Mods/VSSurvivalMod.dll`) when an API looks unfamiliar or changed.

---

## 3. Headless Server & Isolated Dev Data
- **Server executable:** `$(VINTAGE_STORY)\VintagestoryServer.exe` (verified `1.22.7`).
- **Key CLI flags:**
  - `--dataPath <dir>` — isolates `Saves/`, `Logs/`, `serverconfig.json`, `ModConfig/` away from `%APPDATA%\VintagestoryData`.
  - `--logPath <absolute-dir>` — overrides log directory (must be an absolute path).
  - `--addModPath <dir>` — points to the parent directory containing unpacked or zipped mods (e.g., `GalacticStoryCore\bin\Debug\Mods`, which contains `mod\GalacticStoryCore.dll` + `modinfo.json` + `assets\`). VS logs this folder as `Mod 'mod' (galacticstorycore)`.
  - `--ip 127.0.0.1 --port <port> --maxclients 1 --reducedthreads` — keeps headless test runs local, lightweight, and port-isolated.
- **PowerShell `Start-Process` quirk:** Calling `WaitForExit(timeoutMs)` on a `Start-Process -PassThru` object leaves `$proc.ExitCode` as `$null` on Windows unless `$null = $proc.Handle` is read before exit and parameterless `$proc.WaitForExit()` is called once finished.
- **Immediate `ShutDown()` in `EnumServerRunPhase.RunGame`:** Calling `sapi.Server.ShutDown()` synchronously on `RunGame` logs a harmless ~13s `Server suspend requested, but reached max wait time` warning while background chunk/worldgen threads finish initializing, then stops cleanly (`ExitCode = 0`).
- **Windows Antigravity Sandbox Note:** Any command touching `C:\Users\jonpc\AppData\Roaming\Vintagestory`, NuGet/template caches (`%USERPROFILE%\.templateengine`), GitHub network, or launching `VintagestoryServer.exe` needs `BypassSandbox: true` in agent tool calls.

---

## 4. Shapes & JSON Assets
- **`game:multiblock` vertical range:** `assets/game/blocktypes/multiblock.json` defines `dy` states `["n2", "n1", "0", "p1", "p2", "p3"]`, so a `1x4x1` monolithic multiblock with `cposition: { x: 0, y: 0, z: 0 }` is natively valid without custom filler blocks.
- **`AssetLocation.ToShortString()` vs `ToString()`:** `ToShortString()` omits the `"game:"` domain prefix for vanilla assets (e.g., `"plank-oak"`), while `ToString()` returns `"game:plank-oak"`. Always use `ToString()` (or `AssetLocation.Create`) when comparing full `"game:..."` codes.

---

## 5. BlockEntities & Containers
- **Silent removal vs breaking:** `BlockEntityContainer.OnBlockBroken` drops inventory into the world, whereas `IBlockAccessor.SetBlock(0, pos)` triggers `OnBlockRemoved` without dropping items. Always close open player inventories (`InventoryManager.CloseInventory` + `EnumBlockEntityPacketId.Close`) before calling `SetBlock(0, pos)`.
- **`EnumBlockEntityPacketId` namespace:** Defined in `Vintagestory.API.Client`, even when referenced server-side for `SendBlockEntityPacket`.
- **Single-block vs Trunk chests:** Vanilla double chests use `BlockGenericTypedContainerTrunk` (which also implements `IMultiBlockColSelBoxes`). Single chests (`BlockGenericTypedContainer`) and crates (`BlockCrate`) store Y-rotation in `TreeAttribute` float `"meshAngle"` (radians).
- **Barrels:** `BlockEntityBarrel` stores solid input in `Inventory[0]`, liquid in `Inventory[1]` (`game:waterportion` etc.), and sealing state in `"sealed"` / `"sealedSinceTotalHours"`—all preserved across `ToTreeAttributes` / `FromTreeAttributes`.
- **Crates (`BlockCrate` / `BlockEntityCrate`):** Default `capi.Tesselator.TesselateBlock(payloadBlock, ...)` fails to bind crate wood textures (`curType` is unset on the block until `GenMesh` runs). Tesselate carried crates via `BlockCrate.GenMesh(capi, contentStack, type, label, lidState, crate.Props[type].Shape, new Vec3f())`, extracting `"type"`, `"label"`, `"lidState"`, and the first non-empty inventory stack (`lidState != "closed"`) from the captured `TreeAttribute`.
- **`BlockEntityCrate.FromTreeAttributes` mesh-before-inventory quirk (`1.22.7`):** Vanilla `BlockEntityCrate.FromTreeAttributes` calls `loadOrCreateMesh()` before `base.FromTreeAttributes(...)` populates `inventory`. After programmatic placement (`SetBlock` + `FromTreeAttributes` + `MarkDirty(true)`), schedule a ~50ms follow-up `MarkDirty(true)` so clients re-tesselate open crates with their contents visible (`CranePayloadService.TryPlace`).

---

## 6. Mounts & Input Controls
- **`IMountable` in VS `1.22.7`:** Compared to `refs/vsapi` (`1.20.11`), `1.22.7` requires two additional properties on `IMountable`: `double StepPitch { get; }` and `EntityControls? ControllingControls { get; }`.
- **`BlockBehaviorMultiblock` with `SetBlock`:** `IBlockAccessor.SetBlock` does not automatically invoke `Block.OnBlockPlaced` for programmatic placement in tests; call `block.OnBlockPlaced(world, pos)` when spawning a multiblock structure from code.
- **Minimap `PrefersUngrabbedMouse` trap:** `GuiDialogWorldMap` (the HUD minimap) stays inside `capi.OpenedGuis` continuously in `EnumDialogType.HUD` mode while hardcoding `PrefersUngrabbedMouse => true`. Never gate gameplay input handlers by scanning `capi.OpenedGuis` for `PrefersUngrabbedMouse` — gate on `capi.Input.MouseGrabbed && !capi.IsGamePaused` instead.
- **Custom keybind support & seat routing split:** While mounted on an `IMountableSeat`, Vintage Story routes movement, jump, and sneak (`Forward`, `Backward`, `Left`, `Right`, `Jump`, `Sneak`) directly into `IMountableSeat.Controls` (both its boolean properties and `Controls.OnAction`), bypassing `capi.Input.InWorldAction`. Conversely, mouse button clicks (`LeftMouseDown`, `RightMouseDown`, `InWorldLeftMouseDown`, `InWorldRightMouseDown`) continue flowing through `capi.Input.InWorldAction`. Read both using `EnumEntityAction` / `EntityControls` so custom keybindings work automatically.
- **`EntityControls.AttemptToggleAction` `PreventDefault` trap:** In `EntityControls.cs`, setting `handled = EnumHandling.PreventDefault` inside `Controls.OnAction` aborts before `flags[(int)action] = on` executes — which means the key-release event (`on == false`) is suppressed and never fires! Always leave `handled = EnumHandling.PassThrough` in `OnSeatControls` for actions whose release edge you need to observe.

---

## 7. Client / Server Sync
- **Network channel registration order:** Client and server must call `RegisterMessageType<T>()` in the exact same order on `ModConstants.CraneChannelName` (`galacticstorycore:crane`).
- **`IInputAPI.OpenedGuis`:** Typed as `IEnumerable<object>` in `1.22.7` (do not assume `.Count` without LINQ).

---

## 8. Entities & Underwater Breathing (`1.22.7`)
- **`Entity.ServerPos` / `Entity.SidedPos` deprecation:** In VS `1.22.7`, both `Entity.ServerPos` and `Entity.SidedPos` are marked `[Obsolete("Use Pos instead.")]` across common/server/client entity code. Use `entity.Pos` for zero-warning compatibility.
- **`Entity.LocalEyePos` vs `IMountableSeat.LocalEyePos`:** `Entity` defines `Vec3d LocalEyePos`, whereas `IMountableSeat` defines `Vec3f LocalEyePos`. When implementing `IMountableSeat` directly on an `Entity` subclass, use explicit interface implementation (`Vec3f IMountableSeat.LocalEyePos => ...;`).
- **Crane-latched rideable entities (`EntityBehaviorInterpolatePosition`):** `BehaviorInterpolatePosition` skips updating positions when `mountableSupplier.Controller == localPlayer`. Omitting `interpolateposition` and updating `entity.Pos` directly inside `CraneRenderer` during `EnumRenderStage.Before` keeps the crane hook, cage/bell mesh, and rider camera pixel-locked.
- **Pitch glue & underwater breath:** `game:glueportion-pitch-hot` can be inspected inside `IBlockMealContainer` (cooking pot/bowl), `BlockLiquidContainerBase` (bucket), or direct item stacks; replenishing rider breath inside a sealed diving bell works natively via `EntityBehaviorBreathe` (`HasAir = true; Oxygen = MaxOxygen`) with `1000` oxygen units = `1.0` second of air.
- **`EntityBehaviorRepulseAgents` on custom entities:** Requires `public override bool IsCreature => true;` for `EntityPartitioning` spatial queries, plus calling `AfterPhysicsTick?.Invoke();` during `OnGameTick` and synced crane moves when not using standard `passivephysics` (otherwise `ownPosRepulseX/Y/Z` stays at `0,0,0`).
- **Scroll-wheel input gating:** `IClientEventAPI.MouseWheelMove` receives `MouseWheelEventArgs` (`deltaPrecise` / `delta`, `e.SetHandled(true)`). Checking `e.SetHandled(true)` while mounted on the crane prevents hotbar slot cycling while rolling the trolley.
- **Left-clicking custom nonliving entities:** Attack clicks invoke `Entity.OnInteract(..., EnumInteractMode.Attack)` rather than `ReceiveDamage` when there is no damage-receiving behavior/health pipeline; handle both `OnInteract` (`EnumInteractMode.Attack`) and `ReceiveDamage` for consistent Creative/Survival dismantling.
- **`EntityBehaviorAttachable` `selectionBoxes` vs `wearableSlots` 1-to-1 Index Alignment:** Vanilla `EntityBehaviorAttachable.GetInteractionHelp` and `TryAttach` index `wearableSlots[es.SelectionBoxIndex - 1]` directly against `behaviorConfigs.selectionboxes.selectionBoxes`. Any extra or out-of-order entry in `selectionBoxes` causes an `IndexOutOfRangeException` on hover (`AttachableInteractionHelp`) or slot mismatch on `Ctrl+RMB` attach/detach. Keep `selectionBoxes[i]` aligned 1-to-1 with `wearableSlots[i].attachmentPointCode`.
- **`EntityBehaviorAttachable.OnInteract` pass-through (`1.22.7`):** Even after `IAttachedInteractions` (such as `BlockCrate`) handles an interaction, `EntityBehaviorAttachable.OnInteract` can exit with `EnumHandling.PassThrough` when `!CtrlKey`. Always gate custom entity right-click actions on `(byEntity as EntityPlayer)?.EntitySelection?.SelectionBoxIndex` so interacting with a mounted container slot cannot collide with vehicle/mechanism controls.
- **`ServerSystemInventory.HandleHandInteraction` Drops `EntitySelection.SelectionBoxIndex` (`1.22.7`):** Although `ClientMain.SendHandInteraction` serializes `EntitySelection.SelectionBoxIndex`, `ServerSystemInventory.HandleHandInteraction` only copies `SelectionBoxIndex` to `BlockSelection` and constructs the server `EntitySelection` with `SelectionBoxIndex == 0`, preserving only `HitPosition` (offset from `entity.Pos.XYZ`). Server-side `CollectibleBehavior.OnHeldInteract*` hooks targeting specific entity selection boxes must resolve slots via `EntitySelection.HitPosition` when `SelectionBoxIndex <= 0`.
- **`EntityBehaviorContainer.addGearToShape` `IsAttachable` Render Gate (`1.22.7`):** `EntityBehaviorContainer.addGearToShape` skips step-parenting any attached item whose `IAttachableToEntity.IsAttachable(entity, itemStack)` returns `false`, making later in-slot stages invisible. Multi-stage in-slot attachables (like `ItemSailboatDavit`) must return `true` from `IsAttachable` for all in-slot stages and enforce initial-stage placement rules in `IAttachedInteractions.OnTryAttach` instead.
- **Vehicle-attached barrel/crate interior contents:** Vanilla `EntityBehaviorAttachable` / `EntityBehaviorRideableAccessories` only step-parent outer container shells onto `ParentElement` (`apap.AnimModelMatrix` maps `(0..1)` block space directly to `ParentElement.From`), omitting interior fill meshes. `VehicleCargoContentsRenderer` + `PayloadMeshHelper` overlay unsealed barrel liquid/solid fills and open-crate contents on both `EntityHandCart` and `EntityBoat`.
- **`EntityBehaviorSelectionBoxes.IntersectsRay` Distance & Behavior Fall-Through (`1.22.7`):** Vanilla `EntityBehaviorSelectionBoxes.IntersectsRay` returns `hitPositionAABBSpace.Length()` (distance from entity origin rather than `ray.origin`) and sets `EnumHandling.PreventDefault` instead of `PreventSubsequent`. Because `Entity.IntersectsRay` keeps iterating trailing behaviors (such as `attachable` / `rideableaccessories`), base `EntityBehavior.IntersectsRay` overwrites `out intersectionDistance = 0.0`, causing farther entities or blocks to tie/win ray selection. `CargoFixHarmonyPatches` postfixes `EntityBehaviorSelectionBoxes.IntersectsRay` to compute `ray.origin.SquareDistanceTo(intersectionTester.hitPosition)` and set `EnumHandling.PreventSubsequent`.
- **Custom Moving Entities Without `passivephysics` Chunk Index Lag (`1.22.7`):** `GameMain.GetEntitiesAround` (used by `RayTraceForSelection`) queries per-chunk `chunk.Entities`, while `ClientSystemEntities.UpdateEvery1000ms` only updates `InChunkIndex3d` once per second. Moving entities that update `Pos` directly without `passivephysics` (like `EntityHandCart`) must check `World.ChunkProvider.ChunkIndex3D(Pos) != InChunkIndex3d` and call `World.UpdateEntityChunk(this, newChunkIdx)` on tick so look selection never drops across chunk borders.

---

## 9. Optics, Grinding Wheel & Rocket Entities (`1.22.7`)
- **Vanilla Grinding Wheel JSON Patching & Power Check:** `game:blocktypes/mechanics/grindingwheel.json` uses `BEBehaviorMPConsumer` (`Vintagestory.GameContent.Mechanics`). Patching `/behaviors/-` injects a custom `BlockBehavior` (`GalacticStoryCore.LensGrinding`) for metadata/helpers, while custom wheel interactions require subclassing `BlockGrindingWheel` via `/class` patch (see below); inspect `blockEntity.GetBehavior<BEBehaviorMPConsumer>()?.TrueSpeed` to gate powered operation while leaving sword sharpening untouched when sand/quartz aren't held.
- **Client Settings Keys (`fieldOfView` & `mouseSensivity`):** Vanilla `1.22.7` spells the mouse sensitivity int setting `"mouseSensivity"` (without the third `i`) and FoV `"fieldOfView"` in `capi.Settings.Int`. Always save and restore both on spyglass zoom exit/pause/`LeaveWorld`/`Dispose`.
- **Verified Vanilla `1.22.7` Texture/Block Codes:** Brass sheet texture is `game:block/metal/sheet-plain/brass3` (no `brass1` exists), quartz glass is `game:block/glass/quartz` (`glass-quartz` block), plain linen block is `game:linen-normal-down` (`"type": "block"`), and `sapi.WorldManager.LandClaims` replaces deprecated `ISaveGame.LandClaims`.
- **`EntityShapeRenderer` Rotation Order:** `EntityShapeRenderer` applies `+90°` to `entity.Pos.Yaw` (`yaw = Pos.Yaw + (rotY + 90) * DEG2RAD`) and evaluates `RotateX(bodyPitch)` before `RotateY(yaw)`, then `esr.xangle` *after* `RotateY(yaw)`. Setting `"rotateY": -90` on the entity JSON shape and setting `Pos.Yaw = yawRad` + `esr.xangle = MathF.PI * 0.5f - pitchRad` keeps vertical (`+Y`) rocket meshes aligned accurately with arbitrary 3D velocity vectors.
- **Custom `IRenderer` Shadow-Pass Sampler Name (`"tex2d"` vs `"tex"`):** During `EnumRenderStage.Opaque` (`IStandardShaderProgram`), `RenderMultiTextureMesh` binds textures on `"tex"`, whereas during `EnumRenderStage.ShadowNear` / `ShadowFar` the shadow shader requires `"tex2d"` (passing `"tex"` throws `KeyNotFoundException` on render).
- **Offhand Sand & Tool Rack / Wall Leaning (`1.22.7`):** Vanilla `game:blocktypes/stone/sand.json` lacks offhand `storageFlags`; patching `/storageFlags` to `257` (`General | Offhand`, matching `lantern.json`) allows placing sand in the offhand slot. For custom items to mount on tool racks and lean against 1-block walls, add `"rackable": true`, `"toolrackTransform"`, `"groundStorageTransform"`, and `"GroundStorable"` (`layout: "WallHalves", wallOffY: 1, ctrlKey: true`), and call `base.OnHeldInteractStart` before custom right-click held logic (see [docs/conventions/handheld-tool.md](./conventions/handheld-tool.md)). Note: `BEToolrack` scales by `0.6`, offsets `Y` by `0.433f`, then rotates `(0, 0, PI/2)` so item `+Y` in `toolrackTransform` maps radially OUTWARD toward `+Z` (lower `translation.y` pulls out from the wall); similarly in `WallHalves` `BEGroundStorage`, the wall lies toward `+Z = 1.0`.
- **`BlockGrindingWheel` Skips `BlockBehavior` Interact Hooks (`1.22.7`):** Vanilla `BlockGrindingWheel.OnBlockInteractStart` returns `true` directly and `OnBlockInteractStep` calls `BlockEntityGrindingWheel.OnInteractStep` without `base.OnBlockInteract*`. Custom wheel interactions must subclass `BlockGrindingWheel` and patch `/class` instead of only appending a `BlockBehavior`.
- **`CollectibleObject.OnHeldInteractStep` Falls Through to Eating (`1.22.7`):** `CollectibleObject.OnHeldInteractStep` falls through to `tryEatStep`, which returns `false` on non-food items — calling `base.OnHeldInteractStep` and returning `false` on its result immediately cancels continuous right-click hold items like the spyglass every frame.
- **`IServerWorldAccessor.CreateExplosion` Inside a Solid Block Cell (`1.22.7`):** Calling `CreateExplosion` with `blastPos` equal to a solid `hitBlockPos` starts all damage/destruction rays inside that single block's blast resistance and zeroes out the explosion at small radii (`1.5–2.4`). Always detonate at `lastAirPos` (the open-air cell right before the struck surface, matching `BlockEntityBomb.Combust`).


---

## 10. Multi-Mod Solution & Packaging Quirks (`1.22.7`)
- **MSBuild `<ProjectReference>` + `<Content>` Transitive Overwrite Trap:** When mod `.csproj` files mark `<Content Include="modinfo.json">` and `<Content Include="assets\**\*">` with `CopyToOutputDirectory="PreserveNewest"`, referencing an upstream mod via normal `<ProjectReference>` copies the upstream mod's `modinfo.json` and `assets\` into the downstream mod's `OutputPath` even when `<Private>false</Private>` is set! If `Astronautica` (or a future compat bridge) needs compile-time access to `Naturalia` / `Mechanica` C# types, reference the built assembly via `<Reference HintPath="...">` with `<Private>false</Private>` (or set `<ExcludeAssets>contentFiles</ExcludeAssets>` / `ReferenceOutputAssembly` appropriately and verify `bin/` contains only one `modinfo.json`).
- **Multi-Mod Headless Smoke Test Isolation (`VS_SMOKE_TEST_TARGET`):** Calling `sapi.Server.ShutDown()` from multiple loaded mods on `EnumServerRunPhase.RunGame` creates a race where one mod shuts down the server before another finishes. Gate each mod's `#if DEBUG` smoke test hook on matching `VS_SMOKE_TEST_TARGET=<modid>` and stage separate mod subsets per profile via `scripts/headless-smoke-test.ps1`.
- **Vanilla Sailboat Sail State & Harmony Assembly (`1.22.7`):** `EntityBoat` stores sail state in `WatchedAttributes.GetInt("sailPosition", 0)` (`0` = furled, `1` = half, `2` = full) and toggles it via `LowerMastAP` inside `EntityBoat.OnInteract`. Harmony is bundled at `$(VINTAGE_STORY)\Lib\0Harmony.dll` (`HarmonyLib`); because singleplayer runs client and server `ICoreAPI` in one process, Harmony patches must be reference-counted in `AppDomain.CurrentDomain` rather than blindly unpatched on single-side `Dispose()`.
- **Dynamically Attached `CollectibleBehavior` Serialization (`BlockTypeNet.ReadBlockTypePacket`, `1.22.7`):** Any `CollectibleBehavior` appended programmatically during `AssetsFinalize` (e.g., `CargoFixConstants.BoatableBarrelBehaviorName` on `game:barrel`) **must** be `public` (with a public 1-arg `(CollectibleObject)` constructor), registered on both client and server via `api.RegisterCollectibleBehaviorClass(...)` in `Start()`, and initialized with `Initialize(new JsonObject(new JObject()))` before `OnLoaded(api)`. Otherwise the server serializes a `null` behavior code into `Packet_BlockType` and `BlockTypeNet.ReadBlockTypePacket` throws `ArgumentNullException` on client load.
