using System;
using Mechanica.Cargo;
using Mechanica.Core;
using Mechanica.Entities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Mechanica.Payload;

public readonly struct CarrierSlotTarget
{
    public Entity Carrier { get; }
    public EntityBehaviorAttachable Attachable { get; }
    public int SlotIndex { get; }
    public string SlotCode { get; }
    public string AttachmentPointCode { get; }
    public Vec3d WorldCenter { get; }
    public Vec3d WorldBase { get; }
    public ItemSlot Slot { get; }
    public WearableSlotConfig SlotConfig { get; }

    public CarrierSlotTarget(
        Entity carrier,
        EntityBehaviorAttachable attachable,
        int slotIndex,
        string slotCode,
        string attachmentPointCode,
        Vec3d worldCenter,
        Vec3d worldBase,
        ItemSlot slot,
        WearableSlotConfig slotConfig)
    {
        Carrier = carrier;
        Attachable = attachable;
        SlotIndex = slotIndex;
        SlotCode = slotCode;
        AttachmentPointCode = attachmentPointCode;
        WorldCenter = worldCenter;
        WorldBase = worldBase;
        Slot = slot;
        SlotConfig = slotConfig;
    }
}

/// <summary>
/// Carrier-agnostic service for resolving Cargo Slots on any Entity carrying EntityBehaviorAttachable,
/// computing slot transforms, and saving slot mutations.
/// </summary>
public static class CarrierSlotService
{
    public const string ErrorStowOccupied = "crane-error-stow-occupied";
    public const string ErrorSlotIncompatible = "crane-error-slot-incompatible";

    private static readonly string[] CargoCategoryProbe = { "chest", "crate", "barrel", "hoistcage" };

    public static bool TryResolveAttachableSlot(
        Entity entity,
        int selectionBoxIndex,
        out int slotIndex,
        out ItemSlot? slot,
        out EntityBehaviorAttachable? attachable)
    {
        slotIndex = -1;
        attachable = entity?.GetBehavior<EntityBehaviorAttachable>();
        slot = null;
        if (entity == null || selectionBoxIndex <= 0 || attachable == null) return false;

        EntityBehaviorSelectionBoxes? selBoxes = entity.GetBehavior<EntityBehaviorSelectionBoxes>();
        int boxIdx = selectionBoxIndex - 1;
        if (selBoxes?.selectionBoxes != null && boxIdx >= 0 && boxIdx < selBoxes.selectionBoxes.Length)
        {
            slotIndex = attachable.GetSlotIndexFromSelectionBoxIndex(boxIdx);
        }
        else if (selBoxes?.selectionBoxes == null || selBoxes.selectionBoxes.Length == 0)
        {
            slotIndex = boxIdx;
        }

        if (slotIndex < 0 || slotIndex >= attachable.Inventory.Count) return false;
        slot = attachable.Inventory[slotIndex];
        return true;
    }

    public static WearableSlotConfig[]? GetWearableSlotConfigs(Entity entity)
    {
        JsonObject[]? behaviors = entity?.SidedProperties?.BehaviorsAsJsonObj;
        if (behaviors == null) return null;

        for (int i = 0; i < behaviors.Length; i++)
        {
            string? code = behaviors[i]["code"].AsString();
            if (code == "rideableaccessories" || code == "attachable")
            {
                return behaviors[i]["wearableSlots"].AsObject<WearableSlotConfig[]>();
            }
        }

        return null;
    }

    public static bool IsCargoSlot(WearableSlotConfig cfg)
    {
        if (cfg?.ForCategoryCodes == null) return false;
        for (int i = 0; i < CargoCategoryProbe.Length; i++)
        {
            if (cfg.CanHold(CargoCategoryProbe[i])) return true;
        }
        return false;
    }

