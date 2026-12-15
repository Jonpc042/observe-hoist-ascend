using System;
using Mechanica.Core;
using Mechanica.Entities;
using Mechanica.Items;
using Mechanica.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Mechanica.Cargo;

/// <summary>
/// Single centralized, atomic transfer pipeline for all Cargo transitions:
/// Placed &lt;-&gt; Suspended &lt;-&gt; Stowed, Carrier &lt;-&gt; Hook &lt;-&gt; Carrier,
/// and zero-silent-deletion Carrier failure ejection.
/// </summary>
public static class CargoTransferService
{
    public const string ErrorHoistOnly = "cargo-error-hoistonly";
    private static readonly AssetLocation SoundLatch = new("game:sounds/effect/latch");

    public static bool TryCraneToggleLatch(ICraneHost host, IServerPlayer? player, out string? feedbackCode)
    {
        feedbackCode = null;
        if (host?.World is not IWorldAccessor world || world.Api is not ICoreServerAPI sapi)
        {
            return false;
        }

        if (!host.TryGetHookWorldPos(out double hx, out double hy, out double hz))
        {
            return false;
        }

        long excludeEntityId = host.HostId.Kind == CraneHostKind.EntitySlot ? host.HostId.EntityId : 0;
        int excludeSlotIdx = host.HostId.Kind == CraneHostKind.EntitySlot ? host.HostId.SlotIndex : -1;
        float jibWorldYaw = CraneKinematics.NormalizeYaw(host.BaseWorldYaw + host.State.Yaw);

        if (!host.State.HasAnyPayload)
        {
            // 1. Try latching nearby unlatched Equipment/Rig Cargo entity
            EntityHoistCage? targetCage = FindNearbyUnlatchedCage(world, hx, hy, hz);
            if (targetCage != null)
            {
                if (player != null && !world.Claims.TryAccess(player, targetCage.Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak))
                {
                    feedbackCode = CranePayloadService.ErrorClaim;
                    return false;
                }

                host.State.LatchedEntityId = targetCage.EntityId;
                host.State.LatchedEntityOriginalYaw = CraneKinematics.NormalizeYaw(targetCage.Pos.Yaw);
                host.State.LatchedEntityPickupJibYaw = jibWorldYaw;
                targetCage.AttachToCrane(host.HostId);

                double pivotY = host.AnchorWorldPos.Y + host.Envelope.JibPivotHeight;
                float minClearDepth = CraneKinematics.ClampCableDepth(
                    (float)(pivotY - (targetCage.Pos.InternalY + 0.05 + CraneConfig.HoistCageAssemblyBottomOffset)),
                    host.Envelope);
                if (host.State.CableDepth > minClearDepth)
                {
                    host.State.CableDepth = minClearDepth;
                }

                SyncLatchedEntity(host, targetCage);
                sapi.World.PlaySoundAt(SoundLatch, hx, hy, hz, null, true, 12f, 0.9f);
                return true;
            }

            // 2. Try extracting from a nearby Carrier Cargo Slot
            if (CarrierSlotService.FindNearestAttachableSlot(
                world,
                new Vec3d(hx, hy - 0.5, hz),
                0.95,
                1.45,
                wantEmpty: false,
                requiredCategoryCode: null,
                out CarrierSlotTarget slotTarget,
                excludeEntityId: excludeEntityId,
                excludeSlotIndex: excludeSlotIdx))
            {
                if (slotTarget.Slot.Itemstack?.Collectible is ItemHoistCage)
                {
                    double spawnY = Math.Max(slotTarget.WorldBase.Y + 0.15, CraneKinematics.ComputeLatchedCageBottomY(hy));
                    if (!TryExtractHoistCageFromSlot(
                        world,
                        player,
                        slotTarget,
                        new Vec3d(hx, spawnY, hz),
                        slotTarget.Carrier.Pos.Yaw,
                        out EntityHoistCage? extractedCage,
                        out feedbackCode) || extractedCage == null)
                    {
                        return false;
                    }

                    host.State.LatchedEntityId = extractedCage.EntityId;
                    host.State.LatchedEntityOriginalYaw = CraneKinematics.NormalizeYaw(extractedCage.Pos.Yaw);
                    host.State.LatchedEntityPickupJibYaw = jibWorldYaw;
                    extractedCage.AttachToCrane(host.HostId);

                    double pivotY = host.AnchorWorldPos.Y + host.Envelope.JibPivotHeight;
                    float minClearDepth = CraneKinematics.ClampCableDepth(
                        (float)(pivotY - (spawnY + 0.05 + CraneConfig.HoistCageAssemblyBottomOffset)),
                        host.Envelope);
                    if (host.State.CableDepth > minClearDepth)
                    {
                        host.State.CableDepth = minClearDepth;
                    }

                    SyncLatchedEntity(host, extractedCage);
                    sapi.World.PlaySoundAt(SoundLatch, hx, hy, hz, null, true, 12f, 0.9f);
                    return true;
                }

                if (!TryExtractPayloadFromSlot(world, player, slotTarget, jibWorldYaw, out CranePayloadData? slotPayload, out feedbackCode)
                    || slotPayload == null)
                {
                    return false;
                }

                host.State.Payload = slotPayload;
                double pivotSlotY = host.AnchorWorldPos.Y + host.Envelope.JibPivotHeight;
                float minClearSlotPayload = CraneKinematics.ClampCableDepth(
                    (float)(pivotSlotY - (slotTarget.WorldBase.Y + 0.1 + CraneConfig.GetAssemblyBottomOffset(true))),
                    host.Envelope);
                if (host.State.CableDepth > minClearSlotPayload)
                {
                    host.State.CableDepth = minClearSlotPayload;
                }

                sapi.World.PlaySoundAt(SoundLatch, hx, hy, hz, null, true, 12f, 0.9f);
                return true;
            }

            // 3. Try lifting Placed Container Cargo from the world grid
            var (bx, by, bz) = CraneKinematics.WorldToBlockCoords(hx, hy, hz);
            var hookCell = new BlockPos(bx, by, bz, host.AnchorPos.dimension);
            BlockPos? targetPos = CranePayloadService.FindPickupTarget(world, hookCell);
            if (targetPos == null)
            {
                feedbackCode = CranePayloadService.ErrorNoTarget;
                return false;
            }

            if (!CranePayloadService.TryPickUp(world, sapi, player, targetPos, jibWorldYaw, out CranePayloadData? captured, out feedbackCode)
                || captured == null)
            {
                return false;
            }

            host.State.Payload = captured;
            double pivotWorldY = host.AnchorWorldPos.Y + host.Envelope.JibPivotHeight;
            float minClearPayloadDepth = CraneKinematics.ClampCableDepth(
                (float)(pivotWorldY - (targetPos.InternalY + 0.05 + CraneConfig.GetAssemblyBottomOffset(true))),
                host.Envelope);
            if (host.State.CableDepth > minClearPayloadDepth)
            {
                host.State.CableDepth = minClearPayloadDepth;
            }

            return true;
        }
        else if (host.State.HasLatchedEntity)
        {
            if (world.GetEntityById(host.State.LatchedEntityId) is not EntityHoistCage cage || !cage.Alive)
            {
                host.State.LatchedEntityId = 0;
                feedbackCode = CranePayloadService.ErrorInvalidPayload;
                return false;
            }

            double cageBottomY = CraneKinematics.ComputeLatchedCageBottomY(hy);
            if (CarrierSlotService.FindNearestAttachableSlot(
                world,
                new Vec3d(hx, cageBottomY + 0.5, hz),
                0.95,
                1.45,
                wantEmpty: true,
                requiredCategoryCode: "hoistcage",
                out CarrierSlotTarget stowTarget,
                excludeEntityId: excludeEntityId,
                excludeSlotIndex: excludeSlotIdx))
            {
                if (!TryStowHoistCageIntoSlot(world, player, stowTarget, cage, out feedbackCode))
                {
                    return false;
                }

                host.State.LatchedEntityId = 0;
                sapi.World.PlaySoundAt(SoundLatch, hx, hy, hz, null, true, 12f, 0.9f);
                return true;
            }

            double? supportTopY = CraneCollisionService.FindGroundSurface(
                world,
                hx,
                hz,
                cageBottomY + 0.15,
                cageBottomY - 1.1,
                0.35,
                host.AnchorPos.dimension);
            if (!supportTopY.HasValue)
            {
                feedbackCode = CranePayloadService.ErrorNoSupport;
                return false;
            }

            if (player != null)
            {
                var checkPos = new BlockPos((int)Math.Floor(hx), (int)Math.Floor(supportTopY.Value), (int)Math.Floor(hz), host.AnchorPos.dimension);
                if (!world.Claims.TryAccess(player, checkPos, EnumBlockAccessFlags.BuildOrBreak))
                {
                    feedbackCode = CranePayloadService.ErrorClaim;
                    return false;
                }
            }

            float placedYaw = CraneKinematics.ComputeRotatedPayloadYaw(
                host.State.LatchedEntityOriginalYaw,
                host.State.LatchedEntityPickupJibYaw,
                jibWorldYaw);

            cage.Pos.SetPos(hx, supportTopY.Value, hz);
            cage.Pos.Yaw = placedYaw;
            if (cage.MountedBy != null)
            {
                cage.MountedBy.Pos.SetPos(hx, supportTopY.Value + 0.14, hz);
            }

            cage.DetachFromCrane();
            host.State.LatchedEntityId = 0;
            sapi.World.PlaySoundAt(SoundLatch, hx, hy, hz, null, true, 12f, 0.9f);
            return true;
        }
        else
        {
            CranePayloadData payload = host.State.Payload!;
            Block? payloadBlock = world.GetBlock(new AssetLocation(payload.BlockCode));
            if (payloadBlock == null || payloadBlock.Id == 0)
            {
                feedbackCode = CranePayloadService.ErrorInvalidPayload;
                return false;
            }

            double payloadCenterY = CraneKinematics.ComputeCarriedPayloadCenterY(hy);
            string? payloadCategory = CargoRegistry.GetCategoryCodeForPayload(world, payload);
            if (!string.IsNullOrEmpty(payloadCategory)
                && CarrierSlotService.FindNearestAttachableSlot(
                    world,
                    new Vec3d(hx, payloadCenterY, hz),
                    0.95,
                    1.45,
                    wantEmpty: true,
                    requiredCategoryCode: payloadCategory,
                    out CarrierSlotTarget placeSlotTarget,
                    excludeEntityId: excludeEntityId,
                    excludeSlotIndex: excludeSlotIdx))
            {
                // Flush suspended transitions right before stowing
                CargoPerishService.TickSuspendedPayloadAmbient(world, new Vec3d(hx, payloadCenterY, hz), payload);

                if (!TryStorePayloadIntoSlot(world, player, placeSlotTarget, payload, out feedbackCode))
                {
                    return false;
                }

                host.State.Payload = null;
                sapi.World.PlaySoundAt(SoundLatch, hx, hy, hz, null, true, 12f, 0.9f);
                return true;
            }

            var (px, py, pz) = CraneKinematics.WorldToBlockCoords(hx, payloadCenterY, hz);
            var payloadCell = new BlockPos(px, py, pz, host.AnchorPos.dimension);
            BlockPos placePos = CranePayloadService.ResolvePlacementTarget(world, payloadCell, payloadBlock);

            // Flush suspended transitions right before placing on voxel grid
            CargoPerishService.TickSuspendedPayloadAmbient(world, new Vec3d(placePos.X + 0.5, placePos.InternalY + 0.5, placePos.Z + 0.5), payload);

            if (!CranePayloadService.TryPlace(world, sapi, player, placePos, payload, jibWorldYaw, out feedbackCode))
            {
                return false;
            }

            host.State.Payload = null;
            return true;
        }
    }

