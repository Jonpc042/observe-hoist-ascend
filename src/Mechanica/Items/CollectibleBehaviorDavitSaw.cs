using System;
using Mechanica.Entities;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace Mechanica.Items;

/// <summary>
/// Intercepts Saw right-click interactions on sailboats carrying a Sailboat Davit Crane so
/// vanilla EntityDeconstructTool cannot accidentally dismantle the entire ship.
/// Aiming at an installed Stage 1/2 Davit runs a timed hold-to-saw disassembly of only the Davit.
/// </summary>
public sealed class CollectibleBehaviorDavitSaw : CollectibleBehavior
{
    public const float SawHoldDurationSeconds = 2.5f;

    public CollectibleBehaviorDavitSaw(CollectibleObject collObj) : base(collObj)
    {
    }

    private static bool TryGetBoatContext(
        EntitySelection? entitySel,
        out EntityBoat? boat,
        out int slotIndex,
        out ItemSailboatDavit? davitItem,
        out ItemSlot? davitSlot,
        out bool boatHasAnyDavit)
    {
        boat = entitySel?.Entity as EntityBoat;
        slotIndex = -1;
        davitItem = null;
        davitSlot = null;
        boatHasAnyDavit = false;
        if (boat == null || entitySel == null) return false;

        EntityBehaviorSailboatDavit.TryResolveDavitSlot(
            boat,
            entitySel,
            out slotIndex,
            out davitItem,
            out davitSlot);

        boatHasAnyDavit = davitItem != null || ItemSailboatDavit.HasExistingDavit(boat);
        return true;
    }

    public override void OnHeldInteractStart(
        ItemSlot slot,
        EntityAgent byEntity,
        BlockSelection blockSel,
        EntitySelection entitySel,
        bool firstEvent,
        ref EnumHandHandling handHandling,
        ref EnumHandling handling)
    {
        if (!TryGetBoatContext(
                entitySel,
                out EntityBoat? boat,
                out int slotIndex,
                out ItemSailboatDavit? davitItem,
                out _,
                out bool boatHasAnyDavit)
            || boat == null
            || !boatHasAnyDavit)
        {
            return;
        }

        handling = EnumHandling.PreventSubsequent;

        if (davitItem == null)
        {
            handHandling = EnumHandHandling.PreventDefault;
            ItemSailboatDavit.EmitSawError(
                boat,
                (byEntity as EntityPlayer)?.Player,
                "davit-boat-has-davit",
                "davit-error-boat-has-davit");
            return;
        }

        if (davitItem.Stage == 0)
        {
            handHandling = EnumHandHandling.NotHandled;
            return;
        }

        handHandling = EnumHandHandling.PreventDefault;
        if (!ItemSailboatDavit.CanLossySawDisassemble(slotIndex, boat, byEntity, emitFeedback: true, out _))
        {
            return;
        }

        byEntity.StartAnimation("saw");
    }

    public override bool OnHeldInteractStep(
        float secondsUsed,
        ItemSlot slot,
        EntityAgent byEntity,
        BlockSelection blockSel,
        EntitySelection entitySel,
        ref EnumHandling handling)
    {
        if (!TryGetBoatContext(
                entitySel,
                out EntityBoat? boat,
                out int slotIndex,
                out ItemSailboatDavit? davitItem,
                out _,
                out bool boatHasAnyDavit)
            || boat == null
            || !boatHasAnyDavit)
        {
            return true;
        }

        handling = EnumHandling.PreventSubsequent;

        if (davitItem == null
            || davitItem.Stage < 1
            || !ItemSailboatDavit.CanLossySawDisassemble(slotIndex, boat, byEntity, emitFeedback: false, out _))
        {
            byEntity.StopAnimation("saw");
            return false;
        }

        if (byEntity.World.Side == EnumAppSide.Server) return true;

        return secondsUsed < SawHoldDurationSeconds;
    }

    public override void OnHeldInteractStop(
        float secondsUsed,
        ItemSlot slot,
        EntityAgent byEntity,
        BlockSelection blockSel,
        EntitySelection entitySel,
        ref EnumHandling handling)
    {
        if (!TryGetBoatContext(
                entitySel,
                out EntityBoat? boat,
                out int slotIndex,
                out ItemSailboatDavit? davitItem,
                out ItemSlot? davitSlot,
                out bool boatHasAnyDavit)
            || boat == null
            || !boatHasAnyDavit)
        {
            return;
        }

        handling = EnumHandling.PreventSubsequent;
        byEntity.StopAnimation("saw");

        if (secondsUsed < SawHoldDurationSeconds) return;

        if (davitItem != null
            && davitItem.Stage >= 1
            && davitSlot != null
            && byEntity.World.Side == EnumAppSide.Server)
        {
            EntityBehaviorRideableAccessories? acc = boat.GetBehavior<EntityBehaviorRideableAccessories>();
            Action? saveAction = acc != null ? acc.storeInv : null;
            ItemSailboatDavit.TryLossySawDisassemble(davitSlot, slotIndex, boat, byEntity, saveAction);
        }
    }

    public override bool OnHeldInteractCancel(
        float secondsUsed,
        ItemSlot slot,
        EntityAgent byEntity,
        BlockSelection blockSel,
        EntitySelection entitySel,
        EnumItemUseCancelReason cancelReason,
        ref EnumHandling handled)
    {
        if (!TryGetBoatContext(
                entitySel,
                out _,
                out _,
                out _,
                out _,
                out bool boatHasAnyDavit)
            || !boatHasAnyDavit)
        {
            return true;
        }

        handled = EnumHandling.PreventSubsequent;
        byEntity.StopAnimation("saw");
        return true;
    }
}