    public static bool TryGetSlotWorldPosition(
        Entity entity,
        string attachmentPointCode,
        out Vec3d worldCenter,
        out Vec3d worldBase)
    {
        worldCenter = entity.Pos.XYZ.Clone();
        worldBase = entity.Pos.XYZ.Clone();
        if (entity == null || string.IsNullOrEmpty(attachmentPointCode)) return false;

        AttachmentPointAndPose? apap = entity.AnimManager?.Animator?.GetAttachmentPointPose(attachmentPointCode);
        if (apap?.AttachPoint != null)
        {
            var mat = new Matrixf();
            mat.RotateY(GameMath.PIHALF + entity.Pos.Yaw);
            float scale = entity.Properties?.Client?.Size ?? 1f;
            mat.Scale(scale, scale, scale);
            mat.Translate(-0.5f, 0f, -0.5f);
            mat.Mul(apap.AnimModelMatrix);

            AttachmentPoint ap = apap.AttachPoint;
            ShapeElement? pe = ap.ParentElement;
            float cx = pe?.To != null && pe.From != null ? (float)(pe.To[0] - pe.From[0]) * 0.5f / 16f : (float)ap.PosX / 16f;
            float cy = pe?.To != null && pe.From != null ? (float)(pe.To[1] - pe.From[1]) * 0.5f / 16f : (float)ap.PosY / 16f;
            float cz = pe?.To != null && pe.From != null ? (float)(pe.To[2] - pe.From[2]) * 0.5f / 16f : (float)ap.PosZ / 16f;

            Vec4f centerLocal = mat.TransformVector(new Vec4f(cx, cy, cz, 1f));
            Vec4f baseLocal = mat.TransformVector(new Vec4f((float)ap.PosX / 16f, (float)ap.PosY / 16f, (float)ap.PosZ / 16f, 1f));

            worldCenter = new Vec3d(entity.Pos.X + centerLocal.X, entity.Pos.InternalY + centerLocal.Y, entity.Pos.Z + centerLocal.Z);
            worldBase = new Vec3d(entity.Pos.X + baseLocal.X, entity.Pos.InternalY + baseLocal.Y, entity.Pos.Z + baseLocal.Z);
            return true;
        }

        // Headless fallback if Animator hasn't run its first tick yet on freshly spawned Carriers.
        if (TryGetFallbackLocalOffset(entity, attachmentPointCode, out Vec3d localOffset))
        {
            float yaw = entity.Pos.Yaw;
            double cos = Math.Cos(yaw);
            double sin = Math.Sin(yaw);
            double wx = localOffset.X * cos + localOffset.Z * sin;
            double wz = -localOffset.X * sin + localOffset.Z * cos;
            worldBase = new Vec3d(entity.Pos.X + wx, entity.Pos.InternalY + localOffset.Y, entity.Pos.Z + wz);
            worldCenter = new Vec3d(worldBase.X, worldBase.Y + 0.5, worldBase.Z);
            return true;
        }

        return false;
    }

    public static bool TryBuildSlotModelMatrix(
        Entity entity,
        EntityPlayer? playerEntity,
        string attachmentPointCode,
        Matrixf outMat)
    {
        if (entity == null || playerEntity == null || string.IsNullOrEmpty(attachmentPointCode)) return false;
        AttachmentPointAndPose? apap = entity.AnimManager?.Animator?.GetAttachmentPointPose(attachmentPointCode);
        if (apap == null) return false;

        outMat.Identity();

        IMountable? mountable = entity.GetInterface<IMountable>();
        IMountableSeat? seat = mountable?.GetSeatOfMountedEntity(playerEntity);
        if (seat != null)
        {
            outMat.Translate(
                -(float)(seat.SeatPosition.X - seat.MountSupplier.Position.X),
                -(float)(seat.SeatPosition.Y - seat.MountSupplier.Position.Y),
                -(float)(seat.SeatPosition.Z - seat.MountSupplier.Position.Z));
        }
        else
        {
            outMat.Translate(
                entity.Pos.X - playerEntity.CameraPos.X,
                entity.Pos.InternalY - playerEntity.CameraPos.Y,
                entity.Pos.Z - playerEntity.CameraPos.Z);
        }

        ApplyEntityAndAttachmentTransform(entity, apap, outMat);
        return true;
    }

