# Galactic Story Core â€” Milestone 1 Architecture

> **Status:** Historical Architecture Snapshot (Milestone 1 / `v0.1.0-m1`). For the current permanent cross-project Cargo architecture and glossary, see [Cargo System Architecture](../architecture/cargo-system.md), [Universal Glossary](../architecture/glossary.md), and [Shared Vanilla Fixes Architecture](../architecture/shared-vanilla-fixes.md). See [roadmap.md](./roadmap.md) for current scope.
> **Target Platform:** Vintage Story `1.22.7` (`net10.0`)

## 1. Module Seams & Ownership

`GalacticStoryCore` separates pure simulation, world payload transfer, networking, world hosts, and client presentation so Milestone 2+ hosts (sailboat davits, sliding rail cranes, elevator cages, diving bells) reuse the same backbone:

- **`Core/` (Pure C#, zero `ICoreClientAPI`/rendering dependencies):**
  - `CraneConfig`: Envelope constants (`MastHeightBlocks = 4.0`, `JibPivotHeight = 3.65`, `MinTrolleyOffset = 1.15`, `MaxTrolleyOffset = 4.0`, `MinCableDepth = 0.5`, `MaxCableDepth = 32.0`, motion speeds).
  - `CraneInputState`: Normalized directional input flags (`RotateDir`, `TrolleyDir`, `CableDir`, `IsActive`).
  - `CraneState`: Authoritative pose (`Yaw`, `TrolleyOffset`, `CableDepth`) and optional `CranePayloadData? Payload`.
  - `CraneKinematics`: Deterministic step math, clamping, world hook coordinate solver, 90Â° cardinal yaw snapping, and block grid coordinate snapping.
  - `ICraneHost`: Host abstraction implemented by `BlockEntityTimberCrane` in M1 (and future sailboat/rail crane attachments in M2+).
- **`Payload/` (Server-authoritative lossless container transfer):**
  - `CranePayloadData`: Snapshot of `BlockCode`, serialized `TreeAttribute` bytes, and `OriginalMeshAngle`.
  - `CranePayloadService`: Enforces the single-block container allowlist, land claim checks, open-GUI closure, silent block removal (`SetBlock(0, pos)`), solid-below support validation, and lossless restoration with 90Â° `meshAngle` snapping.
- **`Network/` (Protobuf client-to-server control & server-to-client sync):**
  - `CraneControlPacket` & `CraneStatePacket` over channel `galacticstorycore:crane`.
- **`Blocks/` (M1 static world host):**
  - `BlockTimberCrane`: 1Ã—4Ã—1 `BlockBehaviorMultiblock` timber derrick; right-click mounts the winch station; loaded cranes cannot be broken (`BreakBlock` server guard) until unloaded.
  - `BlockEntityTimberCrane`: Implements `ICraneHost`, `IMountable`, `IMountableSeat`; drives 50ms authoritative server step ticks.
- **`Client/` (Client-only input interception & articulated rendering):**
  - `CraneInputHandler`: Captures `WASD` + `Left`/`Right` mouse (preventing block breaking/using while seated) + edge-triggered `Space` (latch/release) + `Shift` (dismount).
  - `CraneRenderer`: `IRenderer` (`Opaque`, `ShadowNear`, `ShadowFar`, `RenderRange => 64`) drawing jib, trolley, Y-scaled cable, hook, and live carried container mesh.
- **`Testing/` (`#if DEBUG` Tier 2 headless server suite):**
  - `CraneSmokeTestSuite`: Executed when `GS_SMOKE_TEST=1` on `EnumServerRunPhase.RunGame`.

---

## 2. Coordinate & Transform Convention

Consistent across `CraneKinematics` and `CraneRenderer`:
- At `Yaw = 0` radians, the jib points along **`+Z`** from the mast pivot `(AnchorX + 0.5, AnchorY + JibPivotHeight, AnchorZ + 0.5)`.
- Rotating by `+Yaw` around `+Y` (matching Vintage Story `Matrixf.RotateY(yaw)`):
  - Forward vector in XZ: `(Math.Sin(yaw), 0, Math.Cos(yaw))`
  - Hook world position:
    - `X = AnchorX + 0.5 + Math.Sin(Yaw) * TrolleyOffset`
    - `Y = AnchorY + JibPivotHeight - CableDepth`
    - `Z = AnchorZ + 0.5 + Math.Cos(Yaw) * TrolleyOffset`
- On container placement, `meshAngle` is snapped to `CraneKinematics.SnapYawToCardinal(Yaw)` (nearest multiple of $\pi / 2$ in $[0, 2\pi)$) for `BlockEntityGenericTypedContainer` and `BlockEntityCrate`.

---

## 3. Safety & Invariant Contracts

1. **Server-Authoritative State:** Clients only transmit `CraneControlPacket` intent; only the server mutates `CraneState`, picks up containers, or places blocks.
2. **No Silent Content Loss:** Pickup closes open player inventories first and uses `SetBlock(0, pos)` (avoiding `OnBlockBroken` item drops). Release validates claims, unobstructed placement, and solid ground below (`SideSolid[BlockFacing.UP.Index]`) before clearing `State.Payload`.
3. **Teardown Guard:** Server `BreakBlock` event denies breaking a `BlockTimberCrane` (or any of its `BlockMultiblock` filler blocks) while `State.HasPayload` is true.
