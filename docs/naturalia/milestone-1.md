# Naturalia Milestone 1 Spec — Grinding Wheel Lens Shaping & Brass Spyglass

> **Status:** Phase 1a implemented (`naturalia` `0.1.0-dev`, migrated from original `GalacticStoryCore` M3a).
> **Trilogy Vision:** [trilogy-vision.md](../trilogy-vision.md)
> **Roadmap:** [roadmap.md](./roadmap.md)

---

## 1. Goal & Scope
Establish `Naturalia`'s standalone Bronze Age optics toehold on *Vintage Story* `1.22.7` (`.NET 10`, `net10.0`) with zero worldgen and 100% vanilla progression materials.

---

## 2. Phase 1a — Implemented Features

### 2.1 Grinding Wheel Lens Shaping (`naturalia:quartzlens`)
- **In-World Grinding (`Naturalia.GrindingWheel` / `Naturalia.LensGrinding`):**
  - Subclasses vanilla `BlockGrindingWheel` (`game:blocktypes/mechanics/grindingwheel.json` `/class` patch) with `PlacedPriorityInteract = true` so plain glass blocks interact instead of placing on `Shift + RMB`.
  - Input: **Shift + Right-Click and hold** with a valid lens blank (`game:clearquartz`, `game:glass-plain`, or `game:glassslab-plain*`) in the main hand and any `game:sand-*` in the offhand (`sand-offhand.json` patches `storageFlags: 257`).
  - Requires mechanical power (`BEBehaviorMPConsumer.TrueSpeed >= 0.05`), scaling grind duration inversely with wheel speed (`[0.5× .. 2.5×]` around `3.0s` base).
  - Plays managed looping grind sound (`ILoadedSound`), spawns glass dust + dynamic sand-colored particles (`ColorByBlock` / `GetRandomColor`), and yields `1× naturalia:quartzlens` while leaving vanilla sword sharpening untouched.

### 2.2 Brass Spyglass (`naturalia:brassspyglass`)
- **Crafting:** Grid recipe from **2 Ground Quartz Lenses**, **1 Brass Plate** (`game:metalplate-brass`), **Resin** (`game:resin`), and **Beeswax** (`game:beeswax`).
- **Optical Zoom & Controls (`ItemBrassSpyglass`, `SpyglassZoomController`, `SpyglassMath`):**
  - Holding `Right-Click` activates fixed **`4.5×`** optical magnification (`smoothstep` transition, pinhole-equivalent FoV clamped `[10°..60°]`), proportionally dampens mouse sensitivity (`min 5`), and restores exact player `fieldOfView` / `mouseSensivity` settings on release/cancel/pause/`LeaveWorld`/`Dispose`.
  - Renders a `1024×1024` circular brass-bezel vignette with gradual outer quartz frosting, upper-left branching hairline crack, and lower-right air bubble (center sightline clear).
  - **Extended Info HUD (`HudElementSpyglassInfo`):** Displays block/entity tooltip up to **50 meters** while zoomed beyond normal picking reach.
  - **Vanilla Tool Conventions:** Supports `toolrackTransform` (`y: 0.44`) and `Shift+Ctrl+RMB` wall leaning (`GroundStorable` `WallHalves`, `ctrlKey: true`).

---

## 3. Explicit Non-Goals (Deferred to Phase 1b+)
- Wax Tablets, Field Notebooks, and Sketchbooks
- Clay Assaying Cupels, Reagent Assay Kits, and Brass Spectroscope
- Foot-pedal grinder power, Tripod Theodolite, Astronomical/Lunar Telescopes, Jonas Data Cylinders, and Drafting Desk
- Tethered Weather Balloons and Temporal Survey Rods

---

## 4. Verification Gates
1. **Tier 1 (`tests/Naturalia.Tests/OpticsTests.cs`):** Pure-C# coverage of lens blank & abrasive validation, speed threshold/duration scaling, `4.5×` FoV/sensitivity math, edge haze curve, and 50m info range.
2. **Tier 2 (`NaturaliaSmokeTestSuite.cs`):** Headless server test verifying `BlockLensGrindingWheel` patch, `sand-offhand.json` patch, unpowered fail vs. powered quartz+sand grinding, `quartzlens` creation, spyglass `rackable`/`GroundStorable`, and spyglass recipe resolution.
