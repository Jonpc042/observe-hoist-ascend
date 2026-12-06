# Astronautica Milestone 1 Spec — Portable Launch Rail & Black-Powder Rocket

> **Status:** Phase 1a implemented (`astronautica` `0.1.0-dev`, migrated from original `GalacticStoryCore` M3a).
> **Trilogy Vision:** [trilogy-vision.md](../trilogy-vision.md)
> **Roadmap:** [roadmap.md](./roadmap.md)

---

## 1. Goal & Scope
Establish `Astronautica`'s Bronze Age rocketry toehold on *Vintage Story* `1.22.7` (`.NET 10`, `net10.0`), verifying dependency integration with `naturalia` and `mechanica` while delivering tactile, slightly-inaccurate black-powder rocketry.

---

## 2. Phase 1a — Implemented Features

### 2.1 Portable A-Frame Timber Launch Rail (`astronautica:launchrail`)
- **Craft & Placement:** Crafted from wood planks, sticks, and rope; placed on any solid block or deck, broken rapidly **by hand** (`resistance: 0.4`, drops rail + loaded unlit rocket).
- **12-Way A-Frame + Mouse Aiming (`BlockLaunchRail`, `BlockEntityLaunchRail`, `LaunchRailInputHandler`, `LaunchRailRenderer`, `RocketNetworkSystem`):**
  - Snaps to `30°` increments (`12`-way placement) and immediately mounts the operator (`IMountableSeat`).
  - Mouse movement smoothly steers within `BaseYaw ± 45°` yaw and `20°–85°` pitch (default `55°`).
  - `Shift` locks aim and dismounts right behind the rail; `RMB` on the side **Aiming Lever** (selection box 1, any held item) or on an empty rail remounts anytime.
  - `RMB` on Main Rail (selection box 0) loads a rocket, unloads an unlit rocket with an empty hand, or ignites the fuse with a Lit Torch (`1.0s` hold) / Firestarter (`IIgnitable`).

### 2.2 Black-Powder Rocket (`astronautica:rocket-blackpowder` / `EntityBlackPowderRocket`)
- **Crafting:** Linen (`game:linen-normal-down`), sticks, blasting powder, and feathers.
- **Ignition & Exhaust Backblast Hazard:** Lighting the fuse triggers a **`1.5s`** sizzling fuse; at launch, entities inside the rear cone (`3.5` blocks behind rail, `32°` half-angle) take minor fire damage (`≤ 2.5 HP`) + knockback amid fiery smoke & sparks.
- **Primitive Rocket Physics & Lithobraking (`RocketBallistics`, `RocketConfig`):**
  - Strictly rail-guided for the first `1.35` blocks, then `1.85s` powered thrust burn (`56 m/s²`) with seeded harmonic wobble, slight drift, gravity (`9.81 m/s²`), wind deflection, and light quadratic air drag (`0.0055`).
  - Noses cleanly over past apogee into unpowered ballistic descent and detonates in open air (`lastAirPos`) at the struck surface (`RockBlast`, `2.4`b blast radius / `5.5`b injure radius, respecting `LandClaims`).

---

## 3. Explicit Non-Goals (Deferred to Phase 1b+)
- Modular Bronze nosecone payloads (Illumination Flare, Zip-Line Rocket, Proto-Sounding Capsule)
- Propellant chemistry, high-altitude Sounding Rockets, and Rocket Tracker
- Clockwork guidance cams, Steel launch gantries, pressurized capsules, and Lunar flight

---

## 4. Verification Gates
1. **Tier 1 (`tests/Astronautica.Tests/RocketBallisticsTests.cs`):** Pure-C# coverage of pitch stepping, 12-way placement snapping, `±45°` yaw arc clamping, mouse-angle round-trips, exhaust cone geometry, rail guidance, wobble divergence, and ballistic arc.
2. **Tier 2 (`AstronauticaSmokeTestSuite.cs`):** Headless server test verifying `naturalia` & `mechanica` are enabled in `ModLoader`, launch rail & rocket recipes resolve, 2 selection boxes, `±45°` clamp, loading, ignition, rear exhaust damage, flight acceleration, and lithobraking blast damage.