    public static bool TryDollyTransfer(
        EntityHandCart cart,
        IServerPlayer? player,
        bool isLoad,
        bool hasBlockTarget,
        BlockPos? blockPos,
        long targetEntityId,
        out string? errorCode)
    {
        errorCode = null;
        if (cart?.World is not IServerWorldAccessor || cart.Api is not ICoreServerAPI sapi) return false;
        IWorldAccessor world = cart.World;

        EntityBehaviorAttachable? attachable = cart.GetAttachableBehavior();
        WearableSlotConfig[]? configs = CarrierSlotService.GetWearableSlotConfigs(cart);
        if (attachable == null || configs == null || attachable.Inventory.Count == 0)
        {
            errorCode = CranePayloadService.ErrorInvalidPayload;
            return false;
        }

        if (!CarrierSlotService.TryGetSlotWorldPosition(cart, configs[0].AttachmentPointCode, out Vec3d slotCenter, out Vec3d slotBase))
        {
            slotCenter = cart.Pos.XYZ.AddCopy(0, 1.15, 0);
            slotBase = cart.Pos.XYZ.AddCopy(0, 0.65, 0);
        }

        var slotTarget = new CarrierSlotTarget(
            cart,
            attachable,
            0,
            configs[0].Code ?? "Cargo Bed",
            configs[0].AttachmentPointCode,
            slotCenter,
            slotBase,
            attachable.Inventory[0],
            configs[0]);

        if (isLoad)
        {
            if (!slotTarget.Slot.Empty)
            {
                errorCode = CranePayloadService.ErrorObstructed;
                return false;
            }

            if (targetEntityId != 0)
            {
                if (world.GetEntityById(targetEntityId) is not EntityHoistCage cage || !cage.Alive)
                {
                    errorCode = CranePayloadService.ErrorNoTarget;
                    return false;
                }

                if (!CargoRegistry.CanHandCartLoadEntity(cage))
                {
                    errorCode = ErrorHoistOnly;
                    return false;
                }

                if (cage.IsAttachedToCrane)
                {
                    errorCode = "hoist-error-attached-break";
                    return false;
                }

                if (!HandCartPhysics.IsWithinDollyLoadRange(
                    cart.Pos.X, cart.Pos.InternalY, cart.Pos.Z,
                    cage.Pos.X, cage.Pos.InternalY, cage.Pos.Z,
                    HandCartPhysics.ServerRangeGrace))
                {
                    errorCode = "handcart-error-toofar";
                    return false;
                }

                if (!TryStowHoistCageIntoSlot(world, player, slotTarget, cage, out errorCode))
                {
                    return false;
                }

                world.PlaySoundAt(SoundLatch, cart, null, true, 12f, 0.85f);
                return true;
            }

            if (!hasBlockTarget || blockPos == null)
            {
                errorCode = CranePayloadService.ErrorNoTarget;
                return false;
            }

            if (!HandCartPhysics.IsWithinDollyLoadRange(
                cart.Pos.X, cart.Pos.InternalY, cart.Pos.Z,
                blockPos.X + 0.5, blockPos.InternalY + 0.5, blockPos.Z + 0.5,
                HandCartPhysics.ServerRangeGrace))
            {
                errorCode = "handcart-error-toofar";
                return false;
            }

            // Pre-mutation validation: verify block, claims, adapter, tier, and slot compatibility BEFORE mutating world!
            Block block = world.BlockAccessor.GetBlock(blockPos);
            BlockEntity? be = world.BlockAccessor.GetBlockEntity(blockPos);
            if (!CranePayloadService.IsSupportedContainer(block, be, out errorCode))
            {
                return false;
            }

            if (!CargoRegistry.CanHandCartLoadBlock(world, block, be))
            {
                errorCode = ErrorHoistOnly;
                return false;
            }

            if (player != null && !world.Claims.TryAccess(player, blockPos, EnumBlockAccessFlags.BuildOrBreak))
            {
                errorCode = CranePayloadService.ErrorClaim;
                return false;
            }

            if (!CarrierSlotService.CanPlayerModifyCarrier(world, player, slotTarget, out errorCode))
            {
                return false;
            }

            ICargoAdapter adapter = CargoRegistry.FindBlockAdapter(block, be)!;
            string? previewCategory = IAttachableToEntity.FromCollectible(block)?.GetCategoryCode(new ItemStack(block))
                ?? adapter.DescribeBlock(world, block, be).CategoryCode;
            if (string.IsNullOrEmpty(previewCategory) || !slotTarget.SlotConfig.CanHold(previewCategory))
            {
                errorCode = CarrierSlotService.ErrorSlotIncompatible;
                return false;
            }

            if (!CranePayloadService.TryPickUp(world, sapi, player, blockPos, cart.Pos.Yaw, out CranePayloadData? captured, out errorCode)
                || captured == null)
            {
                return false;
            }

            if (!TryStorePayloadIntoSlot(world, player, slotTarget, captured, out errorCode))
            {
                CranePayloadService.TryPlace(world, sapi, null, blockPos, captured, cart.Pos.Yaw, out _);
                return false;
            }

            world.PlaySoundAt(SoundLatch, cart, null, true, 12f, 0.85f);
            return true;
        }
        else
        {
            if (slotTarget.Slot.Empty || slotTarget.Slot.Itemstack == null)
            {
                errorCode = CranePayloadService.ErrorNoTarget;
                return false;
            }

            if (!hasBlockTarget || blockPos == null)
            {
                errorCode = CranePayloadService.ErrorNoSupport;
                return false;
            }

            if (!HandCartPhysics.IsWithinDollyUnloadRange(
                cart.Pos.X, cart.Pos.InternalY, cart.Pos.Z,
                blockPos.X + 0.5, blockPos.InternalY + 0.5, blockPos.Z + 0.5,
                HandCartPhysics.ServerRangeGrace))
            {
                errorCode = "handcart-error-toofar";
                return false;
            }

            if (slotTarget.Slot.Itemstack.Collectible is ItemHoistCage)
            {
                if (player != null && !world.Claims.TryAccess(player, blockPos, EnumBlockAccessFlags.BuildOrBreak))
                {
                    errorCode = CranePayloadService.ErrorClaim;
                    return false;
                }

                if (!EntityHandCart.CanUnloadAtBlockPos(world, blockPos, requiresTwoBlocksHigh: true))
                {
                    errorCode = CranePayloadService.ErrorNoSupport;
                    return false;
                }

                Vec3d spawnPos = new(blockPos.X + 0.5, blockPos.InternalY, blockPos.Z + 0.5);
                if (!TryExtractHoistCageFromSlot(world, player, slotTarget, spawnPos, cart.Pos.Yaw, out _, out errorCode))
                {
                    return false;
                }

                world.PlaySoundAt(SoundLatch, spawnPos.X, spawnPos.Y, spawnPos.Z, null, true, 12f, 0.85f);
                return true;
            }

            // Pre-mutation validation for placement before extracting from slot
            Block? targetBlock = slotTarget.Slot.Itemstack.Block;
            if (targetBlock == null || CargoRegistry.FindStackAdapter(slotTarget.Slot.Itemstack) == null)
            {
                errorCode = CranePayloadService.ErrorUnsupported;
                return false;
            }

            if (!CranePayloadService.CanPlaceAt(world, player, blockPos, targetBlock, out errorCode))
            {
                return false;
            }

            // Flush hand cart ambient perish before unloading to world (prevents cellar exploit)
            CargoPerishService.TickHandCartCargoAmbient(cart);

            if (!TryExtractPayloadFromSlot(world, player, slotTarget, cart.Pos.Yaw, out CranePayloadData? payload, out errorCode)
                || payload == null)
            {
                return false;
            }

            if (!CranePayloadService.TryPlace(world, sapi, player, blockPos, payload, cart.Pos.Yaw, out errorCode))
            {
                TryStorePayloadIntoSlot(world, null, slotTarget, payload, out _);
                return false;
            }

            world.PlaySoundAt(SoundLatch, blockPos, 0, null, true, 12f, 0.85f);
            return true;
        }
    }

