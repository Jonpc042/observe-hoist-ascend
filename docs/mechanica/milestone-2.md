# Milestone 2 Spec â€” Counterweight, Mineshaft Elevator Cage & Diving Bell

> **Status:** Completed & tagged `v0.2.0-m2` (merged into `main`).
> **Creative North Star:** [vision.md](../trilogy-vision.md)
> **Previous Milestone:** [milestone-1.md](./milestone-1.md) (`v0.1.0-m1`)

## 1. Goal & Phased Delivery
Extend the Tier 1 Pivoting Timber Derrick Crane into a **solo-operable vertical expedition hoist**, delivering two tightly related mechanisms that share ~80% of their underlying rideable chassis:

- **Phase M2a â€” Boat-Anchor Counterweight & Mineshaft Elevator Cage:**
  Solo vertical ascent/descent up to 32 blocks deep while keeping the operator's hands free for combat and tools.
- **Phase M2b â€” Tier 1 Diving Bell:**
  Reuses the exact same rideable hoist chassis and controls inside a hooped-oak, bronze-banded, lead-ballasted, pitch-caulked bell providing an underwater air pocket with tactile warning states.

- **Target Vintage Story Version:** `1.22.7` (`.NET 10`, `net10.0`)
- **Zero Worldgen:** Drop-in safe for existing saves; 100% vanilla ingredients (`anchor-stone`, `glueportion-pitch-hot`, oak timber, bronze/lead plates, rope).

---

## 2. Phase M2a â€” Counterweight & Mineshaft Elevator Cage

### 2.1 Boat-Anchor Counterweight
- **Attachment:** Right-clicking the crane with a vanilla **Boat Anchor** (`game:anchor-*`, e.g. `game:anchor-stone`) hangs it on the crane's rear counter-jib. `Shift + Right-Click` on an unmounted crane (or breaking the crane) returns the anchor cleanly.
- **Compound-Pulley Motion:** As the main cable travels `0.5`â€“`32.0` blocks, the rear anchor moves inversely along a **~2.5-block vertical stroke** beside the mast (block-and-tackle ratio ~12:1). No second shaft is required.
- **Solo-Hoist Gate:** An elevator cage or diving bell can always be lifted, swung, and placed **by the crane operator** even without a counterweightâ€”but **riding solo and winching yourself up/down from inside** requires a Boat Anchor counterweight attached to the crane.

### 2.2 Mineshaft Elevator Cage (Base Tier)
- **Physical Footprint & Weight:** Placed into the world from its heavy item (or assembled in-world); once placed/assembled, it is **crane-only / unpocketable** (cannot be picked up by hand or carried like a regular container).
- **Occupied Pickup & Transport:** The crane can latch onto, hoist, swing, and set down an elevator cage **even while another player is riding inside it**.
- **Unified Controls (Crane & Rideable Hoist Chassis):**
  - **At the Crane Winch:** `A` / `D` swing jib, **Scroll Wheel** translates trolley (`Up` = outward/forward, `Down` = inward/back), **`W` (`Forward`) lowers / extends** cable and **`S` (`Backward`) raises / retracts** cable, **`RMB` (Right-Click)** latches/releases payload, `Shift` dismounts.
  - **Mount / Dismount Inside Cage:** Right-click the cage to step in; **`Shift` (`Sneak`) ALWAYS dismounts**, placing the rider onto solid ground in their look direction (with a **`1.75`b** horizontal fallback offset if mid-air over an empty shaft).
  - **Winch Up / Down Inside Cage:** **`W` (`Forward`) descends at ~8.0 blocks/sec**, **`S` (`Backward`) recalls / ascends at ~4.2 blocks/sec**, using the same downward surface collision stop as M1.1.
  - **Underwater Drag & Feedback:** Any crane-suspended load (hook, chest, cage, diving bell) moving through liquid moves at **50% speed (`0.5Ã—`)**, accompanied by load creaking and surface/floor stop thuds (or a deep bronze bell toll when diving bells stop underwater).
  - **Horizontal Bumping:** Cages and diving bells use `repulseagents` (`movable: false`) so players and creatures physically bump off them.
  - **Combat & Look Freedom:** `EnumMountAngleMode.Unaffected` (free 360Â° camera) and **zero mouse-button interception** (`LMB`/`RMB`, hotbar, shields, bows, and melee weapons remain 100% usable while ascending or descending).

---

## 3. Phase M2b â€” Tier 1 Diving Bell

