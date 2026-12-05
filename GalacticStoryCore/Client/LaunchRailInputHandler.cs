using System;
using GalacticStoryCore.Blocks;
using GalacticStoryCore.Core;
using GalacticStoryCore.Network;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace GalacticStoryCore.Client;

/// <summary>
/// Handles mounted Launch Rail mouse aiming: snaps camera view to the rail's stored aim on mount,
/// clamps yaw within BaseYaw +/- 45 deg and pitch within 20..85 deg in real time, and sends
/// throttled server updates plus a final lock packet on Shift dismount.
/// </summary>
public sealed class LaunchRailInputHandler : IRenderer, IDisposable
{
    private readonly ICoreClientAPI capi;
    private readonly CraneNetworkSystem network;

    private BlockEntityLaunchRail? lastMountedRail;
    private float lastSentYaw;
    private float lastSentPitch;
    private float sendCooldownSec;
    private bool disposed;

    public double RenderOrder => 0.1;
    public int RenderRange => 10;

    public LaunchRailInputHandler(ICoreClientAPI capi, CraneNetworkSystem network)
    {
        this.capi = capi;
        this.network = network;
    }

    public void Register()
    {
        capi.Input.InWorldAction += OnInWorldAction;
        capi.Event.RegisterRenderer(this, EnumRenderStage.Before, "galacticstorycore-launchrail-input");
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;

        capi.Input.InWorldAction -= OnInWorldAction;
        capi.Event.UnregisterRenderer(this, EnumRenderStage.Before);
        lastMountedRail = null;
    }

    private void OnInWorldAction(EnumEntityAction action, bool on, ref EnumHandling handled)
    {
        if (capi.World?.Player?.Entity?.MountedOn is not BlockEntityLaunchRail) return;
        if (!capi.Input.MouseGrabbed || capi.IsGamePaused) return;

        switch (action)
        {
            case EnumEntityAction.Sneak:
                return;

            case EnumEntityAction.Forward:
            case EnumEntityAction.Backward:
            case EnumEntityAction.Left:
            case EnumEntityAction.Right:
            case EnumEntityAction.Jump:
                handled = EnumHandling.PreventDefault;
                return;
        }
    }

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
    {
        if (disposed || stage != EnumRenderStage.Before) return;

        EntityPlayer? playerEntity = capi.World?.Player?.Entity;
        BlockEntityLaunchRail? rail = playerEntity?.MountedOn as BlockEntityLaunchRail;

        if (rail == null)
        {
            if (lastMountedRail != null)
            {
                SendAimPacket(lastMountedRail, lastMountedRail.YawDegrees, lastMountedRail.PitchDegrees, true);
                lastMountedRail = null;
            }
            return;
        }

        if (lastMountedRail != rail)
        {
            lastMountedRail = rail;
            RocketBallistics.AimDegreesToMouseAngles(rail.YawDegrees, rail.PitchDegrees, out float snapYawRad, out float snapPitchRad);
            capi.Input.MouseYaw = snapYawRad;
            capi.Input.MousePitch = snapPitchRad;
            if (playerEntity != null)
            {
                playerEntity.Pos.Yaw = snapYawRad;
                playerEntity.Pos.Pitch = snapPitchRad;
                playerEntity.Pos.HeadYaw = snapYawRad;
                playerEntity.Pos.HeadPitch = snapPitchRad;
            }

            lastSentYaw = rail.YawDegrees;
            lastSentPitch = rail.PitchDegrees;
            sendCooldownSec = 0f;
            return;
        }

        if (!capi.Input.MouseGrabbed || capi.IsGamePaused)
        {
            return;
        }

        RocketBallistics.MouseAnglesToAimDegrees(
            capi.Input.MouseYaw,
            capi.Input.MousePitch,
            out float rawYawDeg,
            out float rawPitchDeg);

        RocketBallistics.ClampAimToAFrame(
            rawYawDeg,
            rawPitchDeg,
            rail.BaseYawDegrees,
            out float clampedYawDeg,
            out float clampedPitchDeg);

        // Enforce A-frame mechanical arc stops directly on the player camera
        if (Math.Abs(RocketBallistics.ComputeSignedAngleDeltaDegrees(rawYawDeg, clampedYawDeg)) > 0.01f
            || Math.Abs(rawPitchDeg - clampedPitchDeg) > 0.01f)
        {
            RocketBallistics.AimDegreesToMouseAngles(clampedYawDeg, clampedPitchDeg, out float clampYawRad, out float clampPitchRad);
            capi.Input.MouseYaw = clampYawRad;
            capi.Input.MousePitch = clampPitchRad;
        }

        rail.YawDegrees = clampedYawDeg;
        rail.PitchDegrees = clampedPitchDeg;

        sendCooldownSec -= deltaTime;
        bool changedEnough = Math.Abs(RocketBallistics.ComputeSignedAngleDeltaDegrees(lastSentYaw, clampedYawDeg)) >= 0.2f
            || Math.Abs(clampedPitchDeg - lastSentPitch) >= 0.2f;

        if (changedEnough && sendCooldownSec <= 0f)
        {
            SendAimPacket(rail, clampedYawDeg, clampedPitchDeg, false);
            lastSentYaw = clampedYawDeg;
            lastSentPitch = clampedPitchDeg;
            sendCooldownSec = 0.05f;
        }
    }

    private void SendAimPacket(BlockEntityLaunchRail rail, float yawDeg, float pitchDeg, bool lockFinal)
    {
        network.SendLaunchRailAimToServer(new LaunchRailAimPacket
        {
            PosX = rail.Pos.X,
            PosY = rail.Pos.InternalY,
            PosZ = rail.Pos.Z,
            YawDegrees = yawDeg,
            PitchDegrees = pitchDeg,
            LockFinal = lockFinal
        });
    }
}
