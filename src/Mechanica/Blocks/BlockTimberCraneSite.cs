using System.Collections.Generic;
using Mechanica.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace Mechanica.Blocks;

/// <summary>
/// Grid-snapped 1x4x1 multi-stage construction site for the Timber Derrick Crane.
/// Pre-validates vertical clearance before placement and replaces itself with BlockTimberCrane upon completion.
/// </summary>
public class BlockTimberCraneSite : Block
{
    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
    {
        if (blockSel?.Position == null || byPlayer?.Entity == null)
        {
            return base.OnBlockInteractStart(world, byPlayer, blockSel);
        }

        if (world.BlockAccessor.GetBlockEntity(blockSel.Position) is BlockEntityTimberCraneSite site)
        {
            if (site.Stage == 0
                && byPlayer.Entity.Controls.Sneak
                && !byPlayer.Entity.Controls.CtrlKey
                && !byPlayer.Entity.Controls.Sprint
                && (byPlayer.InventoryManager?.ActiveHotbarSlot?.Empty ?? true))
            {
                if (world.Side == EnumAppSide.Server)
                {
                    if (!world.Claims.TryAccess(byPlayer, blockSel.Position, EnumBlockAccessFlags.BuildOrBreak))
                    {
                        return true;
                    }

                    if (byPlayer.WorldData?.CurrentGameMode != EnumGameMode.Creative)
                    {
                        Item? starter = world.GetItem(new AssetLocation(ModConstants.ModId + ":constructionstarter-cranefoundation"));
                        if (starter != null)
                        {
                            var stack = new ItemStack(starter);
                            if (byPlayer.InventoryManager == null || !byPlayer.InventoryManager.TryGiveItemstack(stack, true))
                            {
                                world.SpawnItemEntity(stack, blockSel.Position.ToVec3d().Add(0.5, 0.5, 0.5));
                            }
                        }
                    }

                    world.BlockAccessor.SetBlock(0, blockSel.Position);
                    world.BlockAccessor.TriggerNeighbourBlockUpdate(blockSel.Position);
                }
                return true;
            }

            if (world.Side == EnumAppSide.Server)
            {
                site.TryAdvanceStage(byPlayer);
            }
            return true;
        }

        return base.OnBlockInteractStart(world, byPlayer, blockSel);
    }

    public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer byPlayer, float dropQuantityMultiplier = 1)
    {
        if (world.BlockAccessor.GetBlockEntity(pos) is BlockEntityTimberCraneSite site)
        {
            return site.BuildSalvageDrops(world);
        }

        Item? starter = world.GetItem(new AssetLocation(ModConstants.ModId + ":constructionstarter-cranefoundation"));
        return starter != null ? new[] { new ItemStack(starter) } : System.Array.Empty<ItemStack>();
    }

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(
        IWorldAccessor world,
        BlockSelection selection,
        IPlayer forPlayer)
    {
        var list = new List<WorldInteraction>
        {
            new()
            {
                ActionLangCode = ModConstants.ModId + ":blockhelp-cranesite-build",
                MouseButton = EnumMouseButton.Right
            }
        };

        if (selection?.Position != null
            && world.BlockAccessor.GetBlockEntity(selection.Position) is BlockEntityTimberCraneSite site
            && site.Stage == 0)
        {
            list.Add(new WorldInteraction
            {
                ActionLangCode = ModConstants.ModId + ":entityhelp-construction-cancel",
                HotKeyCode = "sneak",
                RequireFreeHand = true,
                MouseButton = EnumMouseButton.Right
            });
        }

        if (forPlayer?.WorldData?.CurrentGameMode == EnumGameMode.Creative)
        {
            list.Add(new WorldInteraction
            {
                ActionLangCode = ModConstants.ModId + ":entityhelp-construction-creative",
                HotKeyCode = "ctrl",
                MouseButton = EnumMouseButton.Right
            });
        }

        return list.ToArray();
    }
}
