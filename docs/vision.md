# Galactic Story — Creative Vision

> **Living North Star:** This document captures the creative direction, settled architectural pillars, and open design space for *Galactic Story*. Settled pillars guide near-term milestones; exploratory ideas remain open for playtest-driven iteration.
> **Macro Roadmap:** [roadmap.md](./roadmap.md)

---

## 1. Core Concept & Tone
A "lite Jonaspunk" mechanical and exploration mod for *Vintage Story* that expands mid-to-late game progression (Bronze through Steel) with practical, physical engineering tools, culminating in an apex post-endgame achievement: building a clockwork-and-brass rocket to explore the Moon (and potentially beyond later).

- **Aesthetic:** 19th-century riveted brass, timber rigging, pitch & vulcanized resin, salvaged Jonas technology, and cosmic dread—not sleek sci-fi or magic machines.
- **Design Philosophy:** Match vanilla *Vintage Story*'s tactile, multi-step, physical-world craft. Prefer multiblock mechanisms, mechanical power, and existing world systems (storms, room enclosures, distillation, prospecting, smithing, temperature) over single-block UI machines.

---

## 2. Progression Arc, Tier Identity & Data Philosophy

### 2.1 Era Identity (Keeping Early Tech Useful)
Every tier must keep a lasting role rather than becoming obsolete the moment a metal upgrade unlocks:
- **Bronze Age (Portable Field Rigging & First Experiments):** Zero-infrastructure, portable mechanisms—hand-cranked derrick cranes, sailboat davits, 32-block starter shafts, pitch-caulked diving bells, crane-dropped boring/depth charges, handheld brass spyglasses, and portable wooden launch rails for black-powder rockets.
- **Iron Age (Industrial Infrastructure & Pressurized Air):** Permanent windmill/axle-powered cranes, deep-shaft winches, rotary bore-drills, walk-on work platforms, brass pressure vessels, windmill air compressors, vulcanized-resin seals, deeper diving bells, untethered diving suits, field telemetry, and reagent assay chemistry.
- **Steel Age (High-Altitude Rocketry & Sealed Habitats):** Launch gantries, propellant chemistry, high-altitude sounding rockets, clockwork flight cams, tracking/lunar optics, and pressurized seafloor test habitats.
- **Post-Steel Endgame (`GalacticStoryLunar` Downstream Mod):** Multi-stage manned rockets, salvaged Jonas guidance cores, and lunar exploration sitting strictly *above* vanilla progression.

### 2.2 Physical Data Cylinders & World-Utility Model
Scientific progress should feel like hands-on Victorian fieldwork, never an abstract XP bar:
- **Physical Recording Media:** Telemetry and science devices etch removable **recording cylinders** (brass/wax/smoked-glass drums) brought back to a **Drafting / Analysis Desk**.
- **Immediate Terrestrial Value:** Every dataset pays off immediately in survival/exploration—forecasting storms and wind, triangulating Jonas POIs on the map, revealing ore elevation bands, or uncovering broad aerial swaths of the world map.
- **Mechanical Calibration Over Arbitrary Locks:** Rather than simply gating recipes behind raw point counts, empirical flight and atmospheric cylinders let players **mill accurate clockwork guidance cams**, tune propellant ratios, and unlock recovered Jonas engineering insights naturally.

### 2.3 System Reuse Strategy ("Space-Legs")
Build earthbound mechanics as direct terrestrial dress rehearsals for lunar engineering:
- **Hoists & Assembly:** Bronze cranes & sailboat davits → Iron gantry & platform cranes → Steel rocket-stacking gantries.
- **Air, Pressure & Seals:** Pitch-caulked diving bell (`DivingBellAirState`) → compressed-air bell & untethered diving suit → sealed seafloor habitats & airlocks → lunar spacesuits & Moon bases.
- **Rocketry & Ballistics:** Portable launch rail & simple Bronze black-powder rockets → modular Bronze/Iron payload rockets → Steel sounding rockets → multi-stage orbital/lunar launch vehicles.

---

## 3. Core Terrestrial Pillars

