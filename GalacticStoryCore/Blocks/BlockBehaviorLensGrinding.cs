using System;
using System.Collections.Generic;
using GalacticStoryCore.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;

namespace GalacticStoryCore.Blocks;

/// <summary>
/// Allows players to shape Clear Quartz or glass into Ground Quartz Lenses at a mechanically powered
/// vanilla Grinding Wheel by holding Shift + Right-Click with the blank in the main hand and sand in the offhand.
/// Leaves vanilla sword sharpening untouched when those items are not held.
/// </summary>
public sealed class BlockBehaviorLensGrinding : BlockBehavior
{
    private const float SoundIntervalSec = 0.35f;
    private float lastSoundSec = -1f;

    private static readonly SimpleParticleProperties GrindDust = new(
        1, 2,
        ColorUtil.ToRgba(190, 235, 240, 248),
        new Vec3d(), new Vec3d(),
        new Vec3f(-0.4f, 0.5f, -0.4f),
        new Vec3f(0.4f, 1.4f, 0.4f),
        0.45f,
        0.35f,
        0.12f, 0.25f,
        EnumParticleModel.Quad
    );

    private static readonly SimpleParticleProperties SandGrindDust = new(
        1, 3,
        ColorUtil.WhiteArgb,
        new Vec3d(), new Vec3d(),
        new Vec3f(-0.45f, 0.35f, -0.45f),
        new Vec3f(0.45f, 1.15f, 0.45f),
        0.55f,
        0.85f,
        0.14f, 0.24f,
        EnumParticleModel.Cube
    );

    public BlockBehaviorLensGrinding(Block block) : base(block)
    {
    }

    public override bool OnBlockInteractStart(
        IWorldAccessor world,
        IPlayer byPlayer,
        BlockSelection blockSel,
        ref EnumHandling handling)
    {
        if (byPlayer?.Entity == null || blockSel?.Position == null)
        {
            return false;
        }

        if (!byPlayer.Entity.Controls.ShiftKey)
        {
            return false;
        }

        ItemSlot? mainHand = byPlayer.InventoryManager?.ActiveHotbarSlot;
        ItemSlot? offHand = byPlayer.Entity.LeftHandItemSlot;
        if (!HasValidGrindInputs(mainHand, offHand))
        {
            return false;
        }

        float wheelSpeed = GetWheelTrueSpeed(world, blockSel.Position);
        if (!LensGrindingLogic.IsWheelSpinning(wheelSpeed))
        {
            if (world.Api is ICoreClientAPI capi)
            {
                capi.TriggerIngameError(
                    this,
                    "wheel-unpowered",
                    Lang.Get(ModConstants.ModId + ":lensgrind-error-unpowered"));
            }

            handling = EnumHandling.PreventDefault;
            return false;
        }

        lastSoundSec = -1f;
        handling = EnumHandling.PreventDefault;
        return true;
    }

    public override bool OnBlockInteractStep(
        float secondsUsed,
        IWorldAccessor world,
        IPlayer byPlayer,
        BlockSelection blockSel,
        ref EnumHandling handling)
    {
        if (byPlayer?.Entity == null || blockSel?.Position == null)
        {
            return false;
        }

        if (!byPlayer.Entity.Controls.ShiftKey)
        {
            return false;
        }

        ItemSlot? mainHand = byPlayer.InventoryManager?.ActiveHotbarSlot;
        ItemSlot? offHand = byPlayer.Entity.LeftHandItemSlot;
        if (!HasValidGrindInputs(mainHand, offHand))
        {
            return false;
        }

        float wheelSpeed = GetWheelTrueSpeed(world, blockSel.Position);
        if (!LensGrindingLogic.IsWheelSpinning(wheelSpeed))
        {
            return false;
        }

        handling = EnumHandling.PreventDefault;
        float requiredSeconds = LensGrindingLogic.ComputeGrindDurationSeconds(wheelSpeed);

        if (world.Side == EnumAppSide.Client)
        {
            SpawnLensGrindParticles(world, blockSel.Position, offHand, byPlayer);

            if (lastSoundSec < 0f || secondsUsed - lastSoundSec >= SoundIntervalSec)
            {
                lastSoundSec = secondsUsed;
                world.PlaySoundAt(
                    new AssetLocation("sounds/effect/metalgrinding"),
                    blockSel.Position.X + 0.5,
                    blockSel.Position.Y + 0.6,
                    blockSel.Position.Z + 0.5,
                    byPlayer,
                    true,
                    12f,
                    0.5f);
            }
        }

        if (secondsUsed < requiredSeconds)
        {
            return true;
        }

        if (world.Side == EnumAppSide.Server)
        {
            TryCompleteLensGrindServer(world, blockSel.Position, mainHand!, offHand!, byPlayer);
        }

        return false;
    }

