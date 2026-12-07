using System;
using Mechanica.Cargo;
using Mechanica.Core;
using Mechanica.Entities;
using Mechanica.Network;
using Mechanica.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Mechanica.Client;

/// <summary>
/// Client handler for Hand Cart pulling and dolly loading/unloading:
/// - Occupies both hands while pulling (prevents normal LMB/RMB tool/block interactions)
/// - Halves jump height via physics-stage upward velocity clamp
/// - Detaches immediately on Sneak (Shift)
/// - Renders 3D wireframe target preview and contextual HUD prompts
/// - Drives 1.50s RMB hold while pulling (or Ctrl+RMB beside a parked cart) for dolly load/unload
/// </summary>
public sealed class HandCartInputHandler : IRenderer
{
    private static readonly AssetLocation SoundWoodHeave = new("game:sounds/block/wood-tool");

    private readonly ICoreClientAPI capi;
    private readonly CraneNetworkSystem network;
    private readonly Matrixf scratchMat = new();

    private MeshRef? targetHighlightMesh;
    private bool rightMouseHeld;
    private float dollyHoldSeconds;
    private bool dollyCompletedThisHold;
    private bool playedChargeCue;
    private long parkedUnloadCartId;
    private long tickListenerId;
    private bool disposed;

    private bool hasPreview;
    private Vec3d previewCenter = new();
    private float previewHalfHeight = 0.51f;

    private bool disassembleHeld;
    private long disassembleEntityId;
    private int disassembleTargetStage;
    private float disassembleHoldSeconds;
    private float disassembleLostTargetSeconds;
    private bool disassembleSent;
    private bool playedDisassembleCue;

    public double RenderOrder => 5.0; // Run right after BehaviorPlayerPhysics (0.0)
    public int RenderRange => 24;

    public HandCartInputHandler(ICoreClientAPI capi, CraneNetworkSystem network)
    {
        this.capi = capi;
        this.network = network;
    }

    public void Register()
    {
        capi.Input.InWorldAction += OnInWorldAction;
        capi.Event.RegisterRenderer(this, EnumRenderStage.Before, "Mechanica-handcart-input");
        capi.Event.RegisterRenderer(this, EnumRenderStage.AfterFinalComposition, "Mechanica-handcart-preview");
        tickListenerId = capi.Event.RegisterGameTickListener(OnClientTick, 40);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;

        capi.Input.InWorldAction -= OnInWorldAction;
        capi.Event.UnregisterRenderer(this, EnumRenderStage.Before);
        capi.Event.UnregisterRenderer(this, EnumRenderStage.AfterFinalComposition);
        targetHighlightMesh?.Dispose();
        targetHighlightMesh = null;

        if (tickListenerId != 0)
        {
            capi.Event.UnregisterGameTickListener(tickListenerId);
            tickListenerId = 0;
        }
        HudElementCraneTarget.DollyProgressHudText = null;
    }

    private EntityHandCart? FindPulledCart()
    {
        EntityPlayer? player = capi.World?.Player?.Entity;
        if (player == null || capi.World == null) return null;

        Entity[] nearby = capi.World.GetEntitiesAround(
            player.Pos.XYZ,
            4.5f,
            3.0f,
            e => e is EntityHandCart hc && hc.Alive && hc.PullerEntityId == player.EntityId);

        return nearby.Length > 0 ? nearby[0] as EntityHandCart : null;
    }

    private bool IsAimingParkedUnloadCandidate(out EntityHandCart? parkedCart)
    {
        parkedCart = null;
        EntityPlayer? player = capi.World?.Player?.Entity;
        if (player == null || capi.World == null) return false;
        if (!player.Controls.CtrlKey) return false;
        if (!(capi.World.Player.InventoryManager?.ActiveHotbarSlot?.Empty ?? false)) return false;

        if (capi.World.Player.CurrentEntitySelection?.Entity is EntityHandCart cart
            && cart.Alive
            && !cart.IsBeingPulled
            && EntityHandCart.IsNonPocketableCargo(cart.GetCargoSlot())
            && cart.Pos.XYZ.DistanceTo(player.Pos.XYZ) <= 4.3)
        {
            parkedCart = cart;
            return true;
        }

        return false;
    }