    public static bool TryBuildSlotWorldTransform(
        Entity entity,
        string attachmentPointCode,
        Matrixf outMat)
    {
        if (entity == null || string.IsNullOrEmpty(attachmentPointCode)) return false;
        AttachmentPointAndPose? apap = entity.AnimManager?.Animator?.GetAttachmentPointPose(attachmentPointCode);
        if (apap == null) return false;

        outMat.Identity();
        ApplyEntityAndAttachmentTransform(entity, apap, outMat);
        return true;
    }

    private static void ApplyEntityAndAttachmentTransform(
        Entity entity,
        AttachmentPointAndPose apap,
        Matrixf mat)
    {
        mat.RotateY(GameMath.PIHALF + entity.Pos.Yaw);

        if (entity.Properties?.Client?.Renderer is EntityShapeRenderer esr)
        {
            float halfY = entity.SelectionBox != null ? entity.SelectionBox.Y2 * 0.5f : 0f;
            mat.Translate(0f, halfY, 0f);
            mat.RotateX(esr.xangle);
            mat.RotateY(esr.yangle);
            mat.RotateZ(esr.zangle);
            mat.Translate(0f, -halfY, 0f);

            mat.Translate(0f, 0.7f, 0f);
            mat.RotateX(esr.nowSwivelRad);
            mat.Translate(0f, -0.7f, 0f);
        }

        float size = entity.Properties?.Client?.Size ?? 1f;
        mat.Scale(size, size, size);
        mat.Translate(-0.5f, 0f, -0.5f);
        mat.Mul(apap.AnimModelMatrix);
    }

    private static bool TryGetFallbackLocalOffset(Entity entity, string apCode, out Vec3d localOffset)
    {
        if (entity?.Code?.Path == "handcart" && apCode == "CargoAP")
        {
            localOffset = new Vec3d(0, 0.65, 0);
            return true;
        }

        localOffset = apCode switch
        {
            "LStore1AP" => new Vec3d(-0.95, 0.15, 1.0),
            "LStore2AP" => new Vec3d(-0.95, 0.15, 0.0),
            "LStore3AP" => new Vec3d(-0.95, 0.15, -1.0),
            "LStore4AP" => new Vec3d(-0.95, 0.15, -2.0),
            "RStore1AP" => new Vec3d(0.95, 0.15, 1.0),
            "RStore2AP" => new Vec3d(0.95, 0.15, 0.0),
            "RStore3AP" => new Vec3d(0.95, 0.15, -1.0),
            "RStore4AP" => new Vec3d(0.95, 0.15, -2.0),
            _ => Vec3d.Zero
        };
        return apCode.StartsWith("LStore", StringComparison.Ordinal) || apCode.StartsWith("RStore", StringComparison.Ordinal);
    }

    public static bool FindNearestAttachableSlot(
        IWorldAccessor world,
        Vec3d probePos,
        double maxHorizDist,
        double maxVertDist,
        bool? wantEmpty,
        string? requiredCategoryCode,
        out CarrierSlotTarget bestTarget,
        Entity? excludeEntity = null,
        long excludeEntityId = 0,
        int excludeSlotIndex = -1)
    {
        bestTarget = default;
        if (world == null) return false;

        Entity[] nearby = world.GetEntitiesAround(
            probePos,
            (float)(maxHorizDist + 6.0),
            (float)(maxVertDist + 3.0),
            e => e.Alive && e != excludeEntity && e is not EntityPlayer && e.HasBehavior<EntityBehaviorAttachable>());

        double bestScore = double.MaxValue;
        bool found = false;

        for (int ei = 0; ei < nearby.Length; ei++)
        {
            Entity entity = nearby[ei];
            EntityBehaviorAttachable? attachable = entity.GetBehavior<EntityBehaviorAttachable>();
            WearableSlotConfig[]? configs = GetWearableSlotConfigs(entity);
            if (attachable == null || configs == null) continue;

            int count = Math.Min(attachable.Inventory.Count, configs.Length);
            for (int si = 0; si < count; si++)
            {
                if (excludeEntityId != 0 && entity.EntityId == excludeEntityId && si == excludeSlotIndex)
                {
                    continue;
                }

                WearableSlotConfig cfg = configs[si];
                if (!IsCargoSlot(cfg)) continue;

                ItemSlot slot = attachable.Inventory[si];
                if (wantEmpty.HasValue)
                {
                    if (wantEmpty.Value && !slot.Empty) continue;
                    if (!wantEmpty.Value && slot.Empty) continue;
                }

                if (!string.IsNullOrEmpty(requiredCategoryCode) && !cfg.CanHold(requiredCategoryCode))
                {
                    continue;
                }

                // Fixtures and unrecognized stacks are never extractable as Cargo.
                if (!slot.Empty && !CargoRegistry.IsCraneExtractableSlotStack(slot.Itemstack))
                {
                    continue;
                }

                if (!TryGetSlotWorldPosition(entity, cfg.AttachmentPointCode, out Vec3d worldCenter, out Vec3d worldBase))
                {
                    continue;
                }

                double dx = worldCenter.X - probePos.X;
                double dz = worldCenter.Z - probePos.Z;
                double horizDist = Math.Sqrt(dx * dx + dz * dz);
                double vertDist = Math.Abs(worldCenter.Y - probePos.Y);

                if (horizDist > maxHorizDist || vertDist > maxVertDist) continue;

                double score = horizDist + vertDist * 0.5;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestTarget = new CarrierSlotTarget(
                        entity,
                        attachable,
                        si,
                        cfg.Code ?? $"Cargo Slot {si}",
                        cfg.AttachmentPointCode,
                        worldCenter,
                        worldBase,
                        slot,
                        cfg);
                    found = true;
                }
            }
        }