- **Shared Chassis & Claustrophobic Windowless Design:** Inherits crane latching, occupied transport, standing `IMountableSeat`, unified `W`/`S` solo winch controls (with counterweight), and `Shift` dismount. Enclosed solid oak staves on all four sides (zero windows at Tier 1) over an open 10Ã—10 center hole framed by a perimeter standing ledge and lead ballast rim.
- **Materials & In-World Pitch Caulking:**
  - Crafted/assembled from oak staves, bronze hoops, lead rim ballast, and ropeâ€”starting in an **unsealed** state.
  - Players walk around the bell in-world and apply **hot pitch glue** (`game:glueportion-pitch-hot` from a heated cooking pot/bowl/bucket, matching vanilla `BehaviorReparable` clutter repair audio/feel) across its seams until sealed (`100%` watertight).
  - Unsealed bells can still be hoisted, but do **not** hold an air pocket underwater (and immediately warn the rider with bubbling/leaks).
- **Underwater Air Pocket, Smooth Conservation of Air & Exit Directly Below:**
  - **Capacity:** **180 seconds (3 minutes)** of breathable air while submerged.
  - **Smooth Lung-Routed Conservation of Air:** Air transfers smoothly from the sealed bell's reserve into the rider's lungs (`EntityBehaviorBreathe.Oxygen`) at surface refill rate (**10.0s/s**, `1000` oxygen = `1.0s`), deducting exact equivalent seconds from the bell's `180s` reserve (scaled to support multi-occupant bells/habs cleanly). Rising back into open air refills the bell smoothly.
  - **Warning States:** Audible hissing/bubbling and HUD warnings at **30%** and **10%** remaining air. At **0%** air, the bell stops replenishing oxygen and the player's normal vanilla breath bar begins draining.
  - **Tighter Centered-Below Dismount:** Exiting a diving bell underwater drops the diver **directly centered below** the open bottom rim (`1.8`b down, no horizontal offset). On dry ground or solid seabed, it uses a tight **Â±2 block** search box before falling back to dropping straight below.

---

## 4. Explicit Non-Goals (Deferred to Milestone 3+)
- Stationary `meta-collider` walk-on platforms & bumpable multi-block decks (reserved for larger cranes hosting multi-block working platforms, bundles, and rocket construction scaffolding)
- Non-pocketable / multi-stage in-world construction & deconstruction (making assembled diving bells and elevator cages impossible to carry by hand)
- Refined impact/creak/bell sound pass (custom wet/dry collision sounds and tailored mechanical winch/creak audio)
- Water entry splash and ripple visual/particle effects for hoisted loads
- Visual air-pocket / water-meniscus rendering inside submerged diving bells (suppressing underwater water-fill tint via client render/fog hooks)
- Custom OpenAL acoustic dampening & echo/reverb rules (bell interior acoustics, vacuum dampening, and space suit sound rules)
- Elevator chest, hanging lantern, tool rack slots, and late-game temporal stability module
- Diving bell pitch-seal degradation & re-caulking maintenance
- Multi-stage in-world crane assembly (mast â†’ jib â†’ trolley)
- Sailboat-mounted cranes & heavy salvage wrecks
- Horizontal obstacle collision, 12-angle fine rotation, or swivel-hook controls
- Custom modded materials (vulcanized resin) or underwater worldgen ruins

---

## 5. Definition of Done (Verification Gates)
1. **Tier 1 Unit Tests (`dotnet test`):** Pure-C# tests for compound counterweight stroke (`0..2.5m` over `0.5..32m`), solo cage vertical travel/floor-stop, and diving bell air drain/refill/30%-10% warning state machine.
2. **Tier 2 Headless Server Integration Test (`scripts/headless-smoke-test.ps1`):** Automated VS `1.22.7` server suite verifying:
   - Attaching/removing `game:anchor-stone` toggles solo-hoist permission.
   - Crane picks up, rotates, and sets down an occupied `EntityHoistCage` without unseating the rider.
   - Unsealed diving bell fails to protect underwater; applying `game:glueportion-pitch-hot` seals it.
   - Sealed diving bell underwater preserves rider `Oxygen` for 180s equivalent ticks, triggers 30%/10% warning states, depletes to 0, and refills upon surfacing.
3. **Manual Client Playtest:** Verify counterweight motion on mast rear, shield/sword combat while ascending with `W`/`S`, `Shift` dismount, pitch-caulking visual/audio feedback, and diving bell underwater immersion.
