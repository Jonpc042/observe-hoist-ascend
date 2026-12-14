# Mechanica Milestone 3 Spec — Carriers, Cargo Logistics & In-World Construction

> **Status:** Active Milestone 3 spec for `mechanica` (aligned with [roadmap.md](./roadmap.md)).
> **Permanent Standards:** [Universal Glossary](../architecture/glossary.md) | [Cargo System Architecture](../architecture/cargo-system.md) | [Shared Vanilla Fixes Architecture](../architecture/shared-vanilla-fixes.md)
> **Trilogy Vision:** [trilogy-vision.md](../trilogy-vision.md) | **Previous Milestone:** [milestone-2.md](./milestone-2.md) (`v0.2.0-m2`)

---

## 1. Goal & Scope
Complete `Mechanica`'s Bronze Age physical logistics and construction loop on *Vintage Story* `1.22.7` (`.NET 10`, `net10.0`) with zero worldgen, 100% vanilla progression materials, and full adherence to our permanent [Cargo System Architecture](../architecture/cargo-system.md):
- **Unified In-World Assembly Grammar:** Large contraptions (`Timber Derrick Crane`, `Elevator Cage`, `Diving Bell`, `Hand Cart`, `Sailboat Davit`) are built in-world stage-by-stage from a crafted starter foundation/frame kit + bulk raw materials + hero mechanical hardware.
- **End-to-End Physical Transport Across Carriers:** **Tier 1** Container Cargo (Chests, Storage Vessels, Crates, Barrels) and Equipment Cargo (Elevator Cages, Diving Bells) move atomically and losslessly across `Placed`, `Stowed`, and `Suspended` states between ground, **Hand Carts**, **Sailboats**, and **Timber / Davit Hooks**.
- **Shared Vanilla Cargo Fixes:** Stowed crate interaction parity and interior fill rendering are isolated in `src/Shared/CargoFix/` so both `Mechanica` and standalone `CargoFix` (`modid: cargofix`) share one codebase without cross-dependency.

---

## 2. Planned M3 Features

### 2.1 Hand Cart (1-Slot Dray & Dolly Carrier)
- **Single Centered Cargo Slot:** Two-wheeled timber Carrier with one central Cargo Slot accepting **Tier 0–1** Cargo (`Chest`, `Storage Vessel`, `Crate`, `Barrel`, `Basket`, `Elevator Cage`, `Diving Bell`). **Tier 2 (Hoist-Only)** Cargo is explicitly rejected.
- **Physical Tradeoffs While Pulling:**
  - Occupies both hands (prevents normal item/block tool use while pulling; `Shift` detaches).
  - Reduces movement speed by **25%** (`-0.25` walkspeed modifier) `[TENTATIVE]`.
  - Halves jump height and caps step-up at **0.65m** (substepped horizontal probing cleanly climbs half-slabs, slab-to-block transitions, and vanilla stairs while blocking full `1.0m` ledges) `[TENTATIVE]`.
- **Dolly Loading / Unloading:** Right-clicking the **Handles** selection box grabs/releases the cart; while pulling (`3.0m` load / `3.6m` unload range), holding `RMB` (**1.50s** `[TENTATIVE]`) atomically loads or unloads Tier 1 Cargo with a wireframe ground/entity preview. Stowed containers in the cart bed follow the exact same `CargoFix` / Sailboat control contract.

### 2.2 Sailboat Davit (Boat-Mounted Fixture & Hook)
- **Mounted as a Fixture:** Starts from a crafted Davit Base Mount (`mechanica:sailboatdavit-stage0`) attached into an empty Sailboat `Left/Right Storage 1..4` Cargo Slot as a **Fixture** (limit 1 per boat; never extractable by Hooks or Hand Carts; blocked on Hand Carts).
- **Sail-Furling Mutual Exclusion:**
  - **Sails Furled Required to Operate:** Davit winch controls, mounting the Davit seat, Hook latching, and trolley scrolling are blocked while sails are unfurled (`sailPosition > 0`).
  - **Retracted & Unloaded Required to Sail:** Unfurling the Sailboat sail (`LowerMastAP`) is blocked while the Davit Hook is extended (`CableDepth > DefaultCableDepth + 0.15m` `[TENTATIVE]`) or carrying Cargo.
  - *(Note: Lowered-cable sailboat sailing drag is disabled `[TENTATIVE]` since sails must already be furled during Davit operation.)*
- **Controls & Counterweight:** Reuses dock crane controls (`A`/`D`, Scroll, `W`/`S`, `RMB`, `Shift`) on its dedicated winch seat (`controllable: false`). A Boat Anchor in `Left Prow Storage` satisfies solo-winch counterweight checks.
- **Lossy Removal:** Stage 0 base mount detaches by hand; Stage 1/2 Davits are semi-permanent and require Saw deconstruction (`Ctrl+RMB` or aimed Saw hold) yielding 100% metal hardware + ~60% wood/rope `[TENTATIVE]`.