    public static bool TryStorePayloadIntoSlot(
        IWorldAccessor world,
        IServerPlayer? player,
        CarrierSlotTarget target,
        CranePayloadData payload,
        out string? errorCode)
    {
        errorCode = null;
        if (!target.Slot.Empty)
        {
            errorCode = CranePayloadService.ErrorObstructed;
            return false;
        }

        if (!CarrierSlotService.CanPlayerModifyCarrier(world, player, target, out errorCode))
        {
            return false;
        }

        string? category = CargoRegistry.GetCategoryCodeForPayload(world, payload);
        if (string.IsNullOrEmpty(category) || !target.SlotConfig.CanHold(category))
        {
            errorCode = CarrierSlotService.ErrorSlotIncompatible;
            return false;
        }

        Block? block = world.GetBlock(new AssetLocation(payload.BlockCode));
        ICargoAdapter? adapter = CargoRegistry.FindBlockAdapter(block, null);
        ItemStack? stack = adapter?.ConvertPayloadToStowedStack(world, payload);
        if (stack == null)
        {
            errorCode = CranePayloadService.ErrorInvalidPayload;
            return false;
        }

        target.Slot.Itemstack = stack;
        target.Slot.MarkDirty();
        CarrierSlotService.SaveCarrierInventory(target);
        return true;
    }

