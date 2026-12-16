# Astronautica Milestone 1: Portable Launch Rail and Black-Powder Rocket

Phase 1a spec (`astronautica` `0.1.0-dev`, migrated from `GalacticStoryCore` M3a). See [trilogy-vision.md](../trilogy-vision.md) and [roadmap.md](./roadmap.md).

## 1. Goal and Scope
Establish `Astronautica`'s Bronze Age rocketry foundation on *Vintage Story* `1.22.7` (`net10.0`), verifying `naturalia` and `mechanica` dependency integration while delivering hands-on, slightly inaccurate black-powder rocketry.

## 2. Implemented Features (Phase 1a)

### 2.1 Portable A-Frame Timber Launch Rail (`astronautica:launchrail`)
- Crafted from wood planks, sticks, and rope. Placed on solid blocks or decks and broken quickly by hand (`resistance: 0.4`, dropping the rail and any loaded unlit rocket).
- Snaps to `30°` increments (`12`-way placement) and mounts the operator (`IMountableSeat`) on placement (`BlockLaunchRail`, `BlockEntityLaunchRail`, `LaunchRailInputHandler`, `LaunchRailRenderer`, `RocketNetworkSystem`).
- Mouse movement steers within `BaseYaw ± 45°` yaw and `20°-85°` pitch (default `55°`).
- `Shift` locks aim and dismounts behind the rail. `RMB` on the side Aiming Lever (selection box 1, any held item) or on an empty rail remounts anytime.
- `RMB` on the Main Rail (selection box 0) loads a rocket, unloads an unlit rocket with an empty hand, or lights the fuse with a Lit Torch (`1.0s` hold) or Firestarter (`IIgnitable`).

### 2.2 Black-Powder Rocket (`astronautica:rocket-blackpowder` / `EntityBlackPowderRocket`)
- Crafted from linen (`game:linen-normal-down`), sticks, blasting powder, and feathers.
- Lighting the fuse starts a `1.5s` sizzle. At ignition, entities inside the rear exhaust cone (`3.5` blocks behind the rail, `32°` half-angle) take minor fire damage (`<= 2.5 HP`) and knockback amid smoke and sparks.
- Rail-guided for the first `1.35` blocks, followed by `1.85s` of powered burn (`56 m/s²`) with seeded harmonic wobble, drift, gravity (`9.81 m/s²`), wind deflection, and light quadratic air drag (`0.0055`) (`RocketBallistics`, `RocketConfig`).
- Noses over past apogee into ballistic descent and detonates in open air (`lastAirPos`) at the struck surface (`RockBlast`, `2.4b` blast radius / `5.5b` injure radius, respecting `LandClaims`).

## 3. Deferred to Phase 1b+
- Modular Bronze nosecone payloads (Illumination Flare, Zip-Line Rocket, Proto-Sounding Capsule)
- Propellant chemistry, Sounding Rockets, and Rocket Tracker
- Clockwork guidance cams, Steel launch gantries, pressurized capsules, and Lunar flight

## 4. Verification Gates
1. **Tier 1 (`tests/Astronautica.Tests/RocketBallisticsTests.cs`):** Tests pitch stepping, 12-way placement snapping, `±45°` yaw clamping, mouse-angle round-trips, exhaust cone geometry, rail guidance, wobble divergence, and ballistic arc.
2. **Tier 2 (`AstronauticaSmokeTestSuite.cs`):** Headless server test verifying `naturalia` and `mechanica` are enabled in `ModLoader`, launch rail and rocket recipes resolve, 2 selection boxes, `±45°` clamp, loading, ignition, rear exhaust damage, flight acceleration, and impact blast damage.