    private bool IsAimingDisassembleCandidate(
        out Entity? target,
        out int targetStage,
        out string partLangKey)
    {
        target = null;
        targetStage = -1;
        partLangKey = string.Empty;

        EntityPlayer? player = capi.World?.Player?.Entity;
        if (player == null || capi.World == null) return false;
        if (!player.Controls.ShiftKey || player.Controls.CtrlKey) return false;
        if (!(capi.World.Player.InventoryManager?.ActiveHotbarSlot?.Empty ?? false)) return false;

        Entity? selEnt = capi.World.Player.CurrentEntitySelection?.Entity;
        if (selEnt == null || !selEnt.Alive) return false;
        if (selEnt.Pos.XYZ.DistanceTo(player.Pos.XYZ) > 4.5) return false;

        if (selEnt is EntityHandCart cart)
        {
            if (cart.IsBeingPulled || !cart.IsCargoEmpty) return false;
            target = cart;
            targetStage = 2;
            partLangKey = ModConstants.ModId + ":handcart-part-handles";
            return true;
        }

        if (selEnt is EntityMechanicaConstruction site && site.IsHandCartConstruction)
        {
            target = site;
            targetStage = site.CurrentStage;
            partLangKey = targetStage >= 1
                ? ModConstants.ModId + ":handcart-part-bed"
                : ModConstants.ModId + ":handcart-part-axle";
            return true;
        }

        return false;
    }

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
    {
        if (capi.IsGamePaused) return;
        EntityPlayer? player = capi.World?.Player?.Entity;
        if (player == null) return;

        if (stage == EnumRenderStage.Before)
        {
            EntityHandCart? cart = FindPulledCart();
            if (cart == null) return;

            if (!player.Controls.IsFlying && !player.Swimming && !player.Controls.IsClimbing)
            {
                player.Pos.Motion.Y = HandCartPhysics.ClampPulledJumpMotionY(player.Pos.Motion.Y);
            }
            return;
        }

        if (stage == EnumRenderStage.AfterFinalComposition)
        {
            if (!hasPreview || capi.HideGuis) return;

            targetHighlightMesh ??= HudElementCraneTarget.CreateHighlightCubeMesh(capi);
            if (targetHighlightMesh == null) return;

            scratchMat
                .Identity()
                .Set(capi.Render.CameraMatrixOrigin)
                .Translate(
                    previewCenter.X - player.CameraPos.X,
                    previewCenter.Y - player.CameraPos.Y,
                    previewCenter.Z - player.CameraPos.Z)
                .Scale(0.51f, previewHalfHeight, 0.51f);

            bool charging = rightMouseHeld && dollyHoldSeconds > 0f && !dollyCompletedThisHold;
            Vec4f color = charging
                ? new Vec4f(0.55f, 0.95f, 0.45f, 0.95f)
                : new Vec4f(0.95f, 0.88f, 0.38f, 0.90f);

            IShaderProgram prog = capi.Shader.GetProgram((int)EnumShaderProgram.Wireframe);
            prog.Use();
            capi.Render.LineWidth = charging ? 2.6f : 2.0f;
            capi.Render.GLEnableDepthTest();
            capi.Render.GLDepthMask(false);
            capi.Render.GlToggleBlend(true);

            prog.Uniform("origin", new Vec3f(0, 0, 0));
            prog.UniformMatrix("projectionMatrix", capi.Render.CurrentProjectionMatrix);
            prog.UniformMatrix("modelViewMatrix", scratchMat.Values);
            prog.Uniform("colorIn", color);

            capi.Render.RenderMesh(targetHighlightMesh);
            prog.Stop();

            capi.Render.LineWidth = 1.6f;
            capi.Render.GLDepthMask(true);
        }
    }

