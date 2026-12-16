# Universal Cargo and Logistics Glossary

Canonical vocabulary across code, specs, handbook entries, tooltips, HUD prompts, and error messages for *Mechanica*, *Cargo Fix*, and future *Observe. Hoist. Ascend.* systems. Related: [cargo-system.md](./cargo-system.md) | [shared-vanilla-fixes.md](./shared-vanilla-fixes.md).

## 1. Core Domain Terms

| Canonical Term | Definition | Examples | Terms to Avoid |
| :--- | :--- | :--- | :--- |
| **Cargo** | Any transportable object handled by our logistics systems, split into **Container Cargo** and **Equipment / Rig Cargo**. | **Container Cargo:** Chests, Crates, Storage Vessels, Barrels, compatible modded containers.<br>**Equipment / Rig Cargo:** Elevator Cages, Diving Bells, future salvage chunks, heavy industrial/rocketry assemblies. | "payload" (in player-facing text), narrowing to "container" or "crate/chest/barrel" when generic Cargo applies |
| **Carrier** | Any block or entity that holds Cargo or mounts Fixtures. Carrier logic must target abstract Carrier capabilities (`EntityBehaviorAttachable` / slot descriptors) rather than assuming only fixed cranes or current sailboats exist. | Timber Derrick Crane, Sailboat Davit, Hand Cart, Sailboat, Elevator Cage, future mount-drawn carts, hoisted platforms, rail vehicles. | "vehicle" (when referring to Carriers generally in system contracts) |
| **Cargo Slot** | A resting mount on a Carrier that holds Cargo. Slots may also accept compatible **Fixtures** via slot constraints/category tags (e.g., Sailboat deck slots accepting a Davit Fixture). | Sailboat `Left/Right Storage 1..4`, Hand Cart `Cargo Bed`, future platform/rail slots. | "stowage slot", "vehicle slot", "storage slot" (in new/refactored Mechanica copy) |
| **Hook** | A lifting point on a crane or davit. Shares the same Cargo payload contract as a Cargo Slot, locked to the `Suspended` state. | Timber Derrick Crane hook, Sailboat Davit hook, future Windmill Crane / Rocket Gantry hooks. | - |
| **Fixture** | Non-cargo mounted hardware that adds capability to a Carrier rather than being hauled as Cargo. Kept distinct from Cargo in the data model so cranes and dollies never treat Fixtures as extractable Cargo. | Sailboat Davit, boat seat, lantern hook, tool hook, prow anchor, shield/plaque mounts. | Treating mounted hardware as "cargo" or "container" |

## 2. Handling Tiers (Weight and Rigging Classes)

| Tier | Name | Scope and Carrier Rules |
| :--- | :--- | :--- |
| **Tier 0** | **Hand-Carriable** | Normal vanilla inventory items (empty containers, baskets, loose tools/materials). Carried in player hands/inventory and attached to Cargo Slots normally. |
| **Tier 1** | **Cart/Dolly-Loadable & Hoistable** | Filled single-block containers, Elevator Cages, Diving Bells, and light assemblies. Cannot be pocketed; moved via Hand Cart dollies or crane Hooks. |
| **Tier 2** | **Hoist-Only** | Heavy industrial, subsea salvage, and rocketry assemblies that require a crane or gantry Hook (rejected by Hand Cart dollies). |

## 3. Player-Facing Copy Rules

- **Tooltips and Handbook:** Use **Cargo**, **Cargo Slots**, **Fixtures**, **Hooks**, and **Carriers** consistently (for example, `"Mounts into an empty Sailboat Cargo Slot as a Fixture"` instead of `"storage slot"`). Never narrow **Cargo** to `"container"` when Equipment/Rig Cargo also applies.
- **WorldInteraction Help (`GetInteractionHelp`):** Keep short, imperative, and scoped to the targeted selection box (`"Operate Davit Winch"`, `"Open Barrel"`, `"Grab Handles"`). Never repeat the entity name inside selection-box labels (`"Cargo Bed"`, `"Handles"`).
- **Live Status (`GetInfoText` / `GetBlockInfo`):** Report short live state only (`Carrying: ...`, `Hull Sealed | Air Reserve: ...`). Do not repeat static keybind help inside block info.
- **Clear Errors:** State what failed and why using canonical terms (`"This Cargo Slot cannot hold that Cargo or Fixture."`, `"This Cargo is too heavy for a Hand Cart and requires a Hook (crane or davit)."`).
