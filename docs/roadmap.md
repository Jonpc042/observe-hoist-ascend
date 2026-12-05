# Galactic Story — Macro Roadmap

> **Living Document Notice:** Milestones **M1** and **M2** are completed and tagged. **M3** is locked and actively under implementation on branch `m3-rockets-optics-davit`. **Everything beyond M3 (M4–M7 and the Lunar Expansion) is tentative and subject to change** based on playtesting, scope balance, and design iteration.
> **Creative North Star:** [vision.md](./vision.md)

---

## Completed Foundation (`GalacticStoryCore`)

| Milestone | Tag | Summary | Spec |
| :--- | :--- | :--- | :--- |
| **Milestone 1** | `v0.1.0-m1` | Pivoting Timber Derrick Crane (360° swing, 4b trolley, 32b winch, lossless single-block vanilla container transport, ground collision) | [milestone-1.md](./milestone-1.md) |
| **Milestone 2** | `v0.2.0-m2` | Boat-Anchor Counterweight (~2.5m stroke), Mineshaft Elevator Cage, Tier 1 Pitch-Caulked Diving Bell, unified `W`/`S`/Scroll/`RMB` controls, smooth conservation of air, `0.5×` underwater drag | [milestone-2.md](./milestone-2.md) |

---

## Active — Milestone 3 (`m3-rockets-optics-davit`)
**Theme:** *Bronze Age Optics & Rocketry Toeholds + Sailboat Davit & Crane Explosives* — See [milestone-3.md](./milestone-3.md)

- **Phase M3a — Bronze Age Optics & First Rockets:**
  - **Grinding Wheel Lens Shaping:** Hold **Clear Quartz** (or glass) in main hand + **Sand** in offhand against a mechanically spinning vanilla Grinding Wheel to shape **Ground Quartz Lenses**.
  - **Brass Spyglass:** Crafted from 2 Ground Quartz Lenses + Brass Plate + Resin + Beeswax; fixed `4.5×` optical zoom with dampened sensitivity and a circular brass vignette overlay.
  - **Portable Timber Launch Rail & Basic Black-Powder Rocket:** Hand-placeable, hand-breakable aimable launch rail (`35°`–`85°` pitch, `22.5°` yaw steps); load a primitive black-powder rocket, light the fuse separately with a torch/firestarter, beware the rear **launch exhaust hazard**, and watch primitive slightly-inaccurate powered flight transition into ballistic **lithobraking** with a small impact blast.
- **Phase M3b — Sailboat Davit Crane, Crane Explosives & Offshore Salvage:**
  - **Sailboat-Mounted Davit Crane:** Installed into a vanilla sailboat's `Left/Right Storage 1..4` slots with a dedicated winch seat; **Boat Anchor in the prow slot** satisfies the solo-winch counterweight/stabilizer check; lowered cable applies heavy **sailing drag** until stowed.
  - **Deck Storage & Diving Bell Interop:** Hoist chests/crates between deck slots and the world/seabed, or deploy the **Diving Bell** from a deck slot onto the seafloor and unhook to free the crane for salvage recovery.
  - **Crane-Dropped Boring & Depth Charges:** Crane-attachable, ignitable vanilla **Ore Blasting Bombs** (auto-drop straight down on ignition for clean vertical mineshaft boring) + watertight **Depth Charges**.
  - **Creative-Placed Ocean Salvage Test Targets:** Creative-only weighted salvage crates/armored wreck hull blocks to validate seabed recovery ahead of future worldgen.

---

## Tentative Roadmap Beyond M3 *(Subject to Change)*

### Milestone 4 *(Tentative)* — In-World Assembly, Rigging Polish & Modular Bronze Rockets
- Multi-stage in-world assembly processes & non-pocketable finished diving bells / elevator cages.
- Deferred rigging/diving polish: water-entry **splash & ripple effects**, diving bell **water-meniscus visual**, elevator **hanging lantern / chest slots**, custom sound pass, and manual **foot-pedal power** option for small shop blocks like the grinding wheel.
- Modular nosecone payloads on the Bronze Launch Rail (**Illumination Flare**, **Line-Throwing Rope / Zip-Line Rocket**, **Proto-Sounding Capsule**), plus **Physical Data Cylinders** and the **Drafting / Analysis Desk** foundation.

### Milestone 5 *(Tentative)* — Field Telemetry, Assay Chemistry & Survey Optics
- **Prospecting Reagent Assay Kit + Brass Spectroscope** (reveals vertical ore elevation strata & mineral composition from rock/core samples).
- **Tethered Weather Balloons** (winched aloft for multi-day weather/wind/storm forecasting and lower-atmosphere barograph cylinders).
- **Temporal Survey Rods** (lightning-triggered multi-rod triangulation of vanilla translocators and ruins onto etched cylinders).
- **Tripod Theodolite** (distance/elevation optical surveying & remote map waypoint pinning).

### Milestone 6 *(Tentative)* — Iron Age Industrial Rigging & Pressurized Air
- **Tier 2 Windmill/Axle-Powered Crane**, **Rotary Bore-Drill**, and stationary `meta-collider` walk-on work platforms.
- **Vulcanized Resin** (resin + sulfur), **Windmill Air Compressor**, and **Brass Pressure Vessels**.
- **Pressurized Diving Bell** & **Untethered Copper/Canvas/Resin Diving Suit** extending `DivingBellAirState`.

### Milestone 7 *(Tentative)* — High-Altitude Sounding Rockets, Seafloor Habitats & Worldgen Pass
- **Propellant Chemistry** & high-altitude **Sounding Rockets** (broad aerial map reveal, upper-atmosphere cylinders, milled **Clockwork Guidance Cams**).
- **Pressurized Seafloor Habitats & Airlocks** (deep-site staging + exploratory **hyperbaric / deep-sea processing**).
- **Rocket Tracker & Lunar Telescope** optics (zoomable, lunar region selection & launch windows).
- **Dedicated Worldgen Pass:** Sunken Jonastech submarines, underwater vaults, and abandoned Jonas labs—added once resource sinks and progression pacing are locked.

### Downstream Mod (`GalacticStoryLunar`, Post-Steel) *(Tentative)*
- **Steel Launch Gantry Crane** & multi-stage in-world rocket assembly.
- **Multi-Stage Manned Rocket**, salvaged Jonas guidance core, pressure/life-support flight integration, and **Lunar Expedition**.