    private void OnInWorldAction(EnumEntityAction action, bool on, ref EnumHandling handled)
    {
        if (!capi.Input.MouseGrabbed || capi.IsGamePaused) return;

        EntityHandCart? cart = FindPulledCart();
        if (cart == null)
        {
            if (action == EnumEntityAction.RightMouseDown || action == EnumEntityAction.InWorldRightMouseDown)
            {
                if (on && IsAimingParkedUnloadCandidate(out EntityHandCart? parked) && parked != null)
                {
                    ResetDisassembleHold();
                    if (!rightMouseHeld)
                    {
                        dollyHoldSeconds = 0f;
                        dollyCompletedThisHold = false;
                        playedChargeCue = false;
                    }
                    parkedUnloadCartId = parked.EntityId;
                    rightMouseHeld = true;
                    handled = EnumHandling.PreventDefault;
                }
                else if (on && IsAimingDisassembleCandidate(out Entity? disTarget, out int stage, out _) && disTarget != null)
                {
                    ResetDollyHold();
                    if (!disassembleHeld || disassembleEntityId != disTarget.EntityId || disassembleTargetStage != stage)
                    {
                        disassembleEntityId = disTarget.EntityId;
                        disassembleTargetStage = stage;
                        disassembleHoldSeconds = 0f;
                        disassembleLostTargetSeconds = 0f;
                        disassembleSent = false;
                        playedDisassembleCue = false;
                    }
                    disassembleHeld = true;
                    handled = EnumHandling.PreventDefault;
                }
                else if (!on && parkedUnloadCartId != 0)
                {
                    long releasedCartId = parkedUnloadCartId;
                    bool shouldTapTakeCrate = !dollyCompletedThisHold
                        && dollyHoldSeconds < 0.30f
                        && capi.World?.GetEntityById(releasedCartId) is EntityHandCart parkedCart
                        && parkedCart.GetCargoSlot()?.Itemstack?.Block is BlockCrate
                        && !CargoFixBridge.IsCrateStackEmpty(capi, parkedCart.GetCargoSlot()?.Itemstack);

                    ResetDollyHold();
                    if (shouldTapTakeCrate)
                    {
                        CargoFixBridge.SendStowedCrateInteract(capi, releasedCartId, 0, put: false, bulk: true);
                        capi.World?.Player?.TriggerFpAnimation(EnumHandInteract.HeldItemInteract);
                    }
                    handled = EnumHandling.PreventDefault;
                }
                else if (!on && disassembleHeld)
                {
                    ResetDisassembleHold();
                    handled = EnumHandling.PreventDefault;
                }
            }
            return;
        }

        if (action == EnumEntityAction.Sneak && on)
        {
            network.SendHandCartPullToServer(new HandCartPullPacket
            {
                CartEntityId = cart.EntityId,
                Detach = true
            });
            ResetDollyHold();
            handled = EnumHandling.PreventDefault;
            return;
        }

        // Cart occupies both hands while pulling: intercept LMB & RMB normal actions.
        if (action == EnumEntityAction.LeftMouseDown
            || action == EnumEntityAction.InWorldLeftMouseDown)
        {
            handled = EnumHandling.PreventDefault;
            return;
        }

        if (action == EnumEntityAction.RightMouseDown
            || action == EnumEntityAction.InWorldRightMouseDown)
        {
            if (on)
            {
                if (!rightMouseHeld)
                {
                    dollyHoldSeconds = 0f;
                    dollyCompletedThisHold = false;
                    playedChargeCue = false;
                }
                parkedUnloadCartId = 0;
                rightMouseHeld = true;
            }
            else
            {
                ResetDollyHold();
            }
            handled = EnumHandling.PreventDefault;
        }
    }

    private void OnClientTick(float dt)
    {
        hasPreview = false;

        if (!capi.Input.MouseGrabbed || capi.IsGamePaused)
        {
            ResetDollyHold();
            ResetDisassembleHold();
            return;
        }

        bool rmbPhysicallyHeld = capi.Input.MouseButton.Right || capi.Input.InWorldMouseButton.Right;
        if (rightMouseHeld && !rmbPhysicallyHeld)
        {
            ResetDollyHold();
        }
        if (disassembleHeld && !rmbPhysicallyHeld)
        {
            ResetDisassembleHold();
        }

        EntityHandCart? pulledCart = FindPulledCart();
        if (pulledCart != null)
        {
            ResetDisassembleHold();
            TickPullingMode(pulledCart, dt);
            return;
        }

        if (IsAimingParkedUnloadCandidate(out EntityHandCart? parkedCart) && parkedCart != null)
        {
            ResetDisassembleHold();
            TickParkedUnloadMode(parkedCart, dt);
            return;
        }

        if (disassembleHeld)
        {
            TickDisassembleMode(dt, rmbPhysicallyHeld);
            return;
        }

        if (parkedUnloadCartId != 0 || rightMouseHeld)
        {
            ResetDollyHold();
        }
        else
        {
            HudElementCraneTarget.DollyProgressHudText = null;
        }
    }