1. **Heavy Rigging, Sailboat Cranes & Boring/Depth Explosives**
   - Hand-cranked derrick cranes (`v0.1.0-m1`) and Boat-Anchor counterweighted elevator cages (`v0.2.0-m2`) form the Bronze foundation.
   - Sailboat-mounted **Davit Cranes** enable offshore diving-bell deployment and ship-to-dock cargo handling.
   - Crane-dropped **Ore Blasting / Boring Charges** carve clean vertical shafts from the surface (so the first descent uses the elevator cage, eliminating ladder-and-widen tedium), while watertight **Depth Charges** breach submerged targets; Iron Age upgrades add windmill-powered cranes, rotary bore-drills, and walk-on platforms.

2. **Pressurized Air, Diving Gear & Sealed Habitats**
   - Begins with the Bronze **Pitch-Caulked Diving Bell** (`v0.2.0-m2`) and smooth lung-routed air conservation.
   - Iron Age introduces **vulcanized resin**, **windmill-driven air compressors**, and **brass pressure vessels**, feeding deeper diving bells and untethered **copper/canvas/resin diving suits**.
   - Later **Pressurized Seafloor Habitats & Airlocks** (exploratory details to be designed later, including **hyperbaric / deep-sea processing** and deep-site warmth/air-refill staging) serve as the direct mechanical rehearsal for Moon bases.

3. **Chemistry, Reagent Assaying & Propellants**
   - A portable **Prospecting Reagent Assay Kit** paired with a **Brass Spectroscope** reacts rock/core samples to reveal vertical ore depth strata and mineral composition—bridging vanilla pro-pick Density vs. Node Search before committing to a crane shaft.
   - Scales through distillation, acids, saltpeter/sulfur purification, vulcanized resin, light alloys, and rocket propellants.

4. **Rockets, Field Telemetry & Brass Optics**
   - **Early & Sounding Rockets:** Starts with a hand-placeable, hand-breakable **Portable Launch Rail** firing basic inaccurate Bronze black-powder rockets, expanding into modular payloads (flares, line-throwing zip-ropes, proto-sounding capsules) and culminating in Steel high-altitude **Sounding Rockets** for aerial mapping and flight-cam calibration.
   - **Process-Driven Field Telemetry:**
     - **Tethered Weather Balloons** winched aloft for multi-day storm/wind forecasting and lower-atmosphere barograph cylinders.
     - **Temporal Survey Rods** placed across high ground so thunderstorm lightning strikes pulse across the rod network, triangulating Jonas POIs (translocators, sunken wrecks, abandoned Jonas labs) onto etched cylinders.
   - **Brass Optics Progression:** Handheld **Brass Spyglass** (zoom scouting) → **Tripod Theodolite** (distance/elevation survey & remote waypoint pinning) → **Rocket Tracker** → **Lunar Telescope** (observing lunar surface features and launch windows), alongside the **Brass Spectroscope** for assaying.

---

## 4. Scope Guardrails & Policies
- **No "Factorio logistics" creep:** Avoid turning *Vintage Story* into an automated conveyor/sorting/quarry factory game.
- **No magic crafting grids for mega-structures:** Large builds and cranes should feel physical and in-world.
- **Distinct Roles for Tools:** Each scanning/chemistry/telemetry system answers a distinct question (ore strata vs. weather vs. Jonas POIs vs. aerial cartography) with zero redundant busywork.
- **Deferred Worldgen Policy:** Postpone custom worldgen structures (sunken Jonastech submarines, underwater vaults, abandoned Jonas labs) until core mechanics, progression, and resource loops are established. Use **creative-placed test salvage targets** to validate ocean cranes and recovery first, keeping `GalacticStoryCore` drop-in safe for existing saves.

---

## 5. Deliberately Open Questions
- Lens-shaping and optical grinding workflow across basic Spyglass vs. precision Tripod/Spectroscope/Telescope optics.
- Exact mechanics, room-seal checks, and rewards for **underwater pressurized habitats** and **hyperbaric / deep-sea processing**.
- Exact control feel, multi-stage assembly pacing, and balance between mechanical realism and fun.
- Final mod name, lore framing, art/audio polish, and integration with vanilla Story Chapters.
