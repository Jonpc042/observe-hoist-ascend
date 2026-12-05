using System;
using System.Collections.Generic;
using GalacticStoryCore.Core;
using GalacticStoryCore.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace GalacticStoryCore.Blocks;

/// <summary>
/// Portable A-frame Timber Launch Rail with a thin open V-trough and side Aiming Lever.
/// Placing snaps to 12-way rotation and mounts the operator for immediate +/-45 deg mouse aiming;
/// Shift locks aim and dismounts, RMB on the aiming lever remounts with any item in hand,
/// RMB on the main rail loads/unloads rockets or lights with a Torch (~1s) or Firestarter.
/// </summary>
public sealed class BlockLaunchRail : Block, IIgnitable
{
    private const int MainRailSelectionIndex = 0;
    private const int AimingLeverSelectionIndex = 1;

    private static readonly SimpleParticleProperties IgniteSparks = new(
        1, 2,
        ColorUtil.ToRgba(255, 255, 195, 45),
        new Vec3d(), new Vec3d(),
        new Vec3f(-0.7f, 0.6f, -0.7f),
        new Vec3f(0.7f, 1.8f, 0.7f),
        0.03f,
        0.55f,
        0.08f, 0.16f,
        EnumParticleModel.Quad
    )
    {
        VertexFlags = 255
    };

    public override Cuboidf[] GetSelectionBoxes(IBlockAccessor blockAccessor, BlockPos pos)
    {
        if (blockAccessor.GetBlockEntity(pos) is BlockEntityLaunchRail be)
        {
            return be.GetSelectionBoxes();
        }

        return base.GetSelectionBoxes(blockAccessor, pos);
    }

    public override bool DoPlaceBlock(
        IWorldAccessor world,
        IPlayer byPlayer,
        BlockSelection blockSel,
        ItemStack byItemStack)
    {
        bool placed = base.DoPlaceBlock(world, byPlayer, blockSel, byItemStack);
        if (!placed || byPlayer?.Entity == null) return placed;

        if (world.BlockAccessor.GetBlockEntity(blockSel.Position) is BlockEntityLaunchRail be)
        {
            Vec3f look = byPlayer.Entity.Pos.GetViewVector();
            be.BaseYawDegrees = RocketBallistics.SnapPlacementYawDegrees(look.X, look.Z);
            be.YawDegrees = be.BaseYawDegrees;
            be.PitchDegrees = RocketConfig.DefaultPitchDegrees;
            be.MarkDirty(true);

            if (world.Side == EnumAppSide.Server && byPlayer.Entity.MountedOn == null && be.CanMount(byPlayer.Entity))
            {
                byPlayer.Entity.TryMount(be);
            }
        }

        return true;
    }

    public override bool OnBlockInteractStart(
        IWorldAccessor world,
        IPlayer byPlayer,
        BlockSelection blockSel)
    {
        if (byPlayer?.Entity == null || blockSel?.Position == null)
        {
            return base.OnBlockInteractStart(world, byPlayer, blockSel);
        }

        if (world.BlockAccessor.GetBlockEntity(blockSel.Position) is not BlockEntityLaunchRail be)
        {
            return base.OnBlockInteractStart(world, byPlayer, blockSel);
        }

        if (be.IsFuseLit)
        {
            return true;
        }

        // Dedicated Aiming Lever (box 1): mount from any held item without hand collisions
        if (blockSel.SelectionBoxIndex == AimingLeverSelectionIndex)
        {
            if (world.Side == EnumAppSide.Server && byPlayer.Entity.MountedOn == null && be.CanMount(byPlayer.Entity))
            {
                byPlayer.Entity.TryMount(be);
            }
            return true;
        }

        ItemSlot? activeSlot = byPlayer.InventoryManager?.ActiveHotbarSlot;
        ItemStack? heldStack = activeSlot?.Itemstack;

        // 1. Load Black-Powder Rocket if held
        if (heldStack?.Collectible is ItemBlackPowderRocket)
        {
            if (world.Side == EnumAppSide.Server)
            {
                be.TryLoadRocket(byPlayer, activeSlot);
            }
            return true;
        }

        // 2. Lit Torch lights fuse smoothly over 1.0s via OnBlockInteractStep
        if (be.HasRocket && IsLitTorch(heldStack))
        {
            world.PlaySoundAt(new AssetLocation("sounds/torch-ignite"), byPlayer.Entity, byPlayer, false, 16);
            return true;
        }

        // 3. Firestarter / other igniters fall back to IIgnitable workflow
        if (be.HasRocket && CanIgniteWithStack(heldStack))
        {
            return false;
        }

        // 4. Empty hand unloads unlit mounted rocket
        if (be.HasRocket && heldStack == null)
        {
            if (world.Side == EnumAppSide.Server)
            {
                be.TryUnloadRocket(byPlayer);
            }
            return true;
        }

        // 5. Empty rail fallback: RMB mounts the aiming controls
        if (!be.HasRocket)
        {
            if (world.Side == EnumAppSide.Server && byPlayer.Entity.MountedOn == null && be.CanMount(byPlayer.Entity))
            {
                byPlayer.Entity.TryMount(be);
            }
            return true;
        }

        return true;
    }

