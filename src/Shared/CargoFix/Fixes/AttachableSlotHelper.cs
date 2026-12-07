using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

internal static class AttachableSlotHelper
{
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

    public static bool IsCargoSlot(WearableSlotConfig? cfg)
    {
        if (cfg?.ForCategoryCodes == null) return false;
        for (int i = 0; i < CargoCategoryProbe.Length; i++)
        {
            if (cfg.CanHold(CargoCategoryProbe[i])) return true;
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

    public static void ApplyEntityAndAttachmentTransform(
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
}
