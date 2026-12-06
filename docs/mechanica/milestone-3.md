# Mechanica Milestone 3 Spec — Sailboat Davit, Crane Explosives & Offshore Salvage

> **Status:** Active next spec for `mechanica` (carved from original M3b after splitting Optics & Rocketry into `Naturalia` and `Astronautica`).
> **Trilogy Vision:** [trilogy-vision.md](../trilogy-vision.md)
> **Macro Roadmap:** [roadmap.md](./roadmap.md)
> **Previous Milestone:** [milestone-2.md](./milestone-2.md)

---

## 1. Goal & Scope
Expand `Mechanica`'s Bronze Age heavy-rigging loop to **offshore sailboats, vertical shaft blasting, and underwater salvage** on *Vintage Story* `1.22.7` (`.NET 10`, `net10.0`), with zero worldgen and 100% vanilla progression materials.

---

## 2. Planned M3 Features
- **Sailboat-Mounted Davit Crane:**
  - Mountable into vanilla sailboat (`game:entities/nonliving/boat-sailed.json`) `Left/Right Storage 1..4` slots via `EntityBehaviorRideableAccessories` with a dedicated crane winch seat.
  - Reuses dock crane controls (`A`/`D`, Scroll, `W`/`S`, `RMB`, `Shift`); Boat Anchor in the prow slot satisfies solo-winch counterweight/stabilizer checks.
  - Lowering the cable below the waterline applies heavy **sailing drag** until retracted.
  - Hoists chests/crates between deck slots and the world/seabed, and deploys/recovers the **Diving Bell** from a deck slot onto the seafloor (unhooking to free the crane for salvage recovery).
- **Crane-Dropped Boring & Depth Charges:**
  - Attach vanilla **Ore Blasting Bombs** (`game:bomb-ore`) to a crane hook and ignite them to auto-drop straight down along the shaft axis for clean vertical mineshaft boring.
  - Craft watertight pitch-sealed **Depth Charges** for submerged breaching.
- **Creative Ocean Salvage Test Targets:**
  - Creative-only weighted salvage crates and armored wreck hull blocks for playtesting deep-water recovery and depth-charge breaching (zero worldgen).

---

## 3. Explicit Non-Goals (Deferred to M4+)
- Hand carts
- Multi-stage in-world assembly processes & non-pocketable finished diving bells / elevator cages
- Water-entry splash & ripple visual effects, diving bell water-meniscus tint suppression, elevator lantern/chest slots, and custom audio polish pass
- Tier 2 windmill cranes, rotary drilling rigs, vulcanized resin, air compressors, diving suits, and seafloor habitats
- Custom worldgen underwater wrecks or sunken submarines

---

## 4. Verification Gates
1. **Tier 1 (`tests/Mechanica.Tests/`):** Pure-C# coverage of davit envelope/drag math and explosive drop kinematics.
2. **Tier 2 (`MechanicaSmokeTestSuite.cs`):** Headless server assertions for sailboat davit mounting, prow anchor check, lowered-cable drag, deck slot cargo/bell transfer, and crane-dropped bomb/depth-charge blasting.
3. **Manual Client Playtest:** Offshore boat sailing with stowed vs. lowered cable, diving bell deployment, and underwater salvage recovery.