    public override bool OnBlockInteractStep(
        float secondsUsed,
        IWorldAccessor world,
        IPlayer byPlayer,
        BlockSelection blockSel)
    {
        if (byPlayer?.Entity == null || blockSel?.Position == null)
        {
            return false;
        }

        if (blockSel.SelectionBoxIndex != MainRailSelectionIndex)
        {
            return false;
        }

        if (world.BlockAccessor.GetBlockEntity(blockSel.Position) is not BlockEntityLaunchRail be
            || !be.HasRocket
            || be.IsFuseLit)
        {
            return false;
        }

        ItemStack? heldStack = byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack;
        if (!IsLitTorch(heldStack))
        {
            return false;
        }

        if (world.Side == EnumAppSide.Client)
        {
            Vec3d railOrigin = be.GetRailOrigin();
            Vec3d dir = RocketBallistics.ComputeLaunchDirection(be.YawDegrees, be.PitchDegrees);
            Vec3d fusePos = railOrigin + dir * 0.05;
            IgniteSparks.MinPos.Set(fusePos.X - 0.06, fusePos.Y - 0.06, fusePos.Z - 0.06);
            IgniteSparks.AddPos.Set(0.12, 0.12, 0.12);
            world.SpawnParticles(IgniteSparks, byPlayer);
        }

        if (secondsUsed < RocketConfig.TorchIgniteSeconds)
        {
            return true;
        }

        if (world.Side == EnumAppSide.Server)
        {
            be.TryIgnite(byPlayer);
        }

        return false;
    }

    EnumIgniteState IIgnitable.OnTryIgniteStack(
        EntityAgent byEntity,
        BlockPos pos,
        ItemSlot slot,
        float secondsIgniting)
    {
        return EnumIgniteState.NotIgnitable;
    }

    public EnumIgniteState OnTryIgniteBlock(EntityAgent byEntity, BlockPos pos, float secondsIgniting)
    {
        if (byEntity.World.BlockAccessor.GetBlockEntity(pos) is not BlockEntityLaunchRail be
            || !be.HasRocket
            || be.IsFuseLit)
        {
            return EnumIgniteState.NotIgnitablePreventDefault;
        }

        return secondsIgniting > 0.5f ? EnumIgniteState.IgniteNow : EnumIgniteState.Ignitable;
    }

    public void OnTryIgniteBlockOver(
        EntityAgent byEntity,
        BlockPos pos,
        float secondsIgniting,
        ref EnumHandling handling)
    {
        if (secondsIgniting < 0.45f) return;

        handling = EnumHandling.PreventDefault;

        IPlayer? byPlayer = byEntity is EntityPlayer ep ? byEntity.World.PlayerByUid(ep.PlayerUID) : null;
        if (byEntity.World.BlockAccessor.GetBlockEntity(pos) is BlockEntityLaunchRail be)
        {
            be.TryIgnite(byPlayer);
        }
    }

