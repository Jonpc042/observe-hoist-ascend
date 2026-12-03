using GalacticStoryCore.Blocks;
using GalacticStoryCore.Core;
using GalacticStoryCore.Network;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace GalacticStoryCore.Client;

/// <summary>
/// Reads mounted operator movement/jump from IMountableSeat.Controls (supporting remapped keybinds)
/// and mouse button actions from IInputAPI.InWorldAction, transmitting deltas to the server.
/// </summary>
public sealed class CraneInputHandler
{
    private readonly ICoreClientAPI capi;
    private readonly CraneNetworkSystem network;

    private readonly CraneInputState lastSent = new();
    private BlockEntityTimberCrane? lastMountedCrane;

    private bool leftHeld;
    private bool rightHeld;
    private bool forwardHeld;
    private bool backwardHeld;
    private bool extendHeld;
    private bool retractHeld;
    private bool latchQueued;
    private bool prevJumpDown;
    private long tickListenerId;

    public CraneInputHandler(ICoreClientAPI capi, CraneNetworkSystem network)
    {
        this.capi = capi;
        this.network = network;
    }

    public void Register()
    {
        capi.Input.InWorldAction += OnInWorldAction;
        tickListenerId = capi.Event.RegisterGameTickListener(OnClientTick, 30);
    }

    public void Dispose()
    {
        capi.Input.InWorldAction -= OnInWorldAction;
        if (tickListenerId != 0)
        {
            capi.Event.UnregisterGameTickListener(tickListenerId);
            tickListenerId = 0;
        }
    }

    private void OnInWorldAction(EnumEntityAction action, bool on, ref EnumHandling handled)
    {
        if (capi.World?.Player?.Entity?.MountedOn is not BlockEntityTimberCrane) return;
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

            case EnumEntityAction.LeftMouseDown:
            case EnumEntityAction.InWorldLeftMouseDown:
                extendHeld = on;
                handled = EnumHandling.PreventDefault;
                return;

            case EnumEntityAction.RightMouseDown:
            case EnumEntityAction.InWorldRightMouseDown:
                retractHeld = on;
                handled = EnumHandling.PreventDefault;
                return;

            case EnumEntityAction.Jump:
                if (on && !prevJumpDown)
                {
                    latchQueued = true;
                }
                prevJumpDown = on;
                handled = EnumHandling.PreventDefault;
                return;
        }
    }

    private void OnClientTick(float dt)
    {
        BlockEntityTimberCrane? crane = capi.World?.Player?.Entity?.MountedOn as BlockEntityTimberCrane;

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
            crane.ConsumeClientJumpPress();
            ClearHeldInputs();
            if (lastSent.IsActive)
            {
                SendPacket(crane, new CraneInputState(), false);
                lastSent.Reset();
            }
            return;
        }

        // Guard against missed mouse-up events across focus transitions.
        if (extendHeld && !capi.Input.MouseButton.Left && !capi.Input.InWorldMouseButton.Left)
        {
            extendHeld = false;
        }

        if (retractHeld && !capi.Input.MouseButton.Right && !capi.Input.InWorldMouseButton.Right)
        {
            retractHeld = false;
        }

        // While mounted on an IMountableSeat, movement and jump are routed into seat.Controls.
        EntityControls seatControls = crane.Controls;
        bool left = seatControls.Left || leftHeld;
        bool right = seatControls.Right || rightHeld;
        bool forward = seatControls.Forward || forwardHeld;
        bool backward = seatControls.Backward || backwardHeld;

        if (crane.ConsumeClientJumpPress())
        {
            latchQueued = true;
            prevJumpDown = true;
        }
        else
        {
            bool seatJump = seatControls.Jump;
            if (seatJump && !prevJumpDown && !latchQueued)
            {
                latchQueued = true;
            }
            prevJumpDown = seatJump;
        }

        var current = new CraneInputState
        {
            RotateDir = (sbyte)((left ? 1 : 0) - (right ? 1 : 0)),
            TrolleyDir = (sbyte)((forward ? 1 : 0) - (backward ? 1 : 0)),
            CableDir = (sbyte)((extendHeld ? 1 : 0) - (retractHeld ? 1 : 0))
        };

        if (latchQueued || !current.Equals(lastSent))
        {
            SendPacket(crane, current, latchQueued);
            lastSent.RotateDir = current.RotateDir;
            lastSent.TrolleyDir = current.TrolleyDir;
            lastSent.CableDir = current.CableDir;
            latchQueued = false;
        }
    }

    private void ClearHeldInputs()
    {
        leftHeld = false;
        rightHeld = false;
        forwardHeld = false;
        backwardHeld = false;
        extendHeld = false;
        retractHeld = false;
        latchQueued = false;
        prevJumpDown = false;
    }

    private void SendPacket(BlockEntityTimberCrane crane, CraneInputState input, bool toggleLatch)
    {
        network.SendControlToServer(new CraneControlPacket
        {
            PosX = crane.Pos.X,
            PosY = crane.Pos.InternalY,
            PosZ = crane.Pos.Z,
            RotateDir = input.RotateDir,
            TrolleyDir = input.TrolleyDir,
            CableDir = input.CableDir,
            ToggleLatch = toggleLatch
        });
    }
}
