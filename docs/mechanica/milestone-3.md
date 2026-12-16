# Mechanica Milestone 3: Carriers, Cargo, and In-World Construction

Milestone 3 spec for `mechanica`, aligned with [roadmap.md](./roadmap.md). Standards: [glossary.md](../architecture/glossary.md), [cargo-system.md](../architecture/cargo-system.md), [shared-vanilla-fixes.md](../architecture/shared-vanilla-fixes.md). See [trilogy-vision.md](../trilogy-vision.md) and [milestone-2.md](./milestone-2.md).

## 1. Goal and Scope
Complete `Mechanica`'s Bronze Age logistics and construction loop on *Vintage Story* `1.22.7` (`net10.0`) with zero worldgen, vanilla progression materials, and the shared [cargo-system.md](../architecture/cargo-system.md) contract:
- **In-World Assembly:** Build large contraptions (`Timber Derrick Crane`, `Elevator Cage`, `Diving Bell`, `Hand Cart`, `Sailboat Davit`) stage-by-stage from a starter kit, bulk raw materials, and metal hardware.
- **Physical Cargo Transport:** Move Tier 1 Container Cargo (Chests, Storage Vessels, Crates, Barrels) and Equipment Cargo (Elevator Cages, Diving Bells) across `Placed`, `Stowed`, and `Suspended` states between ground, Hand Carts, Sailboats, and Timber/Davit Hooks.
- **Shared Vanilla Cargo Fixes:** Stowed Cargo/container fixes live in `src/Shared/CargoFix/` so `Mechanica` and standalone `CargoFix` (`cargofix`) share one codebase with no cross-dependency.

## 2. Planned M3 Features

### 2.1 Hand Cart (1-Slot Dray and Dolly Carrier)
- **Single Cargo Slot:** Two-wheeled timber Carrier with one central Cargo Slot accepting **Tier 0-1** Cargo (`Chest`, `Storage Vessel`, `Crate`, `Barrel`, `Basket`, `Elevator Cage`, `Diving Bell`). Rejects **Tier 2 (Hoist-Only)** Cargo.
- **Pulling Tradeoffs:**
  - Uses both hands (`Shift` detaches; blocks normal item/block tool use while pulling).
  - Cuts walk speed by 25% (`-0.25` walkspeed modifier) `[TENTATIVE]`.
  - Halves jump height and caps step-up at `0.65m` (substepped horizontal probing climbs half-slabs, slab-to-block steps, and stairs while blocking `1.0m` ledges) `[TENTATIVE]`.
- **Dolly Loading / Unloading:** Right-clicking the Handles selection box grabs or releases the cart. While pulling (`3.0m` load / `3.6m` unload range), holding `RMB` (`1.50s` `[TENTATIVE]`) loads or unloads Tier 1 Cargo with a wireframe preview. Stowed containers follow the same `CargoFix` / Sailboat control contract.

### 2.2 Sailboat Davit (Boat-Mounted Fixture and Hook)
- **Mounted Fixture:** Built from a Davit Base Mount (`mechanica:sailboatdavit-stage0`) placed into an empty Sailboat `Left/Right Storage 1..4` Cargo Slot (limit 1 per boat; never extractable by Hooks or Hand Carts; blocked on Hand Carts).
- **Sail-Furling Mutual Exclusion:**
  - Davit winch controls, seat mounting, Hook latching, and trolley scroll are blocked while sails are unfurled (`sailPosition > 0`).
  - Unfurling the sail (`LowerMastAP`) is blocked while the Davit Hook is extended (`CableDepth > DefaultCableDepth + 0.15m` `[TENTATIVE]`) or carrying Cargo.
  - *(Lowered-cable sailing drag is disabled `[TENTATIVE]` because sails must already be furled during Davit use.)*
- **Controls and Counterweight:** Reuses dock crane controls (`A`/`D`, Scroll, `W`/`S`, `RMB`, `Shift`) on its winch seat (`controllable: false`). A Boat Anchor in `Left Prow Storage` satisfies solo-winch counterweight checks.
- **Removal:** Stage 0 detaches by hand; Stage 1/2 Davits require Saw dismantling (`Ctrl+RMB` or aimed Saw hold), returning metal hardware and ~60% wood/rope `[TENTATIVE]`.