    public static bool TryExtractPayloadFromSlot(
        IWorldAccessor world,
        IServerPlayer? player,
        CarrierSlotTarget target,
        float pickupJibYaw,
        out CranePayloadData? payload,
        out string? errorCode)
    {
        payload = null;
        errorCode = null;

        if (target.Slot.Empty || target.Slot.Itemstack == null)
        {
            errorCode = CranePayloadService.ErrorNoTarget;
            return false;
        }

        if (CargoRegistry.IsFixture(target.Slot.Itemstack))
        {
            errorCode = CranePayloadService.ErrorUnsupported;
            return false;
        }

        if (!CarrierSlotService.CanPlayerModifyCarrier(world, player, target, out errorCode))
        {
            return false;
        }

        ItemStack stack = target.Slot.Itemstack;
        ICargoAdapter? adapter = CargoRegistry.FindStackAdapter(stack);
        if (adapter == null)
        {
            errorCode = CranePayloadService.ErrorUnsupported;
            return false;
        }

        if (stack.Block is BlockBarrel)
        {
            CargoFixBridge.CloseBarrelSessions(world, target.Carrier, target.SlotIndex);
            CargoFixBridge.TickBarrelSlot(world, target.Carrier, target.SlotIndex, target.Slot, saveVehicle: false);
            stack = target.Slot.Itemstack;
        }

        CarrierSlotService.CloseOpenAttachedContainerGuis(world, target);

        payload = adapter.ConvertStowedStackToPayload(world, stack, pickupJibYaw);
        if (payload == null)
        {
            errorCode = CranePayloadService.ErrorInvalidPayload;
            return false;
        }

        target.Slot.Itemstack = null;
        target.Slot.MarkDirty();
        CarrierSlotService.SaveCarrierInventory(target);
        return true;
    }

