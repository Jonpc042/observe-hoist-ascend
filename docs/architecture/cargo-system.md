# Cargo System Architecture and Invariants

Permanent behavioral contracts, runtime invariants, and extensibility seams for Cargo handling across *Mechanica* and future *Observe. Hoist. Ascend.* mods. See also [glossary.md](./glossary.md) and [shared-vanilla-fixes.md](./shared-vanilla-fixes.md).

## 1. The Three Universal Cargo States

Cargo behavior is defined once per state rather than re-implemented per Carrier:

1. **`Placed`**
   - Standard block/BlockEntity on the voxel grid (Container Cargo) or live world entity (Equipment/Rig Cargo such as `EntityHoistCage`).
   - Uses normal vanilla or entity-native interactions.
2. **`Stowed`**
   - Resting inside a Carrier's **Cargo Slot** (`EntityBehaviorAttachable` inventory slot).
   - **Interaction Parity:** Stowed Container Cargo matches `Placed` block interactions wherever possible (`RMB`, `Shift+RMB`, `Ctrl+RMB`, `Ctrl+Shift+RMB`, liquid transfers, and barrel GUIs) and prevents held-item collisions (such as eating food instead of inserting into a stowed crate).
   - **Non-Pocketable Guard:** Filled Tier 1+ Cargo cannot be detached into player pockets by bare-hand `Ctrl+RMB`; it must be unloaded via a Hook or Hand Cart dolly.
   - **No Hanging Rigging:** Stowed Cargo never renders a crane sling or harness.
3. **`Suspended`**
   - Hanging from a crane or davit **Hook**.
   - **Read-Only:** Container Cargo and inanimate Equipment/Salvage cannot be opened, edited, or looted mid-air.
   - **Rideable Equipment Exception:** Manned `EntityHoistCage` rigs (Elevator Cages and Diving Bells) stay mountable, rideable, and solo-winchable while Suspended, while blocking structural edits (pitch-caulking, dismantling).
   - **Cargo Harness Visual:** Renders a rope sling / Cargo Harness using its `SlingVisualProfile` (unless `BuiltInShackle` for cages/bells).

## 2. Core Engineering Invariants

1. **Server-Authoritative State, Client Presentation**
   - Cargo payloads, lifecycle transitions, slot mutations, and transfers are server-authoritative.
   - Rope slings/harnesses, open-barrel liquid/solid fill overlays, wireframe slot highlights, and articulated crane poses are client presentation driven by synced state.

2. **Atomic Transfers and Concurrency Safety**
   - Every transfer (`Placed <-> Suspended <-> Stowed`, or `Carrier -> Hook -> Carrier`) goes through `CargoTransferService`.
   - **Pre-Mutation Validation:** Source validity, Handling Tier eligibility, land claims (`EnumBlockAccessFlags.BuildOrBreak`), `EntityBehaviorOwnable` ownership, Cargo Slot category compatibility, and ground support/clearance are checked before mutating source or destination.
   - **GUI Invalidation:** Open player container GUIs (`InventoryManager.CloseInventory`, `EnumBlockEntityPacketId.Close`, `AttachedContainerWorkspace`, and stowed barrel sessions) are closed and invalidated server-side before capturing or lifting Cargo.

3. **Lossless Round-Trip (World-Coord and Perishability Hygiene)**
   - Moving Cargo across states preserves BlockEntity and entity state (inventories, liquids, barrel seal status and timestamps, crate types/labels/lid states, Diving Bell caulking and air reserve).
   - **World-Coord Hygiene:** On capture (`Placed -> Suspended` or `Stowed`), stored `posx`/`posy`/`posz` attributes are cleared so snapshots do not reference stale grid cells. On placement (`-> Placed`), target `posx`/`posy`/`posz` and `Inventory.Pos` are remapped, with `BlockEntityCrate`'s 50ms delayed `MarkDirty(true)` re-tesselation fix applied.
   - **Perishability Hygiene:**
     - Before capturing a `Placed` container, `UpdateAndGetTransitionStates` is flushed on all slots so cellar/room rates are locked in up to the moment of lift.
     - While `Suspended` on a Hook or `Stowed` in a Hand Cart, containers with transitionable contents tick on a coarse ~30s ambient interval and flush again right before placement, preventing infinite-freezer or retroactive cellar-cooling exploits.
     - Vanilla sailboat Cargo Slots rely on native catch-up behavior (sailboats cannot place containers straight into cellars, so extra sailboat ticking is unnecessary).

4. **Zero Silent Deletion on Carrier Failure**
   - **Deliberate Dismantling:** Breaking, sawing, or disassembling a Carrier or crane while a Cargo Slot or Hook is occupied is blocked with a clear error.
   - **Destructive Failure:** If a Carrier is destroyed, killed, or removed unexpectedly (fire, explosion, Creative/command removal, boat destruction), `CargoTransferService.EjectAllCargo` / `EjectSuspendedContainer` drops everything into the world:
     - Suspended or Stowed Container Cargo drops both the container block and all serialized inventory/liquid contents (including `ohaBarrelTree` contents).
     - Stowed Equipment Cargo (`ItemHoistCage`) spawns as a live `EntityHoistCage` preserving seal and air reserve rather than dropping an unplaceable item.
     - Stage 1/2 Sailboat Davit **Fixtures** drop hardware-preserving salvage rather than unattachable stage items.

5. **Extensible Cargo Registry (No Hardcoded Type Chains)**
   - Cargo eligibility, `CargoKind`, `CargoHandlingTier`, category code, `SlingVisualProfile`, and capture/restore/ejection logic live in `CargoRegistry` (`ICargoAdapter`) instead of scattered `if (block is ...)` chains.
   - **Cross-Mod Opt-In Without Hard Dependencies:** Sibling mods (`Naturalia`) and third-party mods can opt in via JSON collectible attributes (`attributes.mechanicaCargo`), while dependent mods (`Astronautica`) can register C# `ICargoAdapter` implementations.
   - **Fixture Separation:** `CargoRegistry` keeps **Fixtures** (`IsFixture`) separate from **Cargo** so Hooks and dollies never treat mounted hardware as extractable Cargo.

6. **Handling Tier Enforcement**
   - `HandCart` dollies enforce `Tier <= CargoHandlingTier.CartAndHoist` (`Tier 1`).
   - Cranes and Hooks support up to `CargoHandlingTier.HoistOnly` (`Tier 2`), subject to host/tier rules.
