using System;
using System.Collections.Generic;
using GalacticStoryCore.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace GalacticStoryCore.Blocks;

/// <summary>
/// Subclasses vanilla BlockGrindingWheel so Clear Quartz / plain glass held in main hand with any sand
/// in the offhand shapes Ground Quartz Lenses on Shift + Right-Click while leaving vanilla sword sharpening untouched.
/// (BlockGrindingWheel skips base.OnBlockInteract*, so a subclass is required in VS 1.22.7.)
/// </summary>
public sealed class BlockLensGrindingWheel : BlockGrindingWheel
{
    private ILoadedSound? activeLensGrindSound;

    public override void OnLoaded(ICoreAPI api)
    {
        base.OnLoaded(api);
        // Ensures Shift + RMB with a block blank (such as plain glass) hits OnBlockInteractStart before OnBlockBuild places it.
        PlacedPriorityInteract = true;
    }

    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
    {
        if (byPlayer?.Entity == null || blockSel?.Position == null)
        {
            return base.OnBlockInteractStart(world, byPlayer, blockSel);
        }

        bool shiftHeld = byPlayer.Entity.Controls.ShiftKey;
        ItemSlot? mainHand = byPlayer.InventoryManager?.ActiveHotbarSlot;
        ItemSlot? offHand = byPlayer.Entity.LeftHandItemSlot;
        bool hasLensInputs = BlockBehaviorLensGrinding.HasValidGrindInputs(mainHand, offHand);

        if (hasLensInputs)
        {
            if (!shiftHeld)
            {
                return false;
            }

            float wheelSpeed = BlockBehaviorLensGrinding.GetWheelTrueSpeed(world, blockSel.Position);
            if (!LensGrindingLogic.IsWheelSpinning(wheelSpeed))
            {
                if (world.Api is ICoreClientAPI unpoweredCapi)
                {
                    unpoweredCapi.TriggerIngameError(
                        this,
                        "wheel-unpowered",
                        Lang.Get(ModConstants.ModId + ":lensgrind-error-unpowered"));
                }

                return true;
            }

            if (world.Api is ICoreClientAPI capi && capi.World?.Player == byPlayer)
            {
                EnsureLensGrindSoundPlaying(capi, blockSel.Position, wheelSpeed);
            }

            return true;
        }

        if (shiftHeld)
        {
            // With PlacedPriorityInteract=true, only delegate Shift+RMB to vanilla BlockGrindingWheel for buffable weapons;
            // otherwise return false so Shift+RMB with axles/blocks still falls through to OnBlockBuild.
            if (mainHand?.Itemstack?.Collectible?.HasBehavior<CollectibleBehaviorBuffable>() == true)
            {
                return base.OnBlockInteractStart(world, byPlayer, blockSel);
            }

            return false;
        }

        return base.OnBlockInteractStart(world, byPlayer, blockSel);
    }

    public override bool OnBlockInteractStep(
        float secondsUsed,
        IWorldAccessor world,
        IPlayer byPlayer,
        BlockSelection blockSel)
    {
        if (byPlayer?.Entity == null || blockSel?.Position == null)
        {
            return base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);
        }

