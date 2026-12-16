# Mechanica Roadmap

Standalone heavy rigging, cranes, elevator cages, diving bells, carts, drilling rigs, and pressurized air engineering for *Vintage Story* `1.22.7`. See [trilogy-vision.md](../trilogy-vision.md). Depends on `game: 1.22.7` only.

## Completed (`mechanica` `0.1.0-dev`)

| Milestone | Original Tag | Summary | Spec |
| :--- | :--- | :--- | :--- |
| **Milestone 1** | `v0.1.0-m1` | Pivoting Timber Derrick Crane (360° swing, 4b trolley, 32b winch, single-block container transport, ground collision) | [milestone-1.md](./milestone-1.md) |
| **Milestone 2** | `v0.2.0-m2` | Boat-Anchor Counterweight (~2.5m stroke), Mineshaft Elevator Cage, Hooped Diving Bell, `W`/`S`/Scroll/`RMB` controls, conservation of air, `0.5x` underwater drag | [milestone-2.md](./milestone-2.md) |

*(M1 architecture snapshot: [architecture.md](./architecture.md))*

## Milestone 3: Carriers, Cargo, and In-World Construction
Details in [milestone-3.md](./milestone-3.md), [glossary.md](../architecture/glossary.md), and [cargo-system.md](../architecture/cargo-system.md).

- **Hand Cart:** Built and packed up in-world without material loss, with one central Cargo Slot (`Tier 0-1` Cargo only). Pulling uses both hands, cuts walk speed by 25%, halves jump height, and caps step-up at `0.65m` (no 1-block climbs). Hold `RMB` (~1.50s) to dolly-load or unload single Tier 1 Cargo.
- **Sailboat Davit:** Built in-world inside an empty sailboat `Left/Right Storage 1..4` Cargo Slot. Reuses dock crane controls (`A`/`D`, Scroll, `W`/`S`, `RMB`, `Shift`), and a prow Boat Anchor satisfies solo-winch checks. Cannot operate while sails are unfurled, and must be retracted and unloaded before unfurling.
- **Cargo Bridge and Harnesses:** `CargoRegistry` and `CargoTransferService` move Container Cargo (chests, storage vessels, crates, barrels) and Equipment Cargo (elevator cages, diving bells) across `Placed`, `Stowed`, and `Suspended` states without data loss. Covers world-coord/perishability sync, safe ejection on carrier failure, and rope harnesses on suspended loads.
- **In-World Construction:** Hybrid "Sailboat Frame + Hero Components" staged assembly for Timber Cranes, Elevator Cages, Diving Bells, Hand Carts, and Sailboat Davits. Hand Carts and Elevator Cages disassemble fast without loss; Timber Cranes, Diving Bells, and Sailboat Davits yield hardware-preserving salvage.
- **Shared Vanilla Cargo Fixes (`CargoFix`):** Stowed Cargo/container fixes live in `src/Shared/CargoFix/`, bundled into `Mechanica` and released standalone as `cargofix`.

## Planned Milestones (Tentative)

### Milestone 4: Excavation, Subsea Salvage, and Rigging Polish
- **Crane-Dropped Boring and Depth Charges:** Crane-attachable Ore Blasting Bombs (drop straight down on ignition for vertical mineshaft boring) and watertight Depth Charges.
- **Creative-Placed Ocean Salvage Targets:** Creative-only weighted salvage crates and wreck hull blocks to test seabed recovery ahead of worldgen.
- **Rigging and Diving Polish:** Hand Cart lantern hook, Elevator Cage hanging lantern and tool slots, wood species variants, water-entry splash/ripple effects, diving bell water-meniscus visual, and custom sounds.
- **Hand Cart Loading Overhaul:** Dedicated cart tilt/dolly animations and physical staging replacing the M3 hold-to-swap placeholder.

### Milestone 5: Iron Age Rigging, Drilling Rig, and Pressurized Air
- **Windmill / Axle-Powered Crane**, **Rotary Drilling Rig** (bore-drill shafts and core extraction; optional `Naturalia` strata logging), and stationary `meta-collider` walk-on platforms.
- **Vulcanized Resin** (resin + sulfur), **Windmill Air Compressor**, and **Brass Pressure Vessels**.
- **Pressurized Diving Bell** and **Untethered Copper/Canvas/Resin Diving Suit** extending `DivingBellAirState`.

### Milestone 6: Pressurized Seafloor Habitats and Optional Worldgen
- **Pressurized Seafloor Habitats and Airlocks** for deep-site staging and hyperbaric/deep-sea processing.
- **Optional Worldgen Pass (Deferred):** Sunken Jonastech submarines and underwater salvage vaults once progression and resource sinks settle.