    public override ItemStack[] GetDrops(
        IWorldAccessor world,
        BlockPos pos,
        IPlayer byPlayer,
        float dropQuantityMultiplier = 1f)
    {
        var drops = new List<ItemStack>(base.GetDrops(world, pos, byPlayer, dropQuantityMultiplier) ?? Array.Empty<ItemStack>());

        if (world.BlockAccessor.GetBlockEntity(pos) is BlockEntityLaunchRail be
            && be.HasRocket
            && !be.IsFuseLit)
        {
            Item? rocketItem = world.GetItem(new AssetLocation(ModConstants.BlackPowderRocketItemCode));
            if (rocketItem != null)
            {
                drops.Add(new ItemStack(rocketItem, 1));
            }
        }

        return drops.ToArray();
    }

    public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer forPlayer)
    {
        if (world.BlockAccessor.GetBlockEntity(pos) is not BlockEntityLaunchRail be)
        {
            return base.GetPlacedBlockInfo(world, pos, forPlayer);
        }

        string status;
        if (be.IsFuseLit)
        {
            status = Lang.Get(ModConstants.ModId + ":launchrail-status-lit", Math.Max(0f, be.FuseRemainingSec));
        }
        else if (be.HasRocket)
        {
            status = Lang.Get(ModConstants.ModId + ":launchrail-status-loaded");
        }
        else
        {
            status = Lang.Get(ModConstants.ModId + ":launchrail-status-empty");
        }

        return string.Join(
            "\n",
            Lang.Get(ModConstants.ModId + ":launchrail-info-aim", be.PitchDegrees, be.YawDegrees),
            status,
            Lang.Get(ModConstants.ModId + ":launchrail-info-controls"));
    }

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(
        IWorldAccessor world,
        BlockSelection selection,
        IPlayer forPlayer)
    {
        if (selection?.SelectionBoxIndex == AimingLeverSelectionIndex)
        {
            return ObjectCacheUtil.GetOrCreate(api, ModConstants.ModId + ":launchrail-lever-help", () => new[]
            {
                new WorldInteraction
                {
                    ActionLangCode = ModConstants.ModId + ":blockhelp-launchrail-lever",
                    MouseButton = EnumMouseButton.Right
                }
            });
        }

        return ObjectCacheUtil.GetOrCreate(api, ModConstants.ModId + ":launchrail-help", () =>
        {
            Item? rocketItem = api.World.GetItem(new AssetLocation(ModConstants.BlackPowderRocketItemCode));
            List<ItemStack> igniters = BlockBehaviorCanIgnite.CanIgniteStacks(api, false);

            var list = new List<WorldInteraction>
            {
                new WorldInteraction
                {
                    ActionLangCode = ModConstants.ModId + ":blockhelp-launchrail-aim",
                    MouseButton = EnumMouseButton.Right
                },
                new WorldInteraction
                {
                    ActionLangCode = ModConstants.ModId + ":blockhelp-launchrail-unload",
                    MouseButton = EnumMouseButton.Right,
                    RequireFreeHand = true
                }
            };

            if (rocketItem != null)
            {
                list.Add(new WorldInteraction
                {
                    ActionLangCode = ModConstants.ModId + ":blockhelp-launchrail-load",
                    MouseButton = EnumMouseButton.Right,
                    Itemstacks = new[] { new ItemStack(rocketItem) }
                });
            }

            if (igniters.Count > 0)
            {
                list.Add(new WorldInteraction
                {
                    ActionLangCode = ModConstants.ModId + ":blockhelp-launchrail-ignite",
                    MouseButton = EnumMouseButton.Right,
                    Itemstacks = igniters.ToArray()
                });
            }

            return list.ToArray();
        });
    }

    public static bool IsLitTorch(ItemStack? stack)
    {
        return stack?.Collectible is BlockTorch
            && stack.Collectible.HasBehavior<BlockBehaviorCanIgnite>();
    }

    private static bool CanIgniteWithStack(ItemStack? stack)
    {
        if (stack?.Collectible == null) return false;
        if (IsLitTorch(stack)) return true;

        foreach (CollectibleBehavior bh in stack.Collectible.CollectibleBehaviors)
        {
            if (bh is BlockBehaviorCanIgnite || bh.GetType().Name.Contains("Ignit", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        string code = stack.Collectible.Code?.Path ?? string.Empty;
        return code.Contains("firestarter", StringComparison.OrdinalIgnoreCase);
    }
}
