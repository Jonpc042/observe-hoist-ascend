# Mechanica — Macro Roadmap

> **Mod Identity:** `mechanica` — Standalone heavy rigging, cranes, elevator cages, diving bells, carts, drilling rigs, and pressurized air engineering for *Vintage Story* `1.22.7`.
> **Trilogy Vision:** [trilogy-vision.md](../trilogy-vision.md)
> **Dependencies:** `game: 1.22.7` only (zero hard dependencies on `naturalia` or `astronautica`).

---

## Completed Foundation (`mechanica` `0.1.0-dev`)

| Milestone | Original Tag | Summary | Spec |
| :--- | :--- | :--- | :--- |
| **Milestone 1** | `v0.1.0-m1` | Pivoting Timber Derrick Crane (360° swing, 4b trolley, 32b winch, lossless single-block vanilla container transport, ground collision) | [milestone-1.md](./milestone-1.md) |
| **Milestone 2** | `v0.2.0-m2` | Boat-Anchor Counterweight (~2.5m stroke), Mineshaft Elevator Cage, Tier 1 Pitch-Caulked Diving Bell, unified `W`/`S`/Scroll/`RMB` controls, smooth conservation of air, `0.5×` underwater drag | [milestone-2.md](./milestone-2.md) |

*(Architecture snapshot: [architecture.md](./architecture.md))*

---

## Active Next — Milestone 3 (Carriers, Cargo Logistics & In-World Construction)
See [milestone-3.md](./milestone-3.md) (governed by [Glossary](../architecture/glossary.md) & [Cargo System Architecture](../architecture/cargo-system.md)):
- **Hand Cart (1-Slot Dray & Dolly Carrier):** Assembled quickly and losslessly in-world; 1 central Cargo Slot between two spoked wheels (`Tier 0–1` Cargo; rejects `Tier 2` Hoist-Only); pulling occupies both hands, slows speed by 25%, halves jump height, and blocks 1-block climbs (`0.65m` step-up); `RMB` hold (~1.50s) atomically loads/unloads single Tier 1 Cargo like a dolly.
- **Sailboat Davit (Boat-Mounted Fixture & Hook):** Semi-permanent Fixture assembled in-world inside an empty vanilla Sailboat `Left/Right Storage 1..4` Cargo Slot; reuses dock crane controls (`A`/`D`, Scroll, `W`/`S`, `RMB`, `Shift`); prow Boat Anchor satisfies solo-winch check; **mutually exclusive with unfurled sails** (must furl sails to operate Davit; must retract & unload Davit to unfurl sails).
- **Unified Hook ↔ Cargo Slot Bridge & Harnesses:** `CargoRegistry` + atomic `CargoTransferService` losslessly move Container Cargo (**Chests, Storage Vessels, Crates, Barrels**) and Equipment Cargo (**Elevator Cages, Diving Bells**) between `Placed`, `Stowed`, and `Suspended` states with world-coord/perishability hygiene, zero-silent-deletion Carrier ejection, and physical **Cargo Harnesses** rendered on Suspended loads.
- **Unified In-World Construction & Deconstruction:** Hybrid "Sailboat Frame + Hero Components" staged assembly across Timber Cranes, Elevator Cages, Diving Bells, Hand Carts, and Sailboat Davits; quick lossless disassembly for Hand Carts & Elevator Cages, lossy hardware-preserving salvage for Timber Cranes, Diving Bells, & Sailboat Davits.
- **Shared Vanilla Cargo Fixes (`CargoFix`):** Stowed crate input/rendering fixes live in `src/Shared/CargoFix/`, bundled into `Mechanica` and packaged standalone as `cargofix`.

---

## Tentative Roadmap Beyond M3 *(Subject to Change)*

### Milestone 4 *(Tentative)* — Excavation, Subsea Salvage & Rigging Polish
- **Crane-Dropped Boring & Depth Charges:** Crane-attachable ignitable vanilla **Ore Blasting Bombs** (auto-drop straight down on ignition for vertical mineshaft boring) + watertight **Depth Charges**.
- **Creative-Placed Ocean Salvage Test Targets:** Creative-only weighted salvage crates and armored wreck hull blocks to validate seabed recovery ahead of future worldgen.
- **Rigging, Vehicle & Diving Polish:** Hand Cart lantern hook, Elevator Cage hanging lantern & tool slots, optional wood species visual variants, water-entry **splash & ripple effects**, diving bell **water-meniscus visual**, and custom sound pass.
- **Hand Cart Loading/Unloading Animations & Process Overhaul:** Dedicated cart tilt/dolly animations, physical cargo transfer staging, and refined loading/unloading process replacing the M3 hold-to-swap placeholder.

### Milestone 5 *(Tentative)* — Iron Age Industrial Rigging, Drilling Rig & Pressurized Air
- **Tier 2 Windmill / Axle-Powered Crane**, **Rotary Drilling Rig** (bore-drill shafts & core extraction; optional `Naturalia` strata logging compat), and stationary `meta-collider` walk-on work platforms.
- **Vulcanized Resin** (resin + sulfur), **Windmill Air Compressor**, and **Brass Pressure Vessels**.
- **Pressurized Diving Bell** & **Untethered Copper/Canvas/Resin Diving Suit** extending `DivingBellAirState`.

### Milestone 6 *(Tentative)* — Pressurized Seafloor Habitats & Optional Worldgen Pass
- **Pressurized Seafloor Habitats & Airlocks** (deep-site staging + exploratory **hyperbaric / deep-sea processing**).
- **Dedicated Worldgen Pass (Optional / Deferred):** Sunken Jonastech submarines and underwater salvage vaults once resource sinks and progression pacing are locked.