    public static bool TryStowHoistCageIntoSlot(
        IWorldAccessor world,
        IServerPlayer? player,
        CarrierSlotTarget target,
        EntityHoistCage cage,
        out string? errorCode)
    {
        errorCode = null;
        if (!target.Slot.Empty)
        {
            errorCode = CranePayloadService.ErrorObstructed;
            return false;
        }

        if (!CarrierSlotService.CanPlayerModifyCarrier(world, player, target, out errorCode))
        {
            return false;
        }

        if (!target.SlotConfig.CanHold("hoistcage"))
        {
            errorCode = CarrierSlotService.ErrorSlotIncompatible;
            return false;
        }

        if (cage.MountedBy != null)
        {
            errorCode = CarrierSlotService.ErrorStowOccupied;
            return false;
        }

        Item? item = world.GetItem(cage.Code);
        if (item == null)
        {
            errorCode = CranePayloadService.ErrorInvalidPayload;
            return false;
        }

        var stack = new ItemStack(item);
        if (cage.IsDivingBell)
        {
            cage.AirState.ToTreeAttributes(stack.Attributes);
        }

        target.Slot.Itemstack = stack;
        target.Slot.MarkDirty();
        CarrierSlotService.SaveCarrierInventory(target);

        cage.DetachFromCrane();
        cage.Die(EnumDespawnReason.Removed);
        return true;
    }

