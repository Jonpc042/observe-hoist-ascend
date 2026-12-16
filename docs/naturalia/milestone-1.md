# Naturalia Milestone 1: Grinding Wheel Lens Shaping and Brass Spyglass

Phase 1a spec (`naturalia` `0.1.0-dev`, migrated from `GalacticStoryCore` M3a). See [trilogy-vision.md](../trilogy-vision.md) and [roadmap.md](./roadmap.md).

## 1. Goal and Scope
Establish `Naturalia`'s standalone Bronze Age optics foundation on *Vintage Story* `1.22.7` (`net10.0`) with zero worldgen and vanilla progression materials.

## 2. Implemented Features (Phase 1a)

### 2.1 Grinding Wheel Lens Shaping (`naturalia:quartzlens`)
- Subclasses vanilla `BlockGrindingWheel` (`game:blocktypes/mechanics/grindingwheel.json` `/class` patch) with `PlacedPriorityInteract = true` so plain glass blocks interact instead of placing on `Shift + RMB`.
- Hold `Shift + Right-Click` with a valid lens blank (`game:clearquartz`, `game:glass-plain`, or `game:glassslab-plain*`) in the main hand and any `game:sand-*` in the offhand (`sand-offhand.json` patches `storageFlags: 257`).
- Requires mechanical power (`BEBehaviorMPConsumer.TrueSpeed >= 0.05`), scaling grind duration inversely with wheel speed (`0.5x` to `2.5x` around `3.0s` base).
- Plays a looping grind sound (`ILoadedSound`), spawns glass dust and sand-colored particles (`ColorByBlock` / `GetRandomColor`), and produces `1x naturalia:quartzlens` while leaving sword sharpening intact.

### 2.2 Brass Spyglass (`naturalia:brassspyglass`)
- Crafted in the grid from 2 Ground Quartz Lenses, 1 Brass Plate (`game:metalplate-brass`), Resin (`game:resin`), and Beeswax (`game:beeswax`).
- Holding `Right-Click` enables `4.5x` magnification (`smoothstep` transition, pinhole-equivalent FoV clamped `10°-60°`), scales down mouse sensitivity (`min 5`), and restores `fieldOfView` and `mouseSensivity` on release, cancel, pause, `LeaveWorld`, or `Dispose` (`ItemBrassSpyglass`, `SpyglassZoomController`, `SpyglassMath`).
- Draws a `1024x1024` circular brass-bezel vignette with outer quartz frosting, an upper-left hairline crack, and a lower-right air bubble (center sightline clear).
- `HudElementSpyglassInfo` shows block/entity tooltips up to 50 meters while zoomed beyond normal reach.
- Follows vanilla tool conventions: `toolrackTransform` (`y: 0.44`) and `Shift+Ctrl+RMB` wall leaning (`GroundStorable` `WallHalves`, `ctrlKey: true`).

## 3. Deferred to Phase 1b+
- Wax Tablets, Field Notebooks, and Sketchbooks
- Clay Assaying Cupels, Reagent Assay Kits, and Brass Spectroscope
- Foot-pedal grinder power, Tripod Theodolite, Astronomical/Lunar Telescopes, Jonas Data Cylinders, and Drafting Desk
- Tethered Weather Balloons and Temporal Survey Rods

## 4. Verification Gates
1. **Tier 1 (`tests/Naturalia.Tests/OpticsTests.cs`):** Tests lens blank and abrasive validation, speed/duration scaling, `4.5x` FoV/sensitivity math, edge haze curve, and 50m info range.
2. **Tier 2 (`NaturaliaSmokeTestSuite.cs`):** Headless server test verifying `BlockLensGrindingWheel` patch, `sand-offhand.json` patch, unpowered failure vs. powered quartz+sand grinding, `quartzlens` output, spyglass `rackable`/`GroundStorable`, and spyglass recipe resolution.
