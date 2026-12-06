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

## Active Next — Milestone 3 (Sailboat Davit, Crane Explosives & Offshore Salvage)
See [milestone-3.md](./milestone-3.md):
- **Sailboat-Mounted Davit Crane:** Installed into a vanilla sailboat's `Left/Right Storage 1..4` slots with a dedicated winch seat; prow Boat Anchor counterweight/stabilization; lowered-cable sailing drag; ship ↔ dock/seabed cargo and Diving Bell transfers.
- **Crane-Dropped Boring & Depth Charges:** Crane-attachable ignitable vanilla **Ore Blasting Bombs** (auto-drop straight down on ignition for vertical mineshaft boring) + watertight **Depth Charges**.
- **Creative-Placed Ocean Salvage Test Targets:** Creative-only weighted salvage crates/armored wreck hull blocks to validate seabed recovery ahead of future worldgen.

---

## Tentative Roadmap Beyond M3 *(Subject to Change)*

### Milestone 4 *(Tentative)* — Hand Carts, Rigging Polish & In-World Assembly
- **Hand Carts:** Pushable/pullable timber cargo carts for terrestrial hauling before/alongside dock cranes.
- Multi-stage in-world assembly processes & non-pocketable finished diving bells / elevator cages.
- Deferred rigging/diving polish: water-entry **splash & ripple effects**, diving bell **water-meniscus visual**, elevator **hanging lantern / chest slots**, custom sound pass.

### Milestone 5 *(Tentative)* — Iron Age Industrial Rigging, Drilling Rig & Pressurized Air
- **Tier 2 Windmill / Axle-Powered Crane**, **Rotary Drilling Rig** (bore-drill shafts & core extraction; optional `Naturalia` strata logging compat), and stationary `meta-collider` walk-on work platforms.
- **Vulcanized Resin** (resin + sulfur), **Windmill Air Compressor**, and **Brass Pressure Vessels**.
- **Pressurized Diving Bell** & **Untethered Copper/Canvas/Resin Diving Suit** extending `DivingBellAirState`.

### Milestone 6 *(Tentative)* — Pressurized Seafloor Habitats & Optional Worldgen Pass
- **Pressurized Seafloor Habitats & Airlocks** (deep-site staging + exploratory **hyperbaric / deep-sea processing**).
- **Dedicated Worldgen Pass (Optional / Deferred):** Sunken Jonastech submarines and underwater salvage vaults once resource sinks and progression pacing are locked.