    private void TickPullingMode(EntityHandCart cart, float dt)
    {
        bool validTarget = TryResolvePullingTarget(
            cart,
            out bool isLoad,
            out bool hasBlock,
            out BlockPos? blockPos,
            out long entityId,
            out string targetName,
            out string? rejectReason);

        if (!validTarget)
        {
            dollyHoldSeconds = 0f;
            playedChargeCue = false;

            if (!string.IsNullOrEmpty(rejectReason))
            {
                HudElementCraneTarget.DollyProgressHudText = rejectReason switch
                {
                    "toofar" => Lang.Get(ModConstants.ModId + ":handcart-hud-move-closer", targetName),
                    "nosupport" => Lang.Get(ModConstants.ModId + ":handcart-hud-aim-ground", targetName),
                    _ => null
                };
            }
            else if (!cart.IsCargoEmpty)
            {
                string cargoName = cart.GetCargoSlot()?.Itemstack?.GetName() ?? "cargo";
                HudElementCraneTarget.DollyProgressHudText = Lang.Get(ModConstants.ModId + ":handcart-hud-aim-ground", cargoName);
            }
            else
            {
                HudElementCraneTarget.DollyProgressHudText = null;
            }
            return;
        }

        if (rightMouseHeld && !dollyCompletedThisHold)
        {
            if (!playedChargeCue)
            {
                playedChargeCue = true;
                capi.World?.PlaySoundAt(SoundWoodHeave, cart, capi.World.Player, false, 8f, 0.75f);
            }

            dollyHoldSeconds += dt;
            int pct = Math.Clamp((int)MathF.Round((dollyHoldSeconds / HandCartPhysics.DollyDurationSeconds) * 100f), 0, 100);
            HudElementCraneTarget.DollyProgressHudText = Lang.Get(
                isLoad ? ModConstants.ModId + ":handcart-hud-loading" : ModConstants.ModId + ":handcart-hud-unloading",
                targetName,
                pct);

            if (dollyHoldSeconds >= HandCartPhysics.DollyDurationSeconds)
            {
                dollyCompletedThisHold = true;
                HudElementCraneTarget.DollyProgressHudText = null;
                network.SendHandCartDollyToServer(new HandCartDollyPacket
                {
                    CartEntityId = cart.EntityId,
                    IsLoad = isLoad,
                    HasBlockTarget = hasBlock,
                    TargetX = blockPos?.X ?? 0,
                    TargetY = blockPos?.InternalY ?? 0,
                    TargetZ = blockPos?.Z ?? 0,
                    TargetEntityId = entityId
                });
            }
        }
        else
        {
            HudElementCraneTarget.DollyProgressHudText = Lang.Get(
                isLoad ? ModConstants.ModId + ":handcart-hud-ready-load" : ModConstants.ModId + ":handcart-hud-ready-unload",
                targetName);
        }
    }

    private void TickParkedUnloadMode(EntityHandCart parkedCart, float dt)
    {
        EntityPlayer? player = capi.World?.Player?.Entity;
        if (player == null || capi.World == null) return;

        ItemSlot? cargo = parkedCart.GetCargoSlot();
        string cargoName = cargo?.Itemstack?.GetName() ?? "cargo";
        bool twoBlocksHigh = cargo?.Itemstack?.Collectible is Items.ItemHoistCage;

        BlockPos? adj = EntityHandCart.FindBestAdjacentUnloadPos(capi.World, parkedCart, player.Pos.XYZ, twoBlocksHigh);
        if (adj == null)
        {
            dollyHoldSeconds = 0f;
            playedChargeCue = false;
            HudElementCraneTarget.DollyProgressHudText = Lang.Get(ModConstants.ModId + ":handcart-hud-aim-ground", cargoName);
            return;
        }

        hasPreview = true;
        previewHalfHeight = twoBlocksHigh ? 1.02f : 0.51f;
        previewCenter.Set(adj.X + 0.5, adj.InternalY + (twoBlocksHigh ? 1.0 : 0.5), adj.Z + 0.5);

        if (rightMouseHeld && !dollyCompletedThisHold && parkedUnloadCartId == parkedCart.EntityId)
        {
            dollyHoldSeconds += dt;
            bool isNonEmptyCrate = cargo?.Itemstack?.Block is BlockCrate
                && !CargoFixBridge.IsCrateStackEmpty(capi, cargo.Itemstack);
            if (isNonEmptyCrate && dollyHoldSeconds < 0.30f)
            {
                HudElementCraneTarget.DollyProgressHudText = Lang.Get(ModConstants.ModId + ":handcart-hud-ready-unload-parked", cargoName);
                return;
            }

            if (!playedChargeCue)
            {
                playedChargeCue = true;
                capi.World.PlaySoundAt(SoundWoodHeave, parkedCart, capi.World.Player, false, 8f, 0.75f);
            }

            int pct = Math.Clamp((int)MathF.Round((dollyHoldSeconds / HandCartPhysics.DollyDurationSeconds) * 100f), 0, 100);
            HudElementCraneTarget.DollyProgressHudText = Lang.Get(ModConstants.ModId + ":handcart-hud-unloading", cargoName, pct);

            if (dollyHoldSeconds >= HandCartPhysics.DollyDurationSeconds)
            {
                dollyCompletedThisHold = true;
                HudElementCraneTarget.DollyProgressHudText = null;
                network.SendHandCartDollyToServer(new HandCartDollyPacket
                {
                    CartEntityId = parkedCart.EntityId,
                    IsLoad = false,
                    HasBlockTarget = true,
                    TargetX = adj.X,
                    TargetY = adj.InternalY,
                    TargetZ = adj.Z,
                    TargetEntityId = 0
                });
            }
        }
        else
        {
            HudElementCraneTarget.DollyProgressHudText = Lang.Get(ModConstants.ModId + ":handcart-hud-ready-unload-parked", cargoName);
        }
    }

