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
- **Crates (`BlockCrate` / `BlockEntityCrate`):** Default `capi.Tesselator.TesselateBlock(payloadBlock, ...)` fails to bind crate wood textures (`curType` is unset on the block until `GenMesh` runs). Tesselate carried crates via `BlockCrate.GenMesh(capi, null, type, label, lidState, crate.Props[type].Shape, new Vec3f())`, extracting `"type"`, `"label"`, and `"lidState"` from the captured `TreeAttribute`.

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