    public static void SpawnLensGrindParticles(
        IWorldAccessor world,
        BlockPos pos,
        ItemSlot? offHand,
        IPlayer byPlayer)
    {
        GrindDust.MinPos.Set(pos.X + 0.35, pos.Y + 0.65, pos.Z + 0.35);
        GrindDust.AddPos.Set(0.3, 0.15, 0.3);
        world.SpawnParticles(GrindDust, byPlayer);

        ItemStack? sandStack = offHand?.Itemstack;
        if (sandStack?.Block is Block sandBlock)
        {
            SandGrindDust.ColorByBlock = sandBlock;
            SandGrindDust.Color = ColorUtil.WhiteArgb;
        }
        else if (sandStack?.Collectible != null && world.Api is ICoreClientAPI sandCapi)
        {
            SandGrindDust.ColorByBlock = null;
            SandGrindDust.Color = sandStack.Collectible.GetRandomColor(sandCapi, sandStack);
        }
        else
        {
            return;
        }

        SandGrindDust.MinPos.Set(pos.X + 0.35, pos.Y + 0.65, pos.Z + 0.35);
        SandGrindDust.AddPos.Set(0.3, 0.15, 0.3);
        world.SpawnParticles(SandGrindDust, byPlayer);
    }

    public static bool TryCompleteLensGrindServer(
        IWorldAccessor world,
        BlockPos wheelPos,
        ItemSlot mainHand,
        ItemSlot offHand,
        IPlayer? byPlayer,
        float? simulatedWheelSpeed = null)
    {
        if (!HasValidGrindInputs(mainHand, offHand)) return false;

        float wheelSpeed = simulatedWheelSpeed ?? GetWheelTrueSpeed(world, wheelPos);
        if (!LensGrindingLogic.IsWheelSpinning(wheelSpeed)) return false;

        Item? lensItem = world.GetItem(new AssetLocation(ModConstants.QuartzLensCode));
        if (lensItem == null) return false;

        mainHand.TakeOut(1);
        offHand.TakeOut(1);
        mainHand.MarkDirty();
        offHand.MarkDirty();

        var lensStack = new ItemStack(lensItem, 1);
        if (byPlayer?.InventoryManager == null || !byPlayer.InventoryManager.TryGiveItemstack(lensStack, true))
        {
            world.SpawnItemEntity(
                lensStack,
                new Vec3d(wheelPos.X + 0.5, wheelPos.Y + 0.95, wheelPos.Z + 0.5));
        }

        world.PlaySoundAt(
            new AssetLocation("sounds/block/glass"),
            wheelPos.X + 0.5,
            wheelPos.Y + 0.6,
            wheelPos.Z + 0.5,
            null,
            true,
            14f,
            0.7f);
        return true;
    }

    public static bool HasValidGrindInputs(ItemSlot? mainHand, ItemSlot? offHand)
    {
        string? mainCode = mainHand?.Itemstack?.Collectible?.Code?.ToString();
        string? offCode = offHand?.Itemstack?.Collectible?.Code?.ToString();
        return LensGrindingLogic.IsValidLensBlankCode(mainCode)
            && LensGrindingLogic.IsValidAbrasiveCode(offCode);
    }

    public static float GetWheelTrueSpeed(IWorldAccessor world, BlockPos pos)
    {
        BlockEntity? be = world.BlockAccessor.GetBlockEntity(pos);
        BEBehaviorMPConsumer? mp = be?.GetBehavior<BEBehaviorMPConsumer>();
        return mp?.TrueSpeed ?? 0f;
    }

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(
        IWorldAccessor world,
        BlockSelection selection,
        IPlayer forPlayer,
        ref EnumHandling handling)
    {
        return ObjectCacheUtil.GetOrCreate(world.Api, ModConstants.ModId + ":lensgrind-help", () =>
        {
            var blanks = new List<ItemStack>();
            Item? quartz = world.GetItem(new AssetLocation("game:clearquartz"));
            if (quartz != null) blanks.Add(new ItemStack(quartz));
            Block? plainGlass = world.GetBlock(new AssetLocation("game:glass-plain"));
            if (plainGlass != null) blanks.Add(new ItemStack(plainGlass));

            if (blanks.Count == 0) return Array.Empty<WorldInteraction>();

            return new[]
            {
                new WorldInteraction
                {
                    HotKeyCode = "shift",
                    ActionLangCode = ModConstants.ModId + ":blockhelp-grindingwheel-lens",
                    MouseButton = EnumMouseButton.Right,
                    Itemstacks = blanks.ToArray()
                }
            };
        });
    }
}
