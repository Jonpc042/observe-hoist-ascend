using System;
using Mechanica.Core;
using Mechanica.Entities;
using Mechanica.Network;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace Mechanica.Client;

/// <summary>
/// Reads mounted operator movement from IMountableSeat.Controls (supporting remapped keybinds),
/// Scroll Wheel trolley translation, and Right-Click latch/release on any ICraneHost
/// (Timber Derrick Crane or Sailboat Davit Crane), plus matching W=Down/S=Up solo winch inside EntityHoistCage.
/// </summary>
public sealed class CraneInputHandler
{
    private readonly ICoreClientAPI capi;
    private readonly CraneNetworkSystem network;

    private readonly CraneInputState lastSent = new();
    private ICraneHost? lastMountedCrane;
    private EntityHoistCage? lastMountedCage;
    private sbyte lastSentClimbDir;
    private float pendingTrolleyScroll;

    private bool leftHeld;
    private bool rightHeld;
    private bool forwardHeld;
    private bool backwardHeld;
    private bool latchQueued;
    private bool prevRightMouseDown;
    private long tickListenerId;

    public CraneInputHandler(ICoreClientAPI capi, CraneNetworkSystem network)
    {
        this.capi = capi;
        this.network = network;
    }

    public void Register()
    {
        capi.Input.InWorldAction += OnInWorldAction;
        capi.Event.MouseWheelMove += OnMouseWheelMove;
        tickListenerId = capi.Event.RegisterGameTickListener(OnClientTick, 30);
    }

    public void Dispose()
    {
        capi.Input.InWorldAction -= OnInWorldAction;
        capi.Event.MouseWheelMove -= OnMouseWheelMove;
        if (tickListenerId != 0)
        {
            capi.Event.UnregisterGameTickListener(tickListenerId);
            tickListenerId = 0;
        }
    }

    private ICraneHost? GetMountedCraneHost()
    {
        return CraneNetworkSystem.ResolveMountedCraneHost(capi.World?.Player?.Entity?.MountedOn);
    }

    private void OnMouseWheelMove(MouseWheelEventArgs e)
    {
        if (GetMountedCraneHost() == null) return;
        if (!capi.Input.MouseGrabbed || capi.IsGamePaused) return;

        float delta = Math.Abs(e.deltaPrecise) > 1e-4f ? e.deltaPrecise : e.delta;
        if (Math.Abs(delta) > 1e-4f)
        {
            pendingTrolleyScroll += delta;
            e.SetHandled(true);
        }
    }

    private bool IsAltHeld()
    {
        return capi.Input.KeyboardKeyStateRaw[(int)GlKeys.AltLeft]
            || capi.Input.KeyboardKeyStateRaw[(int)GlKeys.AltRight];
    }

    private void OnInWorldAction(EnumEntityAction action, bool on, ref EnumHandling handled)
    {
        if (GetMountedCraneHost() == null) return;
        if (!capi.Input.MouseGrabbed || capi.IsGamePaused) return;

        switch (action)
        {
            case EnumEntityAction.Sneak:
                // Allow Sneak (Shift) to pass through so the player can dismount cleanly.
                return;

            case EnumEntityAction.Left:
                leftHeld = on;
                handled = EnumHandling.PreventDefault;
                return;

            case EnumEntityAction.Right:
                rightHeld = on;
                handled = EnumHandling.PreventDefault;
                return;

            case EnumEntityAction.Forward:
                forwardHeld = on;
                handled = EnumHandling.PreventDefault;
                return;

            case EnumEntityAction.Backward:
                backwardHeld = on;
                handled = EnumHandling.PreventDefault;
                return;

            case EnumEntityAction.RightMouseDown:
            case EnumEntityAction.InWorldRightMouseDown:
                if (IsAltHeld())
                {
                    prevRightMouseDown = on;
                    return;
                }
                if (on && !prevRightMouseDown)
                {
                    latchQueued = true;
                }
                prevRightMouseDown = on;
                handled = EnumHandling.PreventDefault;
                return;
        }
    }

