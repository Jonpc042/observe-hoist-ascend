using System.Text;
using GalacticStoryCore.Client;
using GalacticStoryCore.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Util;

namespace GalacticStoryCore.Items;

/// <summary>
/// Handheld Tier 1 Brass Spyglass providing fixed 4.5x optical zoom while holding Right-Click.
/// </summary>
public sealed class ItemBrassSpyglass : Item
{
    public override void OnHeldInteractStart(
        ItemSlot slot,
        EntityAgent byEntity,
        BlockSelection blockSel,
        EntitySelection entitySel,
        bool firstEvent,
        ref EnumHandHandling handling)
    {
        int countBefore = slot.StackSize;
        base.OnHeldInteractStart(slot, byEntity, blockSel, entitySel, firstEvent, ref handling);
        if (handling != EnumHandHandling.NotHandled || slot.Empty || slot.StackSize < countBefore)
        {
            handling = EnumHandHandling.PreventDefault;
            if (api.Side == EnumAppSide.Client && IsLocalClientEntity(byEntity))
            {
                SpyglassZoomController.Instance?.SetAiming(false);
            }
            return;
        }

        handling = EnumHandHandling.PreventDefault;
        if (api.Side == EnumAppSide.Client && IsLocalClientEntity(byEntity))
        {
            SpyglassZoomController.Instance?.SetAiming(true);
        }
    }

    public override bool OnHeldInteractStep(
        float secondsUsed,
        ItemSlot slot,
        EntityAgent byEntity,
        BlockSelection blockSel,
        EntitySelection entitySel)
    {
        if (slot.Empty || slot.Itemstack?.Collectible != this)
        {
            if (api.Side == EnumAppSide.Client && IsLocalClientEntity(byEntity))
            {
                SpyglassZoomController.Instance?.SetAiming(false);
            }
            return false;
        }

        if (api.Side == EnumAppSide.Client && IsLocalClientEntity(byEntity))
        {
            return SpyglassZoomController.Instance?.IsAiming == true;
        }

        return true;
    }

    public override void OnHeldInteractStop(
        float secondsUsed,
        ItemSlot slot,
        EntityAgent byEntity,
        BlockSelection blockSel,
        EntitySelection entitySel)
    {
        base.OnHeldInteractStop(secondsUsed, slot, byEntity, blockSel, entitySel);
        if (api.Side == EnumAppSide.Client && IsLocalClientEntity(byEntity))
        {
            SpyglassZoomController.Instance?.SetAiming(false);
        }
    }

    public override bool OnHeldInteractCancel(
        float secondsUsed,
        ItemSlot slot,
        EntityAgent byEntity,
        BlockSelection blockSel,
        EntitySelection entitySel,
        EnumItemUseCancelReason cancelReason)
    {
        base.OnHeldInteractCancel(secondsUsed, slot, byEntity, blockSel, entitySel, cancelReason);
        if (api.Side == EnumAppSide.Client && IsLocalClientEntity(byEntity))
        {
            SpyglassZoomController.Instance?.SetAiming(false);
        }

        return true;
    }

    public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
    {
        base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
        dsc.AppendLine(Lang.Get(ModConstants.ModId + ":spyglass-heldinfo", SpyglassMath.FixedMagnification));
    }

    public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot)
    {
        WorldInteraction[] zoomHelp = ObjectCacheUtil.GetOrCreate(api, ModConstants.ModId + ":spyglass-help", () => new[]
        {
            new WorldInteraction
            {
                ActionLangCode = ModConstants.ModId + ":heldhelp-spyglass-zoom",
                MouseButton = EnumMouseButton.Right
            }
        });

        return zoomHelp.Append(base.GetHeldInteractionHelp(inSlot));
    }

    private bool IsLocalClientEntity(EntityAgent entity)
    {
        return api is ICoreClientAPI capi && capi.World?.Player?.Entity == entity;
    }
}