    public static bool TryExtractHoistCageFromSlot(
        IWorldAccessor world,
        IServerPlayer? player,
        CarrierSlotTarget target,
        Vec3d spawnPos,
        float spawnYaw,
        out EntityHoistCage? spawnedCage,
        out string? errorCode)
    {
        spawnedCage = null;
        errorCode = null;

        if (target.Slot.Empty || target.Slot.Itemstack?.Collectible is not ItemHoistCage hoistItem)
        {
            errorCode = CranePayloadService.ErrorNoTarget;
            return false;
        }

        if (!CarrierSlotService.CanPlayerModifyCarrier(world, player, target, out errorCode))
        {
            return false;
        }

        EntityProperties? type = world.GetEntityType(hoistItem.Code);
        if (type == null || world.ClassRegistry.CreateEntity(type) is not EntityHoistCage cage)
        {
            errorCode = CranePayloadService.ErrorInvalidPayload;
            return false;
        }

        ITreeAttribute? savedAttrs = target.Slot.Itemstack.Attributes?.Clone();

        cage.Pos.SetPos(spawnPos.X, spawnPos.Y, spawnPos.Z);
        cage.Pos.Yaw = CraneKinematics.NormalizeYaw(spawnYaw);
        cage.PositionBeforeFalling.Set(spawnPos.X, spawnPos.Y, spawnPos.Z);
        cage.Attributes.SetString("origin", "playerplaced");

        target.Slot.Itemstack = null;
        target.Slot.MarkDirty();
        CarrierSlotService.SaveCarrierInventory(target);

        world.SpawnEntity(cage);
        if (cage.IsDivingBell && savedAttrs != null)
        {
            cage.RestoreAirState(savedAttrs);
        }

        spawnedCage = cage;
        return true;
    }

