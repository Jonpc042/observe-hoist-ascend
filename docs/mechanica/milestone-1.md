# Mechanica Milestone 1: Pivoting Timber Derrick Crane

Historical Milestone 1 spec (`v0.1.0-m1`, *Vintage Story* `1.22.7`, `net10.0`). See [trilogy-vision.md](../trilogy-vision.md).

## 1. Goal and Target Environment
Deliver a multiplayer-safe Tier 1 Pivoting Timber Derrick Crane that picks up, swings, raises/lowers, and places filled vanilla single-block containers back onto the block grid. Built with vanilla materials (wood, rope/flax, bronze/iron fasteners), zero worldgen, and drop-in safe for existing saves.

## 2. Crane Envelope and Motion

| Parameter | Milestone 1 Target | Notes |
| --- | --- | --- |
| **Form Factor** | Pivoting Timber Derrick | Timber mast, jib, trolley/pulley, cable, and hook. |
| **Dimensions** | 4 blocks tall x 4 blocks long | Fits docks, yards, and mineheads. |
| **Horizontal Reach (Jib)** | ~1.0-1.25 to 4.0 blocks from mast center | Inner mast clearance keeps loads from clipping the mast. |
| **Rotation** | 360° continuous | Server-authoritative yaw with client interpolation. |
| **Vertical Drop Depth** | Up to 32 blocks below jib | Covers docks, multi-story builds, and starter shafts. |

## 3. Player Controls (M1 Station Mode)
1. **Enter / Exit:** Interact with the winch to mount; `Shift` dismounts.
2. **`A` / `D`:** Rotate mast and jib left/right.
3. **`W` / `S`:** Move trolley inward/outward along the 4-block jib.
4. **`Left Click` / `Right Click`:** Extend / retract the hook and cable (up to 32 blocks).
5. **`Space`:** Latch onto an aligned container below the hook, or release/place the carried container.

*(Note: Later milestones updated crane controls to Scroll for trolley, `W`/`S` for cable, and `RMB` for latch/release; see [milestone-2.md](./milestone-2.md).)*

## 4. Supported Containers and Grid Placement
- **Supported in M1 (Single-Block Containers Only):**
  1. Single Wooden Chest (`BlockChest`, excluding double chests/trunks)
  2. Crate (`BlockCrate`)
  3. Storage Vessel (`BlockContainer`)
  4. Barrel (`BlockBarrel`, preserving both solid items and liquid state)
- **State Preservation:** Pickup captures block code, orientation, and `BlockEntity` `TreeAttribute` data server-side so items, perishables, and barrel liquids survive intact.
- **Grid Placement on Release:**
  - Releasing snaps the container onto the nearest valid grid cell below/at the hook as a normal vanilla block.
  - If the target cell is blocked, out of bounds, unsupported, or claimed, release is refused with player feedback instead of spilling or destroying items.
  - Breaking a crane while loaded is blocked (or safely drops contents without voiding items).

## 5. Deferred to Milestone 2+
- Mineshaft elevator cage and temporal stability module
- Diving bell, pressure/air gauges, and diving suits
- Boat-anchor counterweight system
- Double chests/trunks
- Sailboat-mounted or wagon-mounted cranes
- Windmill/axle power hookups
- Sounding rockets, custom materials, and worldgen structures

## 6. Verification Gates
1. **Tier 1 (`dotnet test`):** Pure-C# crane kinematics (yaw wrapping, trolley clamping, 32-block depth limits, grid-snap coordinates).
2. **Tier 2 (`VintagestoryServer.exe`):** Spawns a crane, lifts a populated Chest and liquid-filled Barrel, moves/rotates/lowers, releases back onto the grid, and verifies item/liquid preservation with zero mod errors in `server-main.log`.
3. **Asset and Handbook Hygiene:** Zero JSON/shape/texture warnings; survival recipe and handbook entry present.
4. **Client Playtest:** Smooth controls, clear hook/container alignment, and visual sync.
