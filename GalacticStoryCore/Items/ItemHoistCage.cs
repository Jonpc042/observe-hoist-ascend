using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Util;

namespace GalacticStoryCore.Items;

/// <summary>
/// Deployable item that places a persistent Mineshaft Elevator Cage or Tier 1 Diving Bell
/// entity into the world, modeled after vanilla ItemBoat.
/// </summary>
public class ItemHoistCage : Item
{
    public override void OnHeldInteractStart(
        ItemSlot slot,
        EntityAgent byEntity,
        BlockSelection blockSel,
        EntitySelection entitySel,
        bool firstEvent,
        ref EnumHandHandling handHandling)
    {
        if (blockSel == null || byEntity?.World == null) return;

        string? playerUid = (byEntity as EntityPlayer)?.PlayerUID;
        IPlayer? player = playerUid != null ? byEntity.World.PlayerByUid(playerUid) : null;

        if (player != null && !byEntity.World.Claims.TryAccess(player, blockSel.Position, EnumBlockAccessFlags.BuildOrBreak))
        {
            return;
        }

        AssetLocation asset = Code;
        EntityProperties? type = byEntity.World.GetEntityType(asset);
        if (type == null)
        {
            byEntity.World.Logger.Error("[{0}] ItemHoistCage: No such entity '{1}' loaded.", ModConstants.ModId, asset);
            if (api is ICoreClientAPI capi)
            {
                capi.TriggerIngameError(this, "nosuchentity", $"No such entity '{asset}' loaded.");
            }
            return;
        }

        if (player == null || player.WorldData.CurrentGameMode != EnumGameMode.Creative)
        {
            slot.TakeOut(1);
            slot.MarkDirty();
        }

        Entity? entity = byEntity.World.ClassRegistry.CreateEntity(type);
        if (entity == null) return;

        entity.Pos.X = blockSel.Position.X + (blockSel.DidOffset ? 0 : blockSel.Face.Normali.X) + 0.5;
        entity.Pos.Y = blockSel.Position.Y + (blockSel.DidOffset ? 0 : blockSel.Face.Normali.Y);
        entity.Pos.Z = blockSel.Position.Z + (blockSel.DidOffset ? 0 : blockSel.Face.Normali.Z) + 0.5;
        entity.Pos.Yaw = byEntity.Pos.Yaw;
        entity.PositionBeforeFalling.Set(entity.Pos.X, entity.Pos.Y, entity.Pos.Z);
        entity.Attributes.SetString("origin", "playerplaced");

        byEntity.World.SpawnEntity(entity);
        handHandling = EnumHandHandling.PreventDefaultAction;
    }

    public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot)
    {
        return new[]
        {
            new WorldInteraction
            {
                ActionLangCode = "heldhelp-place",
                MouseButton = EnumMouseButton.Right
            }
        }.Append(base.GetHeldInteractionHelp(inSlot));
    }

    public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
    {
        base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
        if (Code?.Path?.EndsWith("-divingbell", System.StringComparison.Ordinal) == true)
        {
            dsc.AppendLine(Lang.Get(ModConstants.ModId + ":iteminfo-divingbell-unsealed"));
        }
    }
}