    private void OnClientTick(float dt)
    {
        IMountableSeat? mountedSeat = capi.World?.Player?.Entity?.MountedOn;
        HandleHoistCageTick(mountedSeat as EntityHoistCage);

        ICraneHost? crane = CraneNetworkSystem.ResolveMountedCraneHost(mountedSeat);

        if (crane == null)
        {
            ClearHeldInputs();
            if (lastMountedCrane != null && lastSent.IsActive)
            {
                SendPacket(lastMountedCrane, new CraneInputState(), false);
            }

            lastMountedCrane = null;
            lastSent.Reset();
            return;
        }

        lastMountedCrane = crane;

        if (!capi.Input.MouseGrabbed || capi.IsGamePaused)
        {
            ClearHeldInputs();
            if (lastSent.IsActive)
            {
                SendPacket(crane, new CraneInputState(), false, 0f);
                lastSent.Reset();
            }
            return;
        }

        if (prevRightMouseDown && !capi.Input.MouseButton.Right && !capi.Input.InWorldMouseButton.Right)
        {
            prevRightMouseDown = false;
        }

        // While mounted on an IMountableSeat, movement is routed into seat.Controls.
        EntityControls seatControls = crane.Controls;
        bool left = seatControls.Left || leftHeld;
        bool right = seatControls.Right || rightHeld;
        bool forward = seatControls.Forward || forwardHeld;
        bool backward = seatControls.Backward || backwardHeld;

        var current = new CraneInputState
        {
            RotateDir = (sbyte)((left ? 1 : 0) - (right ? 1 : 0)),
            TrolleyDir = 0,
            CableDir = (sbyte)((forward ? 1 : 0) - (backward ? 1 : 0))
        };

        float scrollDelta = pendingTrolleyScroll;
        bool hasScroll = Math.Abs(scrollDelta) > 1e-4f;

        if (hasScroll || latchQueued || !current.Equals(lastSent))
        {
            SendPacket(crane, current, latchQueued, scrollDelta);
            lastSent.RotateDir = current.RotateDir;
            lastSent.TrolleyDir = current.TrolleyDir;
            lastSent.CableDir = current.CableDir;
            latchQueued = false;
            pendingTrolleyScroll = 0f;
        }
    }

    private void HandleHoistCageTick(EntityHoistCage? cage)
    {
        if (cage == null)
        {
            if (lastMountedCage != null && lastSentClimbDir != 0)
            {
                SendHoistPacket(lastMountedCage.EntityId, 0);
            }
            lastMountedCage = null;
            lastSentClimbDir = 0;
            return;
        }

        if (lastMountedCage != null && lastMountedCage != cage && lastSentClimbDir != 0)
        {
            SendHoistPacket(lastMountedCage.EntityId, 0);
            lastSentClimbDir = 0;
        }

        lastMountedCage = cage;

        sbyte climbDir = 0;
        if (capi.Input.MouseGrabbed && !capi.IsGamePaused)
        {
            EntityControls seatControls = cage.Controls;
            // Unified with crane: W (Forward) = descend (-1), S (Backward) = recall/ascend (+1)
            climbDir = (sbyte)((seatControls.Backward ? 1 : 0) - (seatControls.Forward ? 1 : 0));
        }

        if (climbDir != lastSentClimbDir)
        {
            SendHoistPacket(cage.EntityId, climbDir);
            lastSentClimbDir = climbDir;
        }
    }

    private void SendHoistPacket(long entityId, sbyte climbDir)
    {
        network.SendHoistControlToServer(new HoistCageControlPacket
        {
            EntityId = entityId,
            ClimbDir = climbDir
        });
    }

    private void ClearHeldInputs()
    {
        leftHeld = false;
        rightHeld = false;
        forwardHeld = false;
        backwardHeld = false;
        latchQueued = false;
        prevRightMouseDown = false;
        pendingTrolleyScroll = 0f;
    }

    private void SendPacket(ICraneHost crane, CraneInputState input, bool toggleLatch, float trolleyScrollDelta = 0f)
    {
        CraneHostId hostId = crane.HostId;
        network.SendControlToServer(new CraneControlPacket
        {
            PosX = crane.AnchorPos.X,
            PosY = crane.AnchorPos.InternalY,
            PosZ = crane.AnchorPos.Z,
            RotateDir = input.RotateDir,
            TrolleyDir = input.TrolleyDir,
            CableDir = input.CableDir,
            ToggleLatch = toggleLatch,
            TrolleyScrollDelta = trolleyScrollDelta,
            HostKind = (byte)hostId.Kind,
            HostEntityId = hostId.EntityId,
            HostSlotIndex = hostId.SlotIndex
        });
    }
}