    public static void EjectSuspendedPayload(IWorldAccessor world, Vec3d pos, CranePayloadData payload)
    {
        if (world == null || payload == null) return;
        Block? block = world.GetBlock(new AssetLocation(payload.BlockCode));
        ICargoAdapter? adapter = CargoRegistry.FindBlockAdapter(block, null);
        if (adapter != null)
        {
            adapter.EjectSuspended(world, pos, payload);
        }
        else
        {
            CargoRegistry.EjectStandardBlockPayload(world, pos, payload);
        }
    }

    public static void EjectAllCarrierCargo(IWorldAccessor world, Entity carrier)
    {
        if (world?.Side != EnumAppSide.Server || carrier == null) return;
        EntityBehaviorAttachable? attachable = carrier.GetBehavior<EntityBehaviorAttachable>();
        if (attachable == null) return;

        for (int i = 0; i < attachable.Inventory.Count; i++)
        {
            ItemSlot slot = attachable.Inventory[i];
            if (slot.Empty || slot.Itemstack == null) continue;

            if (slot.Itemstack.Collectible is ItemHoistCage)
            {
                EjectStowedHoistCageAsEntity(world, slot, carrier);
            }
            else if (slot.Itemstack.Block is BlockBarrel)
            {
                CargoFixBridge.CloseBarrelSessions(world, carrier, i);
                CargoFixBridge.EjectStowedBarrelOnDeath(world, slot, carrier);
            }
            else if (slot.Itemstack.Collectible is ItemSailboatDavit davitItem)
            {
                EjectStowedDavitFixture(world, slot, carrier, davitItem);
            }
            else
            {
                var heldBag = slot.Itemstack.Collectible.GetCollectibleBehavior(typeof(CollectibleBehaviorHeldBag), true) as CollectibleBehaviorHeldBag;
                if (heldBag != null)
                {
                    ItemStack[]? contents = heldBag.GetContents(slot.Itemstack, world);
                    if (contents != null)
                    {
                        for (int ci = 0; ci < contents.Length; ci++)
                        {
                            if (contents[ci] != null && contents[ci].StackSize > 0)
                            {
                                world.SpawnItemEntity(contents[ci].Clone(), carrier.Pos.XYZ);
                            }
                        }
                    }
                    heldBag.Clear(slot.Itemstack);
                }

                ItemStack ejected = slot.Itemstack.Clone();
                Mechanica.EmbeddedCargoFix.StowedCargoRotationService.ClearSlotRotation(ejected);
                Mechanica.EmbeddedCargoFix.StowedContainerDetachSanitizer.TryStripEmptyBackpack(ejected, out _);
                world.SpawnItemEntity(ejected, carrier.Pos.XYZ);
                slot.Itemstack = null;
                slot.MarkDirty();
            }
        }
    }

