using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace Mechanica.Items;

/// <summary>
/// Starter kit item that deploys an in-world construction site for a Timber Crane,
/// Diving Bell, Basic Elevator Cage, or Hand Cart.
/// </summary>
public class ItemConstructionStarter : Item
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
        if (entitySel != null) return;

        IWorldAccessor world = byEntity.World;
        string? playerUid = (byEntity as EntityPlayer)?.PlayerUID;
        IPlayer? player = playerUid != null ? world.PlayerByUid(playerUid) : null;

        BlockPos targetPos = blockSel.DidOffset ? blockSel.Position.Copy() : blockSel.Position.AddCopy(blockSel.Face);
        if (player != null && !world.Claims.TryAccess(player, targetPos, EnumBlockAccessFlags.BuildOrBreak))
        {
            return;
        }

        string kind = Variant.TryGetValue("type", out string? v) ? v : string.Empty;

        if (kind == "cranefoundation")
        {
            if (world.BlockAccessor.GetBlockEntity(blockSel.Position) is Blocks.BlockEntityTimberCraneSite) return;
            if (!CanPlaceCraneSite(world, targetPos, player))
            {
                return;
            }

            if (world.Side == EnumAppSide.Server)
            {
                BlockFacing facing = BlockFacing.HorizontalFromYaw(byEntity.Pos.Yaw);
                Block? siteBlock = world.GetBlock(new AssetLocation(ModConstants.ModId, $"timbercranesite-{facing.Code}"));
                if (siteBlock == null || siteBlock.Id == 0) return;

                if (player?.WorldData?.CurrentGameMode != EnumGameMode.Creative)
                {
                    slot.TakeOut(1);
                    slot.MarkDirty();
                }

                world.BlockAccessor.SetBlock(siteBlock.Id, targetPos);
                world.BlockAccessor.TriggerNeighbourBlockUpdate(targetPos);
                world.PlaySoundAt(new AssetLocation("game:sounds/player/build"), targetPos, 0, null, true, 16f);
            }

            handHandling = EnumHandHandling.PreventDefaultAction;
            return;
        }

        string? entityCode = kind switch
        {
            "bellframe" => ModConstants.ConstructionDivingBellCode,
            "elevatorframe" => ModConstants.ConstructionElevatorCode,
            "handcartaxle" => ModConstants.ConstructionCartCode,
            _ => null
        };

        if (string.IsNullOrEmpty(entityCode)) return;

        EntityProperties? type = world.GetEntityType(new AssetLocation(entityCode));
        if (type == null)
        {
            world.Logger.Error("[{0}] ItemConstructionStarter: Entity '{1}' not found.", ModConstants.ModId, entityCode);
            return;
        }

        if (world.Side == EnumAppSide.Server)
        {
            if (player?.WorldData?.CurrentGameMode != EnumGameMode.Creative)
            {
                slot.TakeOut(1);
                slot.MarkDirty();
            }

            Entity? entity = world.ClassRegistry.CreateEntity(type);
            if (entity == null) return;

            entity.Pos.SetPos(targetPos.X + 0.5, targetPos.InternalY, targetPos.Z + 0.5);
            entity.Pos.Yaw = byEntity.Pos.Yaw;
            entity.PositionBeforeFalling.Set(entity.Pos.X, entity.Pos.Y, entity.Pos.Z);
            entity.Attributes.SetString("origin", "playerplaced");

            world.SpawnEntity(entity);
            world.PlaySoundAt(new AssetLocation("game:sounds/player/build"), entity, null, true, 16f);
        }

        handHandling = EnumHandHandling.PreventDefaultAction;
    }

    private static bool CanPlaceCraneSite(IWorldAccessor world, BlockPos basePos, IPlayer? player)
    {
        IBlockAccessor ba = world.BlockAccessor;
        if (!ba.IsValidPos(basePos) || basePos.InternalY <= 0) return false;

        Block below = ba.GetBlock(basePos.DownCopy());
        if (!below.SideSolid[BlockFacing.UP.Index])
        {
            if (world.Api is ICoreClientAPI capi)
            {
                capi.TriggerIngameError(null, "crane-nosupport", Lang.Get(ModConstants.ModId + ":crane-error-nosupport"));
            }
            return false;
        }

        for (int dy = 0; dy < 4; dy++)
        {
            BlockPos check = basePos.UpCopy(dy);
            if (!ba.IsValidPos(check)) return false;
            Block existing = ba.GetBlock(check);
            if (existing.Id != 0 && !existing.IsReplacableBy(world.GetBlock(new AssetLocation(ModConstants.TimberCraneBlockCode))))
            {
                if (world.Api is ICoreClientAPI capi)
                {
                    capi.TriggerIngameError(null, "crane-clearance", Lang.Get(ModConstants.ModId + ":cranesite-error-clearance"));
                }
                return false;
            }
        }

        return true;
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
        dsc.AppendLine(Lang.Get(ModConstants.ModId + ":construction-starter-hint"));
    }
}
