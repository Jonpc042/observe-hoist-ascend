# Mechanica Milestone 2: Counterweight, Elevator Cage, and Diving Bell

Completed and tagged `v0.2.0-m2` (merged into `main`). See [trilogy-vision.md](../trilogy-vision.md) and [milestone-1.md](./milestone-1.md).

## 1. Goal and Phased Delivery
Extend the Pivoting Timber Derrick Crane into a solo-operable vertical expedition hoist with two rigs sharing the same rideable chassis (`Vintage Story` `1.22.7`, `net10.0`, zero worldgen, vanilla materials: `anchor-stone`, `glueportion-pitch-hot`, oak timber, bronze/lead plates, rope):

- **Phase M2a (Boat-Anchor Counterweight and Mineshaft Elevator Cage):** Solo ascent/descent up to 32 blocks deep while keeping both hands free for weapons and tools.
- **Phase M2b (Tier 1 Diving Bell):** Reuses the same rideable hoist chassis and controls inside a hooped-oak, bronze-banded, lead-ballasted, pitch-caulked bell with an underwater air pocket and warning cues.

## 2. Phase M2a: Counterweight and Mineshaft Elevator Cage

### 2.1 Boat-Anchor Counterweight
- Right-clicking the crane with a vanilla Boat Anchor (`game:anchor-*`, such as `game:anchor-stone`) hangs it on the rear counter-jib. `Shift + Right-Click` on an unmounted crane (or breaking the crane) returns the anchor.
- As the main cable travels `0.5` to `32.0` blocks, the rear anchor moves inversely along a ~2.5-block vertical stroke beside the mast (~12:1 block-and-tackle ratio).
- A crane operator can always lift, swing, and place an elevator cage or diving bell without a counterweight, but riding solo and winching from inside requires a Boat Anchor counterweight.

### 2.2 Mineshaft Elevator Cage
- Placed from its item (or built in-world in M3); once placed, it cannot be pocketed by hand.
- The crane can latch, hoist, swing, and place an elevator cage even while another player is inside it.
- **Crane and Rideable Hoist Controls:**
  - **At the Crane Winch:** `A`/`D` swing jib, Scroll Wheel moves trolley (`Up` outward, `Down` inward), `W` (`Forward`) lowers cable, `S` (`Backward`) raises cable, `RMB` latches/releases Cargo, `Shift` dismounts.
  - **Inside Cage:** Right-click to step in; `Shift` (`Sneak`) dismounts onto solid ground in the rider's look direction (with a `1.75b` horizontal fallback offset if over an empty shaft).
  - **Solo Winch Inside Cage:** `W` descends at ~8.0 blocks/sec, `S` ascends at ~4.2 blocks/sec, using the same downward surface stop as M1.1.
- **Underwater Drag and Audio:** Any crane-suspended load in liquid moves at 50% speed (`0.5x`), with load creaking and surface/floor stop thuds (or a bronze bell toll when diving bells stop underwater).
- **Collision and Combat:** Uses `repulseagents` (`movable: false`) so entities bump off the cage. `EnumMountAngleMode.Unaffected` gives free 360° look and leaves `LMB`/`RMB`, hotbar, shields, bows, and melee weapons completely usable.

## 3. Phase M2b: Tier 1 Diving Bell

- **Shared Chassis:** Inherits crane latching, occupied transport, standing `IMountableSeat`, `W`/`S` solo winch controls (with counterweight), and `Shift` dismount. Enclosed oak staves on all four sides (no windows at Tier 1) over an open 10x10 bottom hole framed by a perimeter standing ledge and lead ballast rim.
- **Materials and Pitch Caulking:**
  - Built from oak staves, bronze hoops, lead rim ballast, and rope, starting unsealed.
  - Apply hot pitch glue (`game:glueportion-pitch-hot` from a heated cooking pot, bowl, or bucket, matching `BehaviorReparable` repair audio/feel) around the seams until watertight.
  - Unsealed bells can still be hoisted, but do not hold an air pocket underwater and warn the rider with leaks/bubbling.
- **Underwater Air Pocket and Exit:**
  - **Capacity:** 180 seconds (3 minutes) of breathable air while submerged.
  - **Conservation of Air:** Air transfers from the sealed bell's reserve into the rider's lungs (`EntityBehaviorBreathe.Oxygen`) at surface refill rate (`10.0s/s`, `1000` oxygen = `1.0s`), deducting equivalent seconds from the `180s` reserve (scaled for multi-occupant bells/habs). Rising into open air refills the bell.
  - **Warnings:** Hissing/bubbling and HUD warnings at 30% and 10% air. At 0%, the bell stops refilling oxygen and the rider's vanilla breath bar drains.
  - **Centered-Below Exit:** Exiting underwater drops the diver centered below the bottom rim (`1.8b` down, no horizontal offset). On dry ground or seabed, a tight `±2` block search runs before falling back to dropping straight below.

## 4. Deferred to Milestone 3+
- Stationary `meta-collider` walk-on platforms and bumpable multi-block decks
- Non-pocketable multi-stage in-world construction and deconstruction
- Custom wet/dry impact, creak, and bell sound pass
- Water-entry splash/ripple particles and diving bell water-meniscus visual
- Custom OpenAL acoustic dampening/reverb inside bells, vacuum, and space suits
- Elevator chest, hanging lantern, tool rack slots, and temporal stability module
- Pitch-seal degradation and re-caulking maintenance
- Multi-stage crane assembly, sailboat-mounted davits, heavy salvage wrecks, horizontal collision, 12-angle rotation, vulcanized resin, and underwater worldgen

## 5. Verification Gates
1. **Tier 1 (`dotnet test`):** Counterweight stroke (`0..2.5m` over `0.5..32m`), solo cage travel/floor-stop, and diving bell air drain/refill/30%-10% warning state machine.
2. **Tier 2 (`scripts/headless-smoke-test.ps1`):** Verifies `game:anchor-stone` solo-hoist gate, occupied `EntityHoistCage` transport without unseating, unsealed vs. `game:glueportion-pitch-hot` sealed bell behavior, and 180s air drain/warnings/refill.
3. **Manual Playtest:** Counterweight motion, combat while winching with `W`/`S`, `Shift` dismount, pitch-caulking feedback, and underwater immersion.
