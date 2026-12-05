# Milestone 3 Handoff & Context Anchor

> **Purpose:** Load-bearing handoff file for starting a clean Milestone 3 chat without losing design context, playtest decisions, or technical state.
> **Branch:** `m3-rockets-optics-davit` (branched from `main` at `4e4a4c7` / `v0.2.0-m2`, currently uncommitted working tree pending M3a sign-off)
> **Related Docs:** [vision.md](./vision.md) | [roadmap.md](./roadmap.md) | [milestone-3.md](./milestone-3.md) | [vs-quirks.md](./vs-quirks.md)

---

## 1. Current Phase Status
- **Phase M3a (Optics & First Rockets):** Implemented and updated after Playtest Pass 2 fixes. Ready for in-game verification:
  1. **Grinding Wheel Quartz Lens Shaping** (`BlockLensGrindingWheel` subclassing vanilla `BlockGrindingWheel`):
     - Input: **Shift + Right-Click and hold** (`PlacedPriorityInteract = true` so `glass-plain` blocks don't build instead of grinding).
     - Main hand: `Clear Quartz` or `Plain Glass` (`quartzglass`/`glass-quartz` intentionally removed — sticks + quartz didn't fit a lens).
     - Offhand: **any** `sand-*` variant (`sand-offhand.json` patches `storageFlags: 257`).
     - Requires mechanical power (`BEBehaviorMPConsumer.TrueSpeed >= 0.05`). Leaves vanilla sword sharpening untouched.
     - Managed looping grind sound (`ILoadedSound` fading out immediately on stop/cancel), halved white glass dust, and dynamic sand particles inheriting color directly from the held offhand sand block/item (`ColorByBlock` / `GetRandomColor`).
  2. **Brass Spyglass** (`ItemBrassSpyglass` + `SpyglassZoomController` + `HudElementSpyglassInfo`):
     - Fixed `4.5×` optical zoom with smoothstep transition, dampened sensitivity, `1024×1024` circular brass vignette without artificial crosshair ticks, 2× wider gradual outer quartz frosting, upper-left branching hairline crack, and lower-right air bubble (center sightline clear).
     - Extended **50-meter** mouse-over block & entity info HUD (`HudElementSpyglassInfo`) while zoomed in beyond normal picking reach.
     - Unified vanilla tool controls: `toolrackTransform` (`y: 0.44` aligned to vanilla Stone Knife depth) and **Shift+Alt/Ctrl+RMB** wall leaning (`GroundStorable` `WallHalves`, `ctrlKey: true`) with zero activation flicker on placement (`OnHeldInteractStep` never initiates aiming, and `OnHeldInteractStart` detects consumed/reduced slots).
  3. **Portable A-Frame Timber Launch Rail & Black-Powder Rocket**:
     - Redesigned onto a compact **A-Frame stand** (`launchrail-base.json`) with a thin open **V-shaped guide rail** (`launchrail-trough.json`) and a visible side **Aiming Lever** so the mounted rocket, copper collar, fins, and fuse are clearly visible.
     - **12-way placement** (`30°` steps) + immediate **mount-to-aim** on placement: mouse movement snaps camera to rail direction and smoothly steers within **BaseYaw `±45°`** yaw and **`20°–85°`** pitch (`LaunchRailInputHandler`).
     - **`Shift`** locks aim and dismounts right behind the rail; **RMB on the Aiming Lever** (box 1, any held item) or on an empty rail remounts to re-aim.
     - **RMB on Main Rail** (box 0): Rocket loads, Empty Hand unloads unlit rocket, Lit Torch ignites in `1.0s` (or Firestarter via `IIgnitable`).
     - Faster `1.5s` fuse burn, higher thrust/range (`ThrustAccel = 56`, `Burn = 1.85s`, lower drag `0.0055`), rear `3.5`b exhaust backblast hazard cone, and fixed `lastAirPos` lithobraking detonation (`RockBlast`, `2.4`b blast / `5.5`b injure radius).

- **Phase M3b (Not Started — Next Up After M3a Playtest Sign-Off):**
  - Sailboat-mounted Davit Crane (`game:entities/nonliving/boat-sailed.json` via `EntityBehaviorRideableAccessories`, dedicated winch seat, prow anchor stabilization, lowered-cable drag, ship ↔ seabed/world cargo & diving bell transfers).
  - Crane-dropped Ore Blasting Bombs (ignite on hook -> auto-drop vertical shaft boring) & pitch-sealed watertight Depth Charges.
  - Creative-only Ocean Salvage Test Targets (weighted crates / armored wreck hull blocks, zero worldgen).

---

## 2. Recent Design Decisions & Open Discussion
- **Mount vs. Right-Click-And-Hold Aiming (Open User Input):**
  - Currently implemented using **`IMountableSeat`** so placement immediately aims, camera snaps to the rail, mouse movement doesn't fight RMB-hold block-break/use, and `Shift` cleanly locks & dismounts. Revisit after playtest if a "click/hold lever to steer without mounting" feels better.
- **Stand Style Choice:** Switched from cross-and-stick to a compact **A-Frame** (`±45°` free aiming arc + `30°` 12-way placement), creating a natural 2-step manual setup while staying light enough to break and carry by hand (`resistance: 0.4`).
- **Scope Guardrails:** Zero worldgen; M4+ items (foot-pedal grinder power, splash/ripples, water-meniscus, non-pocketable cages/bells, modular rocket payloads, data cylinders) remain deferred.

---

## 3. Verification Commands & Files Touched in M3a
- **Build + Unit Tests:** `powershell -ExecutionPolicy Bypass -File scripts/build.ps1` (`.NET 10`, VS `1.22.7`, run outside sandbox).
- **Headless Smoke Test:** `powershell -ExecutionPolicy Bypass -File scripts/headless-smoke-test.ps1` (verifies `[GalacticStoryCore:SmokeTest] PASS` and zero server log errors).
- **Key M3a Files:**
  - Core logic: `GalacticStoryCore/Core/{LensGrindingLogic,SpyglassMath,RocketConfig,RocketBallistics}.cs`
  - Blocks/Items/Entities: `BlockLensGrindingWheel.cs`, `BlockBehaviorLensGrinding.cs`, `ItemBrassSpyglass.cs`, `ItemBlackPowderRocket.cs`, `BlockLaunchRail.cs`, `BlockEntityLaunchRail.cs`, `EntityBlackPowderRocket.cs`
  - Client/Network: `SpyglassZoomController.cs`, `LaunchRailRenderer.cs`, `LaunchRailInputHandler.cs`, `LaunchRailAimPacket.cs`, `CraneNetworkSystem.cs`
  - Tests: `GalacticStoryCore.Tests/Milestone3aTests.cs`, `GalacticStoryCore/Testing/Milestone3aSmokeTests.cs`