        return found;
    }

    public static bool CanPlayerModifyCarrier(
        IWorldAccessor world,
        IServerPlayer? player,
        CarrierSlotTarget target,
        out string? errorCode)
    {
        errorCode = null;
        if (player == null) return true;

        if (!world.Claims.TryAccess(player, target.Carrier.Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak))
        {
            errorCode = CranePayloadService.ErrorClaim;
            return false;
        }

        var ownable = target.Carrier.GetBehavior<EntityBehaviorOwnable>();
        if (ownable != null && player.Entity != null && !ownable.IsOwner(player.Entity))
        {
            errorCode = CranePayloadService.ErrorClaim;
            return false;
        }

        return true;
    }

    public static void CloseOpenAttachedContainerGuis(IWorldAccessor world, CarrierSlotTarget target)
    {
        ItemStack? stack = target.Slot.Itemstack;
        if (stack?.Collectible == null) return;

        if (stack.Block is BlockBarrel)
        {
            CargoFixBridge.CloseBarrelSessions(world, target.Carrier, target.SlotIndex);
        }

        var heldBag = stack.Collectible.GetCollectibleBehavior(typeof(CollectibleBehaviorHeldBag), true) as CollectibleBehaviorHeldBag;
        if (heldBag == null) return;

        AttachedContainerWorkspace? ws = heldBag.getContainerWorkspace(target.SlotIndex, target.Carrier);
        if (ws == null) return;

        IPlayer[] players = world.AllOnlinePlayers;
        for (int i = 0; i < players.Length; i++)
        {
            IPlayer plr = players[i];
            if (ws.WrapperInv != null && ws.WrapperInv.HasOpened(plr))
            {
                ws.Close(plr);
            }
        }
        ws.OnDespawn(new EntityDespawnData { Reason = EnumDespawnReason.Removed });
    }

    public static void SaveCarrierInventory(CarrierSlotTarget target)
    {
        target.Attachable.storeInv();
        target.Carrier.MarkShapeModified();
        target.Carrier.World?.BlockAccessor.GetChunkAtBlockPos(target.Carrier.Pos.AsBlockPos)?.MarkModified();
    }

    public static string DescribeSlotTarget(IWorldAccessor world, CarrierSlotTarget target)
    {
        string carrierName = target.Carrier?.GetName() ?? "Carrier";
        string slotLabel = target.Attachable.Inventory.Count <= 1 ? string.Empty : $" {target.SlotCode}";

        if (target.Slot.Empty || target.Slot.Itemstack == null)
        {
            return $"{carrierName}{slotLabel} — Empty";
        }

        string itemName = target.Slot.Itemstack.GetName();
        return $"{carrierName}{slotLabel} — {itemName}";
    }
}
