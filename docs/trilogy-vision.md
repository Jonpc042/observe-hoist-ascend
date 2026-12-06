# Observe. Hoist. Ascend. — Trilogy Creative Vision

> **Living North Star:** This document captures the shared creative direction, tone, three-mod ownership boundaries, and cross-mod compatibility strategy for the **Observe. Hoist. Ascend.** trilogy (*Naturalia*, *Mechanica*, *Astronautica*).
> **Per-Mod Roadmaps:** [Naturalia](./naturalia/roadmap.md) | [Mechanica](./mechanica/roadmap.md) | [Astronautica](./astronautica/roadmap.md)

---

## 1. Core Concept & Tone
A "lite Jonaspunk" trilogy of *Vintage Story* mods that expands progression from the Stone/Bronze transition through Steel and beyond with tactile, physical-world fieldwork, heavy rigging, and Victorian rocketry—culminating in a post-endgame expedition to the Moon.

- **Aesthetic:** 19th-century riveted brass, timber rigging, wax & vellum field notes, pitch & vulcanized resin, salvaged Jonas technology, and cosmic dread—never sleek sci-fi or single-block magic UI machines.
- **Design Philosophy:** Match vanilla *Vintage Story*'s multi-step, physical-world craft. Prefer in-world tools, multiblock contraptions, mechanical power, and existing world systems (storms, room enclosures, distillation, prospecting, smithing, temperature) over abstract XP bars or passive automation.
- **No "Factorio Logistics" Creep:** Avoid turning *Vintage Story* into an automated conveyor/sorting/quarry factory game.
- **Deferred Worldgen Policy:** Postpone custom worldgen structures (sunken Jonastech submarines, underwater vaults, abandoned Jonas labs) until core mechanics and progression loops are locked. Use creative-placed test targets first so every mod remains drop-in safe for existing saves.

---

## 2. Three-Mod Ownership Matrix

| Mod | Role & Dependency | Core Domains | Progression Span |
| :--- | :--- | :--- | :--- |
| **Naturalia** (`naturalia`) | **Standalone** (`game: 1.22.7`) | Field observation & recording (wax tablets, notebooks/sketchbooks, Drafting Desk, **Jonas Data Cylinders**); optical instruments (grinding-wheel lenses, Brass Spyglass, Tripod Theodolite, Brass Spectroscope, Astronomical/Lunar Telescopes); geological assaying (**clay assaying cupels**, prospecting reagent kits); field telemetry (weather balloons, temporal survey rods). | Copper/Bronze → Iron → Steel |
| **Mechanica** (`mechanica`) | **Standalone** (`game: 1.22.7`) | Heavy rigging & transport (**Timber Derrick Cranes**, **Sailboat Davit Cranes**, Boat-Anchor Counterweights, **Mineshaft Elevator Cages**, **Hand Carts**, Tier 2 Windmill Cranes); excavation (**Rotary Drilling Rig**, crane-dropped boring & depth charges); pressurized air & subsea (**Pitch-Caulked & Pressurized Diving Bells**, vulcanized resin, air compressors, diving suits, seafloor habitats). | Bronze → Iron → Steel |
| **Astronautica** (`astronautica`) | **Capstone** (`game`, `naturalia`, `mechanica`) | Rocketry tech tree starting with **Portable Launch Rails & Black-Powder Rockets**, expanding into modular Bronze/Iron payloads (flares, zip-ropes, proto-sounding capsules), propellant chemistry, **Sounding Rockets** & **Rocket Trackers**, **Clockwork Guidance Cams** (calibrated from `Naturalia` data cylinders), **Steel Launch Gantries** & pressurized flight capsules (built atop `Mechanica`), and multi-stage **Lunar Expeditions**. | Bronze → Iron → Steel → Post-Steel Moon |

```mermaid
flowchart TD
    VS["Vintage Story 1.22.7 (game)"]
    NAT["Naturalia\n(Observe — Field Science, Optics & Data)"]
    MECH["Mechanica\n(Hoist — Cranes, Carts, Drills & Diving)"]
    AST["Astronautica\n(Ascend — Rocketry & Lunar Flight)"]

    VS --> NAT
    VS --> MECH
    NAT -. "Optional Soft Compat\n(JSON dependsOn + IsModEnabled)" .- MECH
    NAT --> AST
    MECH --> AST
```