    public static void EjectStowedHoistCageAsEntity(IWorldAccessor world, ItemSlot slot, Entity carrier)
    {
        if (world?.Side != EnumAppSide.Server || slot?.Empty != false || slot.Itemstack?.Collectible is not ItemHoistCage hoistItem)
        {
            return;
        }

        EntityProperties? type = world.GetEntityType(hoistItem.Code);
        if (type != null && world.ClassRegistry.CreateEntity(type) is EntityHoistCage cage)
        {
            ITreeAttribute? savedAttrs = slot.Itemstack.Attributes?.Clone();
            cage.Pos.SetPos(carrier.Pos.X, carrier.Pos.InternalY + 0.2, carrier.Pos.Z);
            cage.Pos.Yaw = CraneKinematics.NormalizeYaw(carrier.Pos.Yaw);
            cage.PositionBeforeFalling.Set(cage.Pos.X, cage.Pos.InternalY, cage.Pos.Z);
            cage.Attributes.SetString("origin", "playerplaced");

            slot.Itemstack = null;
            slot.MarkDirty();

            world.SpawnEntity(cage);
            if (cage.IsDivingBell && savedAttrs != null)
            {
                cage.RestoreAirState(savedAttrs);
            }
        }
    }

    public static void EjectStowedDavitFixture(IWorldAccessor world, ItemSlot slot, Entity carrier, ItemSailboatDavit davitItem)
    {
        if (world?.Side != EnumAppSide.Server || slot?.Empty != false) return;

        if (davitItem.Stage == 0)
        {
            world.SpawnItemEntity(slot.Itemstack.Clone(), carrier.Pos.XYZ);
        }
        else
        {
            string? metalCode = slot.Itemstack.Attributes?.GetString("mechanicaMetalPlate");
            foreach (var (code, isBlock, qty) in ConstructionRules.GetSailboatDavitLossyDrops(davitItem.Stage, metalCode))
            {
                CollectibleObject? coll = isBlock ? world.GetBlock(new AssetLocation(code)) : world.GetItem(new AssetLocation(code));
                if (coll != null)
                {
                    world.SpawnItemEntity(new ItemStack(coll, qty), carrier.Pos.XYZ);
                }
            }
        }

        slot.Itemstack = null;
        slot.MarkDirty();
    }

    private static void SyncLatchedEntity(ICraneHost host, EntityHoistCage cage)
    {
        if (!host.TryGetHookWorldPos(out double hx, out double hy, out double hz)) return;
        float worldYaw = CraneKinematics.NormalizeYaw(host.BaseWorldYaw + host.State.Yaw);
        float cageYaw = CraneKinematics.ComputeRotatedPayloadYaw(
            host.State.LatchedEntityOriginalYaw,
            host.State.LatchedEntityPickupJibYaw,
            worldYaw);

        cage.SyncFromCraneServer(hx, hy, hz, cageYaw);
    }

    private static EntityHoistCage? FindNearbyUnlatchedCage(IWorldAccessor world, double hx, double hy, double hz)
    {
        var searchCenter = new Vec3d(hx, hy - 1.1, hz);
        Entity[] candidates = world.GetEntitiesAround(
            searchCenter,
            1.4f,
            1.9f,
            e => e is EntityHoistCage c && c.Alive && !c.IsAttachedToCrane);

        EntityHoistCage? best = null;
        double bestDistSq = double.MaxValue;
        for (int i = 0; i < candidates.Length; i++)
        {
            if (candidates[i] is not EntityHoistCage cage) continue;

            double dx = cage.Pos.X - hx;
            double dy = (cage.Pos.InternalY + CraneConfig.HoistCageHeightBlocks) - hy;
            double dz = cage.Pos.Z - hz;
            double distSq = dx * dx + dy * dy + dz * dz;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = cage;
            }
        }

        return best;
    }
}