    private bool TryResolvePullingTarget(
        EntityHandCart cart,
        out bool isLoad,
        out bool hasBlock,
        out BlockPos? blockPos,
        out long targetEntityId,
        out string targetName,
        out string? rejectReason)
    {
        isLoad = cart.IsCargoEmpty;
        hasBlock = false;
        blockPos = null;
        targetEntityId = 0;
        targetName = string.Empty;
        rejectReason = null;

        IClientPlayer? clientPlayer = capi.World?.Player;
        EntityPlayer? player = clientPlayer?.Entity;
        if (capi.World == null || clientPlayer == null || player == null) return false;

        if (isLoad)
        {
            EntitySelection? es = clientPlayer.CurrentEntitySelection;
            if (es?.Entity is EntityHoistCage cage && cage.Alive && !cage.IsAttachedToCrane)
            {
                targetName = cage.GetName();
                if (HandCartPhysics.IsWithinDollyLoadRange(
                    cart.Pos.X, cart.Pos.InternalY, cart.Pos.Z,
                    cage.Pos.X, cage.Pos.InternalY, cage.Pos.Z))
                {
                    targetEntityId = cage.EntityId;
                    hasPreview = true;
                    previewHalfHeight = 1.02f;
                    previewCenter.Set(cage.Pos.X, cage.Pos.InternalY + 1.0, cage.Pos.Z);
                    return true;
                }

                rejectReason = "toofar";
                return false;
            }

            BlockSelection? bs = clientPlayer.CurrentBlockSelection;
            if (bs?.Position != null)
            {
                Block b = capi.World.BlockAccessor.GetBlock(bs.Position);
                BlockEntity? be = capi.World.BlockAccessor.GetBlockEntity(bs.Position);
                if (CranePayloadService.IsSupportedContainer(b, be, out _)
                    && CargoRegistry.CanHandCartLoadBlock(capi.World, b, be))
                {
                    targetName = b.GetPlacedBlockName(capi.World, bs.Position);
                    if (HandCartPhysics.IsWithinDollyLoadRange(
                        cart.Pos.X, cart.Pos.InternalY, cart.Pos.Z,
                        bs.Position.X + 0.5, bs.Position.InternalY + 0.5, bs.Position.Z + 0.5))
                    {
                        hasBlock = true;
                        blockPos = bs.Position.Copy();
                        hasPreview = true;
                        previewHalfHeight = 0.51f;
                        previewCenter.Set(blockPos.X + 0.5, blockPos.InternalY + 0.5, blockPos.Z + 0.5);
                        return true;
                    }

                    rejectReason = "toofar";
                    return false;
                }
            }

            return false;
        }
        else
        {
            ItemSlot? cargo = cart.GetCargoSlot();
            targetName = cargo?.Itemstack?.GetName() ?? "cargo";
            bool twoBlocksHigh = cargo?.Itemstack?.Collectible is Items.ItemHoistCage;

            BlockSelection? bs = clientPlayer.CurrentBlockSelection;
            if (bs?.Position == null)
            {
                // Fallback block-only raycast so looking toward ground near the cart isn't occluded by the cart entity itself.
                BlockSelection? blockOnly = null;
                EntitySelection? dummyEs = null;
                capi.World.RayTraceForSelection(
                    player.Pos.XYZ + player.LocalEyePos,
                    player.Pos.Pitch,
                    player.Pos.Yaw,
                    clientPlayer.WorldData.PickingRange,
                    ref blockOnly,
                    ref dummyEs,
                    null,
                    _ => false);
                bs = blockOnly;
            }

            if (bs?.Position == null)
            {
                return false;
            }

            BlockPos placePos = EntityHandCart.ResolveUnloadBlockPos(capi.World.BlockAccessor, bs);
            if (!HandCartPhysics.IsWithinDollyUnloadRange(
                cart.Pos.X, cart.Pos.InternalY, cart.Pos.Z,
                placePos.X + 0.5, placePos.InternalY + 0.5, placePos.Z + 0.5))
            {
                rejectReason = "toofar";
                return false;
            }

            if (!EntityHandCart.CanUnloadAtBlockPos(capi.World, placePos, twoBlocksHigh))
            {
                rejectReason = "nosupport";
                return false;
            }

            hasBlock = true;
            blockPos = placePos;
            hasPreview = true;
            previewHalfHeight = twoBlocksHigh ? 1.02f : 0.51f;
            previewCenter.Set(placePos.X + 0.5, placePos.InternalY + (twoBlocksHigh ? 1.0 : 0.5), placePos.Z + 0.5);
            return true;
        }
    }