---

## 3. Shared Design Pillars & Boundary Rules

### 3.1 Physical Data Philosophy (`Naturalia` → `Astronautica`)
Scientific progress should feel like hands-on Victorian fieldwork, never an abstract XP bar:
- **Early Field Recording (`Naturalia`):** Players start with reusable **Wax Tablets** and **Notebooks / Sketchbooks** before advancing to **Jonas Data Cylinders** (brass/wax/smoked-glass drums) analyzed at a **Drafting / Analysis Desk**.
- **Immediate Standalone Value:** Every dataset pays off immediately in vanilla survival—forecasting storms and wind, triangulating vanilla POIs/translocators, logging ore strata from cupel assays, or sketching night-sky observations.
- **Mechanical Calibration Over Arbitrary Locks (`Astronautica`):** Empirical flight and atmospheric cylinders from `Naturalia` & sounding rockets let players mill accurate **Clockwork Guidance Cams**, tune propellant ratios, and select lunar landing windows naturally.

### 3.2 Boundary Assignments (Preventing Scope Drift)
1. **Optics & Trackers:**
   - **Grinding Wheel Lens Shaping, Brass Spyglass, Tripod Theodolite, Brass Spectroscope, and Astronomical/Lunar Telescopes** live in **`Naturalia`**.
   - **Rocket Trackers** live in **`Astronautica`** (crafted with `Naturalia` quartz lenses/theodolite components), and `Astronautica` hooks into `Naturalia`'s telescope/data cylinders for lunar launch windows.
2. **Chemistry Split:**
   - **Analytical & Assay Chemistry** (clay assaying cupels, reagent assay kits, spectroscope mineral analysis) → **`Naturalia`**.
   - **Industrial & Seal Chemistry** (pitch caulking, vulcanized resin seals, air compression) → **`Mechanica`**.
   - **Energetic & Propellant Chemistry** (black powder → purified/liquid rocket propellants) → **`Astronautica`**.
3. **Weather Balloons:**
   - Live in **`Naturalia`** with a standalone rope-reel / tether post. When **`Mechanica`** is also loaded, optional compatibility upgrades integrate `Mechanica` winches / pressurized gas fills.
4. **Shared Intermediates (`quartzlens`):**
   - `naturalia:quartzlens` is owned by **`Naturalia`** and used directly by **`Astronautica`**. **`Mechanica`** uses vanilla glass (`game:glass-plain`) for diving bell viewports and gauges so `Mechanica` remains 100% standalone.

### 3.3 System Reuse ("Space-Legs")
Earthbound mechanics in `Naturalia` and `Mechanica` serve as direct terrestrial rehearsals for `Astronautica`:
- **Hoists & Assembly:** `Mechanica` Bronze cranes & davits → Iron gantry & platform cranes → `Astronautica` Steel rocket-stacking gantries.
- **Air, Pressure & Seals:** `Mechanica` pitch-caulked diving bell (`DivingBellAirState`) → compressed-air diving suits → sealed seafloor habitats → `Astronautica` lunar spacecraft & Moon bases.
- **Optics & Telemetry:** `Naturalia` spyglasses, cupels, notebooks, balloons & data cylinders → `Astronautica` sounding-rocket telemetry, rocket trackers & lunar navigation.

---

## 4. `Naturalia` ↔ `Mechanica` Optional Compatibility Strategy
- **Strict Rule:** `Naturalia` and `Mechanica` must **never** require each other in `modinfo.json`.
- **When Both Are Present:** Compatibility features activate cleanly via:
  1. JSON patches carrying `"dependsOn": [{ "modid": "<other>" }]` (e.g., cross-mod recipes, handbook links, optional behavior attachments).
  2. Runtime `api.ModLoader.IsModEnabled("<other>")` checks in C# (`ICoreAPI`) for shared mechanical/telemetry hooks (to be designed and refined once both standalone foundations mature).
- **Candidate Compatibility Ideas *(Exploratory)*:**
  - Lowering `Naturalia` assaying/sampling instruments or deep-probe cylinders via `Mechanica` cranes & drilling rigs.
  - Using `Mechanica` winches and brass pressure vessels to deploy/inflate `Naturalia` tethered weather balloons higher and faster.
  - Logging `Mechanica` borehole strata or dive depth telemetry directly onto `Naturalia` notebooks / data cylinders.