### 2.3 Unified Hook ↔ Cargo Slot Bridge & Registry
- Powered by `CargoRegistry` (`ICargoAdapter`) and atomic `CargoTransferService` (see [Cargo System Architecture](../architecture/cargo-system.md)):
  - **Container Cargo:** Chests, Storage Vessels, Crates, and Barrels (preserving inventories, labels, lid states, liquid slots, sealed state, world-coord hygiene, and perishability hygiene).
  - **Equipment Cargo:** Unoccupied Elevator Cages and Diving Bells (preserving caulk seal & air reserve; bare-hand slot detach is blocked).
  - **Failure Safety:** Broken/destroyed Carriers eject all Cargo (unpacking barrels, spawning live `EntityHoistCage` entities, dropping Stage 1/2 Davit salvage) with zero silent deletion.

### 2.4 Cargo Harnesses (Suspended Visual Rigging)
- All **Suspended** Container Cargo renders a physical rope sling / Cargo Harness matching its `SlingVisualProfile` (`BoxCrate` cradle + corner straps, `Barrel` twin rope belly loops, `StorageVessel` rope net) connecting the load to the crane Hook.
- Harnesses appear only in the `Suspended` state on both Timber Derrick Cranes and Sailboat Davits and are removed immediately once `Stowed` or `Placed`.
- Elevator Cages and Diving Bells use `BuiltInShackle` (built-in top eye-ring rigging, no extra overlay sling).

### 2.5 Unified In-World Assembly & Disassembly Grammar
- **Hybrid "Sailboat Frame + Hero Components" Model:**
  1. Craft and place a lightweight starter foundation/frame kit (or Stage 0 Davit mount).
  2. Add bulk vanilla raw materials (logs, planks, rope) stage-by-stage with `WorldInteraction` HUD hints and visible progressive shape stages.
  3. Install bespoke smithed/crafted hardware or hero mechanical parts (`metalplate-*`, future geared winches/hardware `[TENTATIVE]`).
- **Consistent Creative Shortcut:** Holding `Ctrl` (or Sprint) + `RMB` advances one stage free across all 5 buildables (`Timber Crane`, `Elevator Cage`, `Diving Bell`, `Hand Cart`, `Sailboat Davit`).
- **Disassembly Tiers:**
  - **Quick Lossless Portability (`Hand Cart`, `Elevator Cage`):** Bare-hand `Shift+RMB` (hold on Hand Cart) returns **100%** of invested materials.
  - **Permanent / Lossy Salvage (`Timber Crane`, `Diving Bell`, `Sailboat Davit`):** Saw or block teardown returns **100%** of metal/hero components and **~60%** `[TENTATIVE]` of raw wood/rope (consumable hot pitch is not refunded).

---

## 3. Explicit Non-Goals (Deferred to M4+)
- Crane-dropped Ore Blasting Bombs & Depth Charges *(M4)*
- Creative Ocean Salvage Test Targets *(M4)*
- Hand Cart lantern hook and Elevator Cage hanging lantern / tool Fixtures *(M4)*
- Wood species visual variants for cranes, carts, cages, and bells *(M4)*
- Water-entry splash & ripple effects, diving bell water-meniscus visual, and custom sound pass *(M4)*
- Tier 2 Windmill Cranes, Rotary Drilling Rigs, vulcanized resin, air compressors, diving suits, seafloor habitats, and custom worldgen *(M5–M6)*

---

## 4. Verification Gates
1. **Tier 1 (`tests/CargoFix.Tests/` & `tests/Mechanica.Tests/`):**
   - `CargoFixElectionTests`: winner election, version skew, logical-OR tweak merging, standalone defaults (`EnableBoatableBarrels == false`).
   - `CargoArchitectureTests` & `Milestone3Tests`: `CargoRegistry`, `CargoHandlingTier` (Tier 0/1/2), `SlingVisualProfile`, Fixture vs. Cargo separation, `SailboatDavit` sail-furling lock, `HandCartPhysics`, `ConstructionRules`.
2. **Tier 2 Headless Server (`scripts/headless-smoke-test.ps1 -Profile all`):**
   - `cargofix`: standalone pure fixes verified (`EnableBoatableBarrels == false`), stowed crate single/bulk lossless transfer on `EntityBoat`.
   - `mechanica`: all M1/M2/M3 assertions, Cargo Harnesses profile resolution, Sailboat Davit ↔ sail-furling mutual exclusion, atomic refusal, world-coord scrubbing & perishability flush, and zero-silent-deletion Carrier death ejection.
   - `mechanica-with-cargofix`: both mods loaded simultaneously with single elected owner, single `"oha:cargofix"` channel, boatable barrels enabled via logical-OR, and zero mod/asset errors.
3. **Manual Client Playtest:** Survival in-world building, Hand Cart feel & dolly hauling, Cargo Harnesses on Suspended crates/chests/barrels/vessels, Sailboat Davit sail-furling lock, and offshore Diving Bell expedition.
