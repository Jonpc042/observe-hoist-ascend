using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace Mechanica.Blocks;

/// <summary>
/// Tier 1 Pivoting Timber Derrick Crane controller block (1x4x1 monolithic multiblock).
/// </summary>
public class BlockTimberCrane : Block
{
    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
    {
        if (blockSel?.Position == null || byPlayer?.Entity == null)
        {
            return base.OnBlockInteractStart(world, byPlayer, blockSel);
        }

        if (world.BlockAccessor.GetBlockEntity(blockSel.Position) is BlockEntityTimberCrane beCrane)
        {
            ItemSlot? activeSlot = byPlayer.InventoryManager?.ActiveHotbarSlot;
            if (!byPlayer.Entity.Controls.Sneak && IsBoatAnchor(activeSlot))
            {
                return beCrane.TryAttachCounterweight(byPlayer, activeSlot!);
            }

            if (byPlayer.Entity.Controls.Sneak && !beCrane.AnyMounted() && beCrane.State.HasCounterweight)
            {
                return beCrane.TryRemoveCounterweight(byPlayer);
            }

            if (!byPlayer.Entity.Controls.Sneak && byPlayer.Entity.MountedOn != beCrane && beCrane.CanMount(byPlayer.Entity))
            {
                bool mounted = byPlayer.Entity.TryMount(beCrane);
                if (!mounted && world.Api is ICoreClientAPI capi)
                {
                    capi.TriggerIngameError(this, "crane-occupied", Lang.Get(ModConstants.ModId + ":crane-error-occupied"));
                }
                return true;
            }
        }

        return base.OnBlockInteractStart(world, byPlayer, blockSel);
    }

    public static bool IsBoatAnchor(ItemSlot? slot)
    {
        AssetLocation? code = slot?.Itemstack?.Collectible?.Code;
        return code != null && code.Domain == "game" && code.PathStartsWith("anchor-");
    }

    public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer byPlayer, float dropQuantityMultiplier = 1)
    {
        if (byPlayer?.WorldData?.CurrentGameMode == EnumGameMode.Creative)
        {
            return System.Array.Empty<ItemStack>();
        }

        string? metalCode = null;
        if (world.BlockAccessor.GetBlockEntity(pos) is BlockEntityTimberCrane be)
        {
            metalCode = be.MetalPlateCode;
        }

        var specs = Core.ConstructionRules.GetFinishedTimberCraneDrops(metalCode, null);
        var drops = new System.Collections.Generic.List<ItemStack>(specs.Count);
        foreach (var (code, isBlock, qty) in specs)
        {
            CollectibleObject? coll = isBlock ? world.GetBlock(new AssetLocation(code)) : world.GetItem(new AssetLocation(code));
            if (coll != null)
            {
                drops.Add(new ItemStack(coll, qty));
            }
        }
        return drops.ToArray();
    }

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(
        IWorldAccessor world,
        BlockSelection selection,
        IPlayer forPlayer)
    {
        return new[]
        {
            new WorldInteraction
            {
                ActionLangCode = ModConstants.ModId + ":blockhelp-timbercrane-mount",
                MouseButton = EnumMouseButton.Right
            },
            new WorldInteraction
            {
                ActionLangCode = ModConstants.ModId + ":blockhelp-timbercrane-attachanchor",
                MouseButton = EnumMouseButton.Right
            },
            new WorldInteraction
            {
                ActionLangCode = ModConstants.ModId + ":blockhelp-timbercrane-removeanchor",
                HotKeyCode = "sneak",
                MouseButton = EnumMouseButton.Right
            }
        };
    }
}
