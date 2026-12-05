# Milestone 3 Spec — Bronze Optics, First Rockets, Sailboat Davit & Crane Explosives

> **Status:** Active target spec on branch `m3-rockets-optics-davit` (`GalacticStoryCore` v0.3).
> **Creative North Star:** [vision.md](./vision.md)
> **Macro Roadmap:** [roadmap.md](./roadmap.md)
> **Previous Milestone:** [milestone-2.md](./milestone-2.md) (`v0.2.0-m2`)

---

## 1. Goal & Phased Delivery
Milestone 3 establishes our early **Optics & Rocketry toeholds (M3a)** alongside expanding our Bronze Age heavy-rigging loop to **offshore sailboats and vertical shaft/underwater blasting (M3b)**:

- **Phase M3a — Bronze Age Optics & First Rockets:**
  - **Grinding Wheel Lens Shaping:** Use vanilla `1.22` mechanically powered Grinding Wheels (`grindingwheel-*`) with clear quartz/glass in the main hand and sand in the offhand to grind **Ground Quartz Lenses**.
  - **Brass Spyglass:** Crafted from 2 Ground Quartz Lenses + Brass Plate + Resin + Beeswax; provides fixed **`4.5×`** magnification with dampened mouse sensitivity and a circular brass vignette overlay.
  - **Portable Timber Launch Rail & Basic Black-Powder Rocket:** Hand-placeable, easily hand-breakable aimable rail (`35°`–`85°` pitch, `22.5°` yaw steps); load a primitive black-powder rocket, ignite its fuse separately with a torch/firestarter, step clear of the **exhaust backblast cone**, and observe primitive slightly-inaccurate rocket physics through coasting and **lithobraking** impact.
- **Phase M3b — Sailboat Davit Crane, Crane Explosives & Offshore Salvage:**
  - **Sailboat-Mounted Davit Crane:** Mountable into vanilla sailboat deck slots (`Left/Right Storage 1..4`) with a dedicated winch seat, reusing our dock crane controls (`A`/`D`, Scroll, `W`/`S`, `RMB`, `Shift`), prow anchor counterweight/stabilization, lowered-cable sailing drag, ship-to-world & seabed-to-deck cargo transfer, and Diving Bell deck stowage.
  - **Crane-Dropped Boring & Depth Charges:** Crane-attachable & ignitable vanilla **Ore Blasting Bombs** (auto-drop straight down on ignition for clean vertical shaft boring) + watertight **Depth Charges**.
  - **Creative-Placed Ocean Salvage Test Targets:** Creative-only weighted salvage crates and armored wreck hull blocks for testing deep-water recovery and depth-charge breaching (zero worldgen).

- **Target Vintage Story Version:** `1.22.7` (`.NET 10`, `net10.0`)
- **Zero Worldgen:** Drop-in safe for existing saves; 100% vanilla progression materials.

---

## 2. Phase M3a — Bronze Age Optics & First Rockets

### 2.1 Grinding Wheel Lens Shaping & Brass Spyglass
- **In-World Grinding (`GalacticStoryCore.GrindingWheel`):**
  - Subclasses vanilla `BlockGrindingWheel` (`game:blocktypes/mechanics/grindingwheel.json` `/class` patch).
  - Requires holding a valid lens blank (`game:clearquartz`, `game:glass-plain`, or `game:glassslab-plain*`) in the main hand, any `game:sand-*` in the offhand, and a mechanically powered wheel (`BEBehaviorMPConsumer.TrueSpeed >= 0.05`).
  - Holding `Right-Click` grinds for ~3 seconds (scaled inversely with wheel speed, `[0.5× .. 2.5×]`), spawning quartz dust/sparks and consuming `1` blank + `1` sand to yield `1× galacticstorycore:quartzlens`.
  - Leaves vanilla sword sharpening untouched when sand/quartz aren't held.
- **Brass Spyglass (`galacticstorycore:brassspyglass`):**
  - Crafted in grid from **2 Ground Quartz Lenses**, **1 Brass Plate** (`game:metalplate-brass`), **Resin** (`game:resin`), and **Beeswax** (`game:beeswax`).
  - Holding `Right-Click` activates fixed **`4.5×` optical magnification** (pinhole-equivalent FoV, clamped `[10°..60°]`), proportionally dampens mouse sensitivity (`min 5`), restores exact player settings on release/cancel/slot-swap/disconnect, and renders a crisp circular brass-bezel vignette overlay with subtle outer-edge quartz lens imperfections. Supports vanilla tool racks and `Shift+RMB` 1-block wall leaning (`GroundStorable` `WallHalves`).

