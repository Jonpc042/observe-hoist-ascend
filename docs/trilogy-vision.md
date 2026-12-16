# Observe. Hoist. Ascend. Trilogy Vision

Shared creative direction, mod boundaries, and cross-mod rules for *Naturalia*, *Mechanica*, and *Astronautica*.
Roadmaps: [Naturalia](./naturalia/roadmap.md) | [Mechanica](./mechanica/roadmap.md) | [Astronautica](./astronautica/roadmap.md)

## 1. Core Concept and Tone
A "lite Jonaspunk" trilogy for *Vintage Story* spanning the Bronze Age through Steel and a post-endgame Moon expedition. It focuses on hands-on fieldwork, heavy rigging, and 19th-century rocketry.

- Keep the look grounded in riveted brass, timber rigging, wax and paper notes, pitch and vulcanized resin, salvaged Jonas tech, and cosmic dread. Avoid sleek sci-fi or magic single-block machines.
- Match vanilla *Vintage Story*'s multi-step, physical crafting. Lean on in-world tools, multiblock contraptions, mechanical power, and existing systems (storms, room enclosures, distillation, prospecting, smithing, temperature) instead of XP bars or passive automation.
- Stay away from conveyor, sorting, or quarry factory gameplay.
- Hold off on custom worldgen structures (sunken submarines, underwater vaults, Jonas labs) until core mechanics settle. Use creative-placed test targets first so the mods stay drop-in safe for existing saves.

## 2. Three-Mod Ownership Matrix

| Mod | Role and Dependency | Core Domains | Progression Span |
| :--- | :--- | :--- | :--- |
| **Naturalia** (`naturalia`) | Standalone (`game: 1.22.7`) | Field observation and recording (wax tablets, notebooks/sketchbooks, Drafting Desk, Jonas Data Cylinders); optics (grinding-wheel lenses, Brass Spyglass, Tripod Theodolite, Brass Spectroscope, Astronomical/Lunar Telescopes); geological assaying (clay assaying cupels, prospecting reagent kits); telemetry (weather balloons, temporal survey rods). | Copper/Bronze to Iron to Steel |
| **Mechanica** (`mechanica`) | Standalone (`game: 1.22.7`) | Heavy rigging and transport (Timber Derrick Cranes, Sailboat Davit Cranes, Boat-Anchor Counterweights, Mineshaft Elevator Cages, Hand Carts, Windmill Cranes); excavation (Rotary Drilling Rig, crane-dropped boring and depth charges); subsea and pressurized air (Pitch-Caulked and Pressurized Diving Bells, vulcanized resin, air compressors, diving suits, seafloor habitats). | Bronze to Iron to Steel |
| **Astronautica** (`astronautica`) | Capstone (`game`, `naturalia`, `mechanica`) | Rocketry starting with Portable Launch Rails and Black-Powder Rockets, modular Bronze/Iron payloads (flares, zip-ropes, proto-sounding capsules), propellant chemistry, Sounding Rockets and Rocket Trackers, Clockwork Guidance Cams (calibrated from `Naturalia` data cylinders), Steel Launch Gantries and pressurized flight capsules (built on `Mechanica`), and multi-stage Lunar Expeditions. | Bronze to Steel to Post-Steel Moon |

```mermaid
flowchart TD
    VS["Vintage Story 1.22.7 (game)"]
    NAT["Naturalia\n(Observe - Field Science, Optics & Data)"]
    MECH["Mechanica\n(Hoist - Cranes, Carts, Drills & Diving)"]
    AST["Astronautica\n(Ascend - Rocketry & Lunar Flight)"]

    VS --> NAT
    VS --> MECH
    NAT -. "Optional Soft Compat\n(JSON dependsOn + IsModEnabled)" .- MECH
    NAT --> AST
    MECH --> AST
```

## 3. Shared Design Pillars and Boundaries

### 3.1 Physical Data Philosophy (`Naturalia` -> `Astronautica`)
Scientific progress should feel like hands-on fieldwork, never an abstract XP bar:
- Players start in `Naturalia` with reusable Wax Tablets and Notebooks/Sketchbooks, then advance to Jonas Data Cylinders (brass/wax/smoked-glass drums) decoded at a Drafting/Analysis Desk.
- Every dataset pays off immediately in vanilla survival: forecasting storms and wind, triangulating vanilla POIs and translocators, logging ore strata from cupel assays, or sketching night-sky observations.
- In `Astronautica`, empirical flight and atmospheric cylinders from `Naturalia` and sounding rockets let players mill accurate Clockwork Guidance Cams, tune propellant ratios, and pick lunar landing windows.

### 3.2 Boundary Assignments
1. **Optics and Trackers:** Grinding wheel lenses, Brass Spyglass, Tripod Theodolite, Brass Spectroscope, and Astronomical/Lunar Telescopes live in `Naturalia`. Rocket Trackers live in `Astronautica` (crafted with `Naturalia` quartz lenses/theodolite parts), and `Astronautica` hooks into `Naturalia` telescopes and data cylinders for lunar launch windows.
2. **Chemistry Split:**
   - Analytical and assay chemistry (clay cupels, reagent assay kits, spectroscope mineral analysis) belongs in `Naturalia`.
   - Industrial and seal chemistry (pitch caulking, vulcanized resin seals, air compression) belongs in `Mechanica`.
   - Energetic and propellant chemistry (black powder, purified/liquid propellants) belongs in `Astronautica`.
3. **Weather Balloons:** Live in `Naturalia` with a standalone rope-reel tether post. When `Mechanica` is also loaded, optional compatibility upgrades integrate `Mechanica` winches and pressurized gas fills.
4. **Shared Intermediates (`quartzlens`):** `naturalia:quartzlens` is owned by `Naturalia` and used by `Astronautica`. `Mechanica` uses vanilla glass (`game:glass-plain`) for diving bell viewports and gauges so `Mechanica` stays standalone.

### 3.3 System Reuse ("Space-Legs")
Earthbound systems in `Naturalia` and `Mechanica` double as terrestrial rehearsals for `Astronautica`:
- **Hoists and Assembly:** `Mechanica` Bronze cranes and davits -> Iron gantry and platform cranes -> `Astronautica` Steel rocket-stacking gantries.
- **Air, Pressure, and Seals:** `Mechanica` pitch-caulked diving bell (`DivingBellAirState`) -> compressed-air diving suits -> sealed seafloor habitats -> `Astronautica` lunar spacecraft and Moon bases.
- **Optics and Telemetry:** `Naturalia` spyglasses, cupels, notebooks, balloons, and data cylinders -> `Astronautica` sounding-rocket telemetry, rocket trackers, and lunar navigation.

## 4. `Naturalia` <-> `Mechanica` Optional Compatibility
`Naturalia` and `Mechanica` must never require each other in `modinfo.json`. When both are present, optional features activate through:
1. JSON patches with `"dependsOn": [{ "modid": "<other>" }]` (cross-mod recipes, handbook links, optional behavior attachments).
2. Runtime `api.ModLoader.IsModEnabled("<other>")` checks in C# (`ICoreAPI`) for shared mechanical and telemetry hooks.

Candidate ideas (exploratory):
- Lowering `Naturalia` assaying/sampling instruments or deep-probe cylinders via `Mechanica` cranes and drilling rigs.
- Using `Mechanica` winches and brass pressure vessels to deploy/inflate `Naturalia` tethered weather balloons higher and faster.
- Logging `Mechanica` borehole strata or dive depth telemetry onto `Naturalia` notebooks and data cylinders.