        ItemSlot? mainHand = byPlayer.InventoryManager?.ActiveHotbarSlot;
        ItemSlot? offHand = byPlayer.Entity.LeftHandItemSlot;
        if (!BlockBehaviorLensGrinding.HasValidGrindInputs(mainHand, offHand))
        {
            StopLensGrindSoundIfLocal(world, byPlayer);
            return base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);
        }

        if (!byPlayer.Entity.Controls.ShiftKey)
        {
            StopLensGrindSoundIfLocal(world, byPlayer);
            return false;
        }

        float wheelSpeed = BlockBehaviorLensGrinding.GetWheelTrueSpeed(world, blockSel.Position);
        if (!LensGrindingLogic.IsWheelSpinning(wheelSpeed))
        {
            StopLensGrindSoundIfLocal(world, byPlayer);
            return false;
        }

        float requiredSeconds = LensGrindingLogic.ComputeGrindDurationSeconds(wheelSpeed);

        if (world.Api is ICoreClientAPI capi && capi.World?.Player == byPlayer)
        {
            BlockBehaviorLensGrinding.SpawnLensGrindParticles(world, blockSel.Position, offHand, byPlayer);
            EnsureLensGrindSoundPlaying(capi, blockSel.Position, wheelSpeed);
        }

        if (secondsUsed < requiredSeconds)
        {
            return true;
        }

        StopLensGrindSoundIfLocal(world, byPlayer);

        if (world.Side == EnumAppSide.Server)
        {
            BlockBehaviorLensGrinding.TryCompleteLensGrindServer(world, blockSel.Position, mainHand!, offHand!, byPlayer);
        }

        return false;
    }

    public override void OnBlockInteractStop(float secondsUsed, IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
    {
        StopLensGrindSoundIfLocal(world, byPlayer);
        base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
    }

    public override bool OnBlockInteractCancel(
        float secondsUsed,
        IWorldAccessor world,
        IPlayer byPlayer,
        BlockSelection blockSel,
        EnumItemUseCancelReason cancelReason)
    {
        StopLensGrindSoundIfLocal(world, byPlayer);
        return base.OnBlockInteractCancel(secondsUsed, world, byPlayer, blockSel, cancelReason);
    }

    public override void OnUnloaded(ICoreAPI api)
    {
        if (activeLensGrindSound != null)
        {
            if (activeLensGrindSound.IsPlaying)
            {
                activeLensGrindSound.Stop();
            }
            activeLensGrindSound.Dispose();
            activeLensGrindSound = null;
        }

        base.OnUnloaded(api);
    }

    private void EnsureLensGrindSoundPlaying(ICoreClientAPI capi, BlockPos pos, float wheelSpeed)
    {
        if (activeLensGrindSound == null || activeLensGrindSound.IsDisposed)
        {
            activeLensGrindSound = capi.World.LoadSound(new SoundParams
            {
                Location = new AssetLocation("sounds/effect/metalgrinding.ogg"),
                ShouldLoop = true,
                DisposeOnFinish = false,
                Position = new Vec3f(pos.X + 0.5f, pos.Y + 0.6f, pos.Z + 0.5f),
                RelativePosition = false,
                Range = 12f,
                SoundType = EnumSoundType.Sound,
                Volume = 0.5f
            });
        }

        if (activeLensGrindSound == null) return;

        activeLensGrindSound.SetPosition(pos.X + 0.5f, pos.Y + 0.6f, pos.Z + 0.5f);
        activeLensGrindSound.SetPitch(Math.Clamp(MathF.Abs(wheelSpeed), 0.5f, 1.5f));

        if (!activeLensGrindSound.IsPlaying || activeLensGrindSound.IsFadingOut)
        {
            activeLensGrindSound.Start();
            activeLensGrindSound.FadeIn(0.15f, null);
        }
    }

    private void StopLensGrindSoundIfLocal(IWorldAccessor world, IPlayer? byPlayer)
    {
        if (world.Api is not ICoreClientAPI capi || capi.World?.Player != byPlayer)
        {
            return;
        }

        if (activeLensGrindSound != null && activeLensGrindSound.IsPlaying && !activeLensGrindSound.IsFadingOut)
        {
            activeLensGrindSound.FadeOutAndStop(0.18f);
        }
    }

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(
        IWorldAccessor world,
        BlockSelection selection,
        IPlayer forPlayer)
    {
        WorldInteraction[] baseHelp = base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? Array.Empty<WorldInteraction>();
        WorldInteraction[] lensHelp = ObjectCacheUtil.GetOrCreate(world.Api, ModConstants.ModId + ":lensgrind-wheel-help", () =>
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

        return baseHelp.Append(lensHelp);
    }
}