### 2.2 Portable Launch Rail & Basic Black-Powder Rocket
- **Portable Timber Launch Rail (`galacticstorycore:launchrail`):**
  - Crafted from wood planks, sticks, and rope; placed on any solid block or deck, broken rapidly **by hand** (`resistance: 0.4`, drops rail + loaded unlit rocket).
  - **12-Way A-Frame + Mouse Aiming:** Snaps to `30°` increments on placement and mounts the operator immediately; mouse movement smoothly steers within `BaseYaw ± 45°` yaw and `20°–85°` pitch (default `55°`). `Shift` locks aim and dismounts; `RMB` on the side **Aiming Lever** (or empty rail) remounts anytime regardless of held item.
- **In-World Launch & Ballistics (`EntityBlackPowderRocket`):**
  - **Load:** `RMB` main rail with `galacticstorycore:rocket-blackpowder` (linen + sticks + blasting powder + feathers); empty-hand `RMB` retrieves an unlit rocket.
  - **Ignite:** `RMB` main rail with a Lit Torch (`1.0s` hold) or Firestarter (`IIgnitable`) lights a **`1.5s`** sizzling fuse.
  - **Exhaust Backblast Hazard:** At ignition, entities inside the rear cone (`3.5` blocks behind rail, `32°` half-angle) take minor fire damage (`≤ 2.5 HP`) + knockback amid fiery smoke & sparks.
  - **Primitive Rocket Physics & Lithobraking:** Strictly rail-guided for the first `1.35` blocks, then `1.85s` powered thrust burn (`56 m/s²`) with seeded harmonic wobble, slight drift, gravity (`9.81 m/s²`), wind deflection, and light quadratic air drag (`0.0055`); noses cleanly over past apogee into unpowered ballistic descent and detonates in open air at the struck surface (`RockBlast`, `2.4`b blast radius / `5.5`b injure radius, respecting `LandClaims`).

---

## 3. Phase M3b — Sailboat Davit Crane, Crane Explosives & Offshore Salvage
- **Sailboat Davit Crane:** Mountable into `EntityBoat` `Left/Right Storage 1..4` slots with a dedicated crane winch seat; prow Boat Anchor satisfies solo-winch stability; lowering cable below the waterline severely slows/halts boat motion until retracted; lifts chests/crates/diving bells between deck storage slots and ocean depths.
- **Crane Blasting & Depth Charges:** Attach vanilla Ore Blasting Bombs (`game:bomb-ore`) to a crane hook and ignite them to auto-drop straight down along the shaft axis; craft pitch-sealed Depth Charges for submerged blasting.
- **Creative Ocean Salvage Test Targets:** Creative-only weighted salvage crates and armored wreck blocks for playtesting offshore salvage recovery.

---

## 4. Explicit Non-Goals (Deferred to Milestone 4+)
- Manual foot-pedal power source (`grindingpedal`) and precision in-world optical grinding/polishing laps
- Modular Bronze rocket nosecones (Flare, Line-Throwing Zip-Rope, Proto-Sounding Capsule), physical Data Cylinders, and Drafting Desk
- Multi-stage in-world assembly processes & non-pocketable finished diving bells / elevator cages
- Water-entry splash & ripple visual effects, diving bell water-meniscus tint suppression, elevator lantern/chest slots, and custom audio polish pass
- Variable zoom telescopes (Tripod Theodolite, Rocket Tracker, Lunar Telescope) and Brass Spectroscope
- Custom worldgen underwater wrecks, submarines, or Jonas labs

---

## 5. Verification Gates
1. **Tier 1 Unit Tests (`dotnet test`):**
   - Pure-C# coverage of lens grinding validation & wheel-speed duration scaling, `4.5×` spyglass FoV/sensitivity math & transitions, and rocket pitch/yaw stepping, exhaust cone hazard math, rail guidance, primitive wobble divergence, and ballistic lithobraking arc.
2. **Tier 2 Headless Server Integration Test (`scripts/headless-smoke-test.ps1`):**
   - Automated VS `1.22.7` server suite verifying:
     - Grinding wheel JSON patch + unpowered fail vs. powered clear-quartz + sand → `quartzlens`.
     - Spyglass, lens, launch rail, and rocket recipes & items resolve cleanly.
     - Launch rail aiming, rocket loading, fuse countdown, rear exhaust fire damage on test agent, free-flight acceleration, and lithobraking impact detonation + cleanup.
     - M3b sailboat davit mount, prow anchor check, lowered-cable drag, deck slot cargo/bell transfer, and crane-dropped bomb/depth-charge blasting.
3. **Manual Client Playtest:** Verify Grinding Wheel interaction & particles, Spyglass `4.5×` zoom + brass bezel overlay + clean sensitivity restore, and Launch Rail tilt + spark fuse + fiery exhaust + smoky rocket arc & lithobraking blast in-game.
