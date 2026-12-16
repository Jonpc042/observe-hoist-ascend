# Mechanica Milestone 1 Architecture Snapshot

Historical architecture snapshot from Milestone 1 (`v0.1.0-m1`, *Vintage Story* `1.22.7`, `net10.0`). For the current cross-project Cargo architecture and glossary, see [cargo-system.md](../architecture/cargo-system.md), [glossary.md](../architecture/glossary.md), and [shared-vanilla-fixes.md](../architecture/shared-vanilla-fixes.md). See [roadmap.md](./roadmap.md) for current scope.

## 1. Module Seams and Ownership

`GalacticStoryCore` separates simulation, payload transfer, networking, world hosts, and client rendering so later hosts (sailboat davits, rail cranes, elevator cages, diving bells) reuse one core:

- **`Core/` (no `ICoreClientAPI`/rendering dependencies):**
  - `CraneConfig`: Envelope constants (`MastHeightBlocks = 4.0`, `JibPivotHeight = 3.65`, `MinTrolleyOffset = 1.15`, `MaxTrolleyOffset = 4.0`, `MinCableDepth = 0.5`, `MaxCableDepth = 32.0`, motion speeds).
  - `CraneInputState`: Normalized input flags (`RotateDir`, `TrolleyDir`, `CableDir`, `IsActive`).
  - `CraneState`: Authoritative pose (`Yaw`, `TrolleyOffset`, `CableDepth`) and optional `CranePayloadData? Payload`.
  - `CraneKinematics`: Step math, clamping, world hook coordinates, 90° cardinal yaw snapping, and block grid snapping.
  - `ICraneHost`: Host abstraction implemented by `BlockEntityTimberCrane` in M1.
- **`Payload/` (server-authoritative container transfer):**
  - `CranePayloadData`: Snapshot of `BlockCode`, serialized `TreeAttribute` bytes, and `OriginalMeshAngle`.
  - `CranePayloadService`: Single-block container allowlist, land claim checks, open-GUI closure, silent block removal (`SetBlock(0, pos)`), solid-below validation, and restoration with 90° `meshAngle` snapping.
- **`Network/` (Protobuf packets):**
  - `CraneControlPacket` and `CraneStatePacket` over channel `galacticstorycore:crane`.
- **`Blocks/` (M1 static world host):**
  - `BlockTimberCrane`: 1x4x1 `BlockBehaviorMultiblock` timber derrick; right-click mounts the winch; loaded cranes cannot be broken (`BreakBlock` server guard) until unloaded.
  - `BlockEntityTimberCrane`: Implements `ICraneHost`, `IMountable`, and `IMountableSeat`; runs 50ms authoritative server step ticks.
- **`Client/` (input interception and rendering):**
  - `CraneInputHandler`: Captures `WASD`, `Left`/`Right` mouse, edge-triggered `Space` (latch/release), and `Shift` (dismount).
  - `CraneRenderer`: `IRenderer` (`Opaque`, `ShadowNear`, `ShadowFar`, `RenderRange => 64`) drawing jib, trolley, Y-scaled cable, hook, and carried container mesh.
- **`Testing/` (`#if DEBUG` Tier 2 smoke suite):**
  - `CraneSmokeTestSuite`: Runs when `GS_SMOKE_TEST=1` on `EnumServerRunPhase.RunGame`.

## 2. Coordinate and Transform Convention

Consistent across `CraneKinematics` and `CraneRenderer`:
- At `Yaw = 0` radians, the jib points along `+Z` from `(AnchorX + 0.5, AnchorY + JibPivotHeight, AnchorZ + 0.5)`.
- Rotating by `+Yaw` around `+Y` (matching `Matrixf.RotateY(yaw)`):
  - Forward vector in XZ: `(Math.Sin(yaw), 0, Math.Cos(yaw))`
  - Hook world position:
    - `X = AnchorX + 0.5 + Math.Sin(Yaw) * TrolleyOffset`
    - `Y = AnchorY + JibPivotHeight - CableDepth`
    - `Z = AnchorZ + 0.5 + Math.Cos(Yaw) * TrolleyOffset`
- On container placement, `meshAngle` snaps to `CraneKinematics.SnapYawToCardinal(Yaw)` (nearest multiple of $\pi / 2$ in $[0, 2\pi)$) for `BlockEntityGenericTypedContainer` and `BlockEntityCrate`.

## 3. Safety Contracts

1. **Server-authoritative state:** Clients send `CraneControlPacket` intent; the server mutates `CraneState`, lifts containers, and places blocks.
2. **No silent content loss:** Pickup closes open player inventories first and uses `SetBlock(0, pos)` instead of `OnBlockBroken`. Release checks claims, open space, and solid ground below (`SideSolid[BlockFacing.UP.Index]`) before clearing `State.Payload`.
3. **Teardown guard:** Server `BreakBlock` denies breaking `BlockTimberCrane` (or its `BlockMultiblock` fillers) while `State.HasPayload` is true.
