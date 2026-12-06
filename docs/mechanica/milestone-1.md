# Milestone 1 Spec â€” Pivoting Timber Derrick Crane

> **Status:** Active target spec for Milestone 1 (`GalacticStoryCore` v0.1).
> **Creative North Star:** [vision.md](../trilogy-vision.md)

## 1. Goal & Target Environment
Deliver **one complete, tactile, multiplayer-safe mechanism**: a **Tier 1 Pivoting Timber Derrick Crane** that picks up, swings, raises/lowers, and places filled vanilla single-block containers back onto the world grid cleanly.

- **Target Vintage Story Version:** `1.22.7` (`.NET 10`, `net10.0`)
- **Working Mod ID / Name:** `galacticstorycore` (*Galactic Story: Terrestrial Engineering* â€” working title)
- **Mod Split Alignment:** Mod 1 (*Terrestrial Engineering*, `galacticstorycore`) handles earthbound mechanisms; Mod 2 (*Lunar Expansion*) will depend on Mod 1 later.
- **Entry Philosophy:** 100% vanilla entry materials and recipes (wood, rope/flax, bronze/iron fasteners as tuned during implementation), zero worldgen, drop-in safe for existing worlds.

---

## 2. Crane Envelope & Motion
The Tier 1 crane uses **guided, predictable kinematic motion** (with subtle animation/audio polish added after core mechanics are rock-solid):

| Parameter | Milestone 1 Target | Notes |
| --- | --- | --- |
| **Form Factor** | Pivoting Timber Derrick | Timber mast + angled/horizontal jib, trolley/pulley, cable, and hook. |
| **Dimensions** | **4 blocks tall Ã— 4 blocks long** | Compact enough for docks, yards, and mineheads. |
| **Horizontal Reach (Jib)** | **~1.0â€“1.25 blocks to 4.0 blocks** from mast center | Full 4-block jib translation with inner mast clearance so payloads don't clip the mast. |
| **Rotation** | **360Â° continuous** (or bounded if geometry dictates) | Smooth server-authoritative yaw with client interpolation. |
| **Vertical Drop Depth** | **Up to 32 blocks** below jib/boom | Supports docks, multi-story builds, and starter shafts. |

---

## 3. Player Controls (Milestone 1 Mount / Station Mode)
In Milestone 1, the crane operates as a **single-player-operable mount/station** (interactive individual parts come later as a hybrid upgrade):

1. **Enter / Exit Controls:** Interact with the winch station to mount/drive; `Shift` (sneak) dismounts safely.
2. **`A` / `D`:** Rotate mast & jib left/right.
3. **`W` / `S`:** Translate trolley/pulley inward/outward along the 4-block jib.
4. **`Left Click` / `Right Click`:** Extend / retract the hook & cable (up to 32 blocks deep).
   - *Implementation note:* Verify during client playtest that mouse-button interception while seated doesn't fight vanilla block breaking/interaction; keep an accessible keyboard fallback/config if needed.
5. **`Space`:** Latch onto an aligned target container below the hook, or release/place the currently carried container.

---

## 4. Supported Containers & Grid Placement Rules
- **Supported in Milestone 1 (Single-Block Containers Only):**
  1. Single **Wooden Chest** (`BlockChest` â€” **double chests / trunks are explicitly excluded in M1**)
  2. **Crate** (`BlockCrate`)
  3. **Storage Vessel** (`BlockContainer` / clay vessels)
  4. **Barrel** (`BlockBarrel` â€” must preserve **both** solid items and liquid liters/types)
- **Serialization Fidelity:** Picking up a container captures its full block code, orientation/facing, and `BlockEntity` attributes (`TreeAttribute` snapshot) server-side so items, perishables, and barrel liquids are preserved losslessly.
- **Grid Placement on Release:**
  - Releasing (`Space`) snaps the suspended container onto the nearest valid target block position below/at the hook and immediately places it as a **fully functional vanilla block** (openable and interactable right away).
  - **Safety rule:** If the target cell is obstructed, out of bounds, unsupported, or claimed/protected, **refuse the release** and give the player clear feedback (HUD/chat/sound)â€”never silently destroy or spill container contents.
  - **Crane teardown safety:** While holding a container, either prevent breaking the crane or safely drop/place/spill contents cleanly without voiding items.

---

## 5. Explicit Non-Goals (Deferred to Milestone 2+)
Do **not** implement these in Milestone 1:
- Mineshaft elevator cage & temporal stability module
- Diving bell, pressure/air gauges, or tethered/untethered suits
- Vanilla boat-anchor counterweight system
- Double chests / trunks (`2`-block merged chests)
- Mounting cranes onto sailboats or wagons
- Mechanical power (windmill/axle) hookups
- Sounding rockets, custom ores/materials, or any worldgen structures

---

## 6. Definition of Done (Verification Gates)
Milestone 1 is complete only when all four gates pass:
1. **Tier 1 Unit Tests (`dotnet test`):** Pure-C# crane kinematics (yaw wrapping, radial trolley clamping, 32-block cable depth limits, grid-snap coordinates) pass cleanly.
2. **Tier 2 Headless Server Integration Test (`VintagestoryServer.exe`):** Automated in-mod debug harness spawns a crane, picks up a populated Chest and a liquid-filled Barrel, rotates/translates/lowers, releases back onto the block grid, and asserts **100% lossless item & liquid preservation** plus zero `[Error]`/`[Fatal]` mod entries in `server-main.log`.
3. **Asset & Handbook Hygiene:** Zero JSON/shape/texture warnings in server and client logs; basic vanilla-material survival recipe and handbook entry present.
4. **Client Playtest Sign-Off:** Manual check in-game confirming smooth controls, clear hook/container alignment, and clean visual sync.