    private void TickDisassembleMode(float dt, bool rmbPhysicallyHeld)
    {
        EntityPlayer? player = capi.World?.Player?.Entity;
        if (player == null
            || !rmbPhysicallyHeld
            || !player.Controls.ShiftKey
            || player.Controls.CtrlKey
            || !(capi.World?.Player?.InventoryManager?.ActiveHotbarSlot?.Empty ?? false))
        {
            ResetDisassembleHold();
            return;
        }

        if (!IsAimingDisassembleCandidate(out Entity? curTarget, out int curStage, out string partLangKey)
            || curTarget == null)
        {
            disassembleLostTargetSeconds += dt;
            if (disassembleLostTargetSeconds > 0.45f)
            {
                ResetDisassembleHold();
            }
            return;
        }

        disassembleLostTargetSeconds = 0f;
        if (curTarget.EntityId != disassembleEntityId || curStage != disassembleTargetStage)
        {
            disassembleEntityId = curTarget.EntityId;
            disassembleTargetStage = curStage;
            disassembleHoldSeconds = 0f;
            disassembleSent = false;
            playedDisassembleCue = false;
        }

        if (disassembleSent) return;

        if (!playedDisassembleCue)
        {
            playedDisassembleCue = true;
            capi.World?.PlaySoundAt(SoundWoodHeave, curTarget, capi.World.Player, false, 8f, 0.85f);
        }

        disassembleHoldSeconds += dt;
        int pct = Math.Clamp((int)MathF.Round((disassembleHoldSeconds / HandCartPhysics.DisassembleStageDurationSeconds) * 100f), 0, 100);
        HudElementCraneTarget.DollyProgressHudText = Lang.Get(
            ModConstants.ModId + ":handcart-hud-disassembling",
            Lang.Get(partLangKey),
            pct);

        if (disassembleHoldSeconds >= HandCartPhysics.DisassembleStageDurationSeconds)
        {
            disassembleSent = true;
            network.SendHandCartDisassembleToServer(new HandCartDisassemblePacket
            {
                EntityId = curTarget.EntityId
            });
        }
    }

    private void ResetDollyHold()
    {
        rightMouseHeld = false;
        dollyHoldSeconds = 0f;
        dollyCompletedThisHold = false;
        playedChargeCue = false;
        parkedUnloadCartId = 0;
        if (!disassembleHeld)
        {
            HudElementCraneTarget.DollyProgressHudText = null;
        }
    }

    private void ResetDisassembleHold()
    {
        disassembleHeld = false;
        disassembleEntityId = 0;
        disassembleTargetStage = -1;
        disassembleHoldSeconds = 0f;
        disassembleLostTargetSeconds = 0f;
        disassembleSent = false;
        playedDisassembleCue = false;
        if (!rightMouseHeld)
        {
            HudElementCraneTarget.DollyProgressHudText = null;
        }
    }
}
