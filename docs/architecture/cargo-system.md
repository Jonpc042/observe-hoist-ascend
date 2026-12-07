# Permanent Cargo System Architecture & Engineering Invariants

> **Status:** Permanent Architecture Standard (Cross-Project)
> **Glossary:** [Universal Glossary](./glossary.md)
> **Shared Vanilla Fixes:** [Shared Vanilla Fixes Architecture](./shared-vanilla-fixes.md)

This document defines the permanent behavioral contracts, runtime invariants, and extensibility seams for Cargo handling across *Mechanica* and future *Observe. Hoist. Ascend.* mods.

---

## 1. The Three Universal Cargo States

Cargo behavior is defined **once per state** rather than re-implemented per Carrier:

1. **`Placed`**
   - Standard block/BlockEntity on the voxel grid (Container Cargo) or live world entity (Equipment/Rig Cargo such as `EntityHoistCage`).
   - Exhibits normal vanilla or entity-native interactions.
2. **`Stowed`**
   - Resting inside any Carrier's **Cargo Slot** (`EntityBehaviorAttachable` inventory slot).
   - **Unified Interaction Parity:** Stowed Container Cargo maintains parity with `Placed` blocks wherever possible (`RMB`, `Shift+RMB`, `Ctrl+RMB`, `Ctrl+Shift+RMB`, liquid container transfers, and barrel GUIs), preventing held-item input collisions (e.g., eating food instead of inserting into a stowed crate).
   - **Non-Pocketable Guard:** Filled Tier 1+ Cargo cannot be detached into player pockets by bare-hand `Ctrl+RMB`; it must be unloaded via a Hook or Hand Cart dolly.
   - **No Hanging Rigging:** Stowed Cargo never renders a crane sling/harness.
3. **`Suspended`**
   - Hanging from a crane or davit **Hook**.
   - **Read-Only / Non-Interactive:** Container Cargo and inanimate Equipment/Salvage are strictly non-interactive while Suspended (cannot be opened, edited, or looted mid-air).
   - **Rideable Equipment Exception:** Manned rideable Equipment Cargo (`EntityHoistCage`: Elevator Cages and Diving Bells) remains mountable/rideable and solo-winchable while Suspended, while blocking structural edits (pitch-caulking, dismantling).
   - **Cargo Harness Visual:** Renders with an appropriate rope sling / Cargo Harness according to its `SlingVisualProfile` (unless `BuiltInShackle` for cages/bells).

---

## 2. Core Engineering Invariants (Non-Negotiable)

1. **Server-Authoritative State, Client Presentation**
   - Cargo payloads, lifecycle transitions, slot mutations, and transfers are strictly server-authoritative.
   - Rope slings/harnesses, open-barrel liquid/solid fill overlays, wireframe slot highlights, and articulated crane poses are client presentation driven by synced state.

2. **Atomic Transfers & Concurrency Safety**
   - Every transfer (`Placed <-> Suspended <-> Stowed`, or `Carrier -> Hook -> Carrier`) flows through one centralized `CargoTransferService` pathway.
   - **Pre-Mutation Validation:** Source validity, Handling Tier eligibility, land claims (`EnumBlockAccessFlags.BuildOrBreak`), `EntityBehaviorOwnable` ownership, Cargo Slot category compatibility, and ground support/clearance are validated *before* mutating the source or destination.
   - **GUI Invalidation:** All open player container GUIs (`InventoryManager.CloseInventory`, `EnumBlockEntityPacketId.Close`, `AttachedContainerWorkspace`, and stowed barrel sessions) are closed and invalidated server-side *before* capturing or lifting Cargo.

3. **Lossless Round-Trip (World-Coord & Perishability Hygiene)**
   - Moving Cargo across any sequence of states preserves 100% of relevant BlockEntity/entity state (inventories, liquids, barrel seal status & timestamps, crate types/labels/lid states, Diving Bell caulking & air reserve).
   - **World-Coord Hygiene:** On capture (`Placed -> Suspended` or `Stowed`), stored `posx`/`posy`/`posz` attributes are scrubbed so detached snapshots never reference stale grid cells. On placement (`-> Placed`), target `posx`/`posy`/`posz` and `Inventory.Pos` are cleanly remapped, with `BlockEntityCrate`'s 50ms delayed `MarkDirty(true)` re-tesselation quirk applied.
   - **Perishability Hygiene:**
     - Before capturing a `Placed` container, `UpdateAndGetTransitionStates` is flushed on all slots so source cellar/room rates are locked in up to the moment of lift.
     - While `Suspended` on a Hook or `Stowed` in a Hand Cart, containers flagged as holding transitionable contents are ticked occasionally (coarse ~30s ambient interval) and flushed again right before placement, preventing infinite-freezer or retroactive cellar-cooling exploits.
     - Vanilla sailboat Cargo Slots rely on native catch-up behavior (since sailboats cannot place containers directly into cellars, redundant sailboat ticking is avoided).

4. **Zero Silent Deletion on Carrier Failure**
   - **Deliberate Dismantling:** Player breaking/sawing/disassembling a Carrier or crane while a Cargo Slot or Hook is occupied is blocked with an actionable error.
   - **Involuntary / Destructive Failure:** If a Carrier is destroyed, killed, or broken unexpectedly (fire, explosion, Creative/command removal, boat destruction), `CargoTransferService.EjectAllCargo` / `EjectSuspendedContainer` safely ejects everything into the world:
     - Suspended or Stowed Container Cargo drops both the container block and all serialized inventory/liquid contents (including `ohaBarrelTree` contents).
     - Stowed Equipment Cargo (`ItemHoistCage`) spawns as a live `EntityHoistCage` entity preserving seal & air reserve rather than dropping an unplaceable item.
     - Stage 1/2 Sailboat Davit **Fixtures** drop lossy hardware-preserving salvage rather than unattachable stage items.

5. **Extensible Cargo Registry (No Hardcoded Type Chains)**
   - Cargo eligibility, `CargoKind`, `CargoHandlingTier`, category code, `SlingVisualProfile`, and capture/restore/ejection behavior are registered through `CargoRegistry` (`ICargoAdapter`), replacing scattered `if (block is ...)` chains.
   - **Cross-Mod Opt-In Without Hard Dependencies:** Sibling mods (like *Naturalia*) and third-party mods can opt in declaratively via JSON collectible attributes (`attributes.mechanicaCargo`), while dependent mods (like *Astronautica*) can register full C# `ICargoAdapter` implementations.
   - **Fixture Separation:** `CargoRegistry` explicitly separates **Fixtures** (`IsFixture`) from **Cargo** so Hooks and dollies never treat mounted hardware as extractable Cargo.

6. **Handling Tiers Enforcement**
   - `HandCart` dollies enforce `Tier <= CargoHandlingTier.CartAndHoist` (`Tier 1`).
   - Cranes / Hooks support up to `CargoHandlingTier.HoistOnly` (`Tier 2`), subject to host/tier envelope rules.