### 2.3 Hook <-> Cargo Slot Bridge and Registry
Powered by `CargoRegistry` (`ICargoAdapter`) and `CargoTransferService` (see [cargo-system.md](../architecture/cargo-system.md)):
- **Container Cargo:** Chests, Storage Vessels, Crates, and Barrels (preserving inventories, labels, lid states, liquids, sealed state, world coords, and perishability).
- **Equipment Cargo:** Unoccupied Elevator Cages and Diving Bells (preserving caulk seal and air reserve; bare-hand slot detach is blocked).
- **Failure Safety:** Destroyed Carriers eject all Cargo (unpacking barrels, spawning live `EntityHoistCage` entities, dropping Stage 1/2 Davit salvage) with no silent deletion.

### 2.4 Cargo Harnesses (Suspended Rigging)
- Suspended Container Cargo renders a rope sling / Cargo Harness matching its `SlingVisualProfile` (`BoxCrate` cradle and corner straps, `Barrel` twin rope belly loops, `StorageVessel` rope net).
- Harnesses appear only while `Suspended` on Timber Derrick Cranes and Sailboat Davits, and vanish once `Stowed` or `Placed`.
- Elevator Cages and Diving Bells use `BuiltInShackle` (built-in top eye-ring rigging, no overlay sling).

### 2.5 In-World Assembly and Disassembly
- **Hybrid "Sailboat Frame + Hero Components" Flow:**
  1. Craft and place a starter frame kit (or Stage 0 Davit mount).
  2. Add bulk vanilla materials (logs, planks, rope) stage-by-stage with `WorldInteraction` HUD hints and progressive shapes.
  3. Install smithed/crafted hardware (`metalplate-*`, future geared winches `[TENTATIVE]`).
- **Creative Shortcut:** Holding `Ctrl` (or Sprint) + `RMB` advances one stage free across all 5 buildables (`Timber Crane`, `Elevator Cage`, `Diving Bell`, `Hand Cart`, `Sailboat Davit`).
- **Disassembly Tiers:**
  - **Lossless Portability (`Hand Cart`, `Elevator Cage`):** Bare-hand `Shift+RMB` (hold on Hand Cart) returns all invested materials.
  - **Hardware-Preserving Salvage (`Timber Crane`, `Diving Bell`, `Sailboat Davit`):** Saw or block teardown returns all metal/hero parts and ~60% `[TENTATIVE]` of wood/rope (consumable hot pitch is not refunded).

## 3. Deferred to M4+
- Crane-dropped Ore Blasting Bombs and Depth Charges *(M4)*
- Creative Ocean Salvage Test Targets *(M4)*
- Hand Cart lantern hook and Elevator Cage hanging lantern / tool Fixtures *(M4)*
- Wood species visual variants for cranes, carts, cages, and bells *(M4)*
- Water-entry splash/ripple effects, diving bell water-meniscus visual, and custom sound pass *(M4)*
- Windmill Cranes, Rotary Drilling Rigs, vulcanized resin, air compressors, diving suits, seafloor habitats, and custom worldgen *(M5-M6)*

## 4. Verification Gates
1. **Tier 1 (`tests/CargoFix.Tests/` and `tests/Mechanica.Tests/`):**
   - `CargoFixElectionTests`: winner election, version skew, logical-OR tweak merge, standalone defaults (`EnableBoatableBarrels == false`).
   - `CargoArchitectureTests` and `Milestone3Tests`: `CargoRegistry`, `CargoHandlingTier` (Tier 0/1/2), `SlingVisualProfile`, Fixture vs. Cargo separation, `SailboatDavit` sail-furling lock, `HandCartPhysics`, `ConstructionRules`.
2. **Tier 2 (`scripts/headless-smoke-test.ps1 -Profile all`):**
   - `cargofix`: standalone fixes verified (`EnableBoatableBarrels == false`), stowed crate single/bulk transfer on `EntityBoat`.
   - `mechanica`: M1/M2/M3 assertions, Cargo Harness profiles, Sailboat Davit <-> sail-furling lock, atomic refusal, world-coord and perishability sync, and Carrier death ejection.
   - `mechanica-with-cargofix`: both mods loaded together with one elected owner, one `"oha:cargofix"` channel, boatable barrels enabled via logical-OR, and zero mod/asset errors.
3. **Manual Playtest:** Survival in-world building, Hand Cart handling and dolly hauling, Cargo Harnesses on Suspended Cargo, Sailboat Davit sail-furling lock, and offshore Diving Bell diving.
