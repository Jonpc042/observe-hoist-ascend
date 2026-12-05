using System;
using GalacticStoryCore.Blocks;
using GalacticStoryCore.Core;
using GalacticStoryCore.Entities;
using GalacticStoryCore.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace GalacticStoryCore.Network;

/// <summary>
/// Manages the Protobuf channel synchronizing crane operator controls, hoist cage solo winch controls,
/// and authoritative crane state.
/// </summary>
public sealed class CraneNetworkSystem
{
    private IClientNetworkChannel? clientChannel;
    private IServerNetworkChannel? serverChannel;
    private ICoreClientAPI? capi;
    private ICoreServerAPI? sapi;

    public void InitializeCommon(ICoreAPI api)
    {
        if (api is ICoreClientAPI clientApi)
        {
            capi = clientApi;
            clientChannel = clientApi.Network.RegisterChannel(ModConstants.CraneChannelName)
                .RegisterMessageType<CraneControlPacket>()
                .RegisterMessageType<CraneStatePacket>()
                .RegisterMessageType<HoistCageControlPacket>()
                .RegisterMessageType<LaunchRailAimPacket>()
                .SetMessageHandler<CraneStatePacket>(OnClientReceivedState);
        }
        else if (api is ICoreServerAPI serverApi)
        {
            sapi = serverApi;
            serverChannel = serverApi.Network.RegisterChannel(ModConstants.CraneChannelName)
                .RegisterMessageType<CraneControlPacket>()
                .RegisterMessageType<CraneStatePacket>()
                .RegisterMessageType<HoistCageControlPacket>()
                .RegisterMessageType<LaunchRailAimPacket>()
                .SetMessageHandler<CraneControlPacket>(OnServerReceivedControl)
                .SetMessageHandler<HoistCageControlPacket>(OnServerReceivedHoistControl)
                .SetMessageHandler<LaunchRailAimPacket>(OnServerReceivedLaunchRailAim);
        }
    }

    public void SendControlToServer(CraneControlPacket packet)
    {
        clientChannel?.SendPacket(packet);
    }

    public void SendHoistControlToServer(HoistCageControlPacket packet)
    {
        clientChannel?.SendPacket(packet);
    }

    public void SendLaunchRailAimToServer(LaunchRailAimPacket packet)
    {
        clientChannel?.SendPacket(packet);
    }

    public void BroadcastState(ICraneHost host)
    {
        if (serverChannel == null || sapi == null) return;

        CraneState state = host.State;
        var packet = new CraneStatePacket
        {
            PosX = host.AnchorPos.X,
            PosY = host.AnchorPos.InternalY,
            PosZ = host.AnchorPos.Z,
            Yaw = state.Yaw,
            TrolleyOffset = state.TrolleyOffset,
            CableDepth = state.CableDepth,
            HasPayload = state.HasPayload,
            PayloadBlockCode = state.Payload?.BlockCode,
            PayloadAttributes = state.Payload?.AttributesBytes,
            PayloadOriginalMeshAngle = state.Payload?.OriginalMeshAngle ?? 0f,
            PayloadPickupJibYaw = state.Payload?.PickupJibYaw ?? 0f,
            CounterweightCode = state.CounterweightCode,
            LatchedEntityId = state.LatchedEntityId,
            LatchedEntityOriginalYaw = state.LatchedEntityOriginalYaw,
            LatchedEntityPickupJibYaw = state.LatchedEntityPickupJibYaw
        };

        serverChannel.BroadcastPacket(packet);
    }

    private void OnServerReceivedControl(IServerPlayer fromPlayer, CraneControlPacket packet)
    {
        if (sapi == null || fromPlayer.Entity == null) return;

        if (fromPlayer.Entity.MountedOn is not BlockEntityTimberCrane crane) return;

        var targetPos = new BlockPos(packet.PosX, packet.PosY, packet.PosZ, crane.Pos.dimension);
        if (!crane.Pos.Equals(targetPos) || crane.Passenger != fromPlayer.Entity)
        {
            return;
        }

        crane.ActiveInput.RotateDir = (sbyte)Math.Clamp(packet.RotateDir, -1, 1);
        crane.ActiveInput.TrolleyDir = (sbyte)Math.Clamp(packet.TrolleyDir, -1, 1);
        crane.ActiveInput.CableDir = (sbyte)Math.Clamp(packet.CableDir, -1, 1);

        if (Math.Abs(packet.TrolleyScrollDelta) > 1e-4f)
        {
            float clampedScroll = Math.Clamp(packet.TrolleyScrollDelta, -10f, 10f);
            crane.ApplyTrolleyScrollDelta(clampedScroll);
        }

        if (packet.ToggleLatch)
        {
            if (!crane.TryToggleLatch(fromPlayer, out string? feedbackCode) && !string.IsNullOrEmpty(feedbackCode))
            {
                fromPlayer.SendIngameError(feedbackCode, Lang.Get(ModConstants.ModId + ":" + feedbackCode));
            }
        }
    }

    private void OnServerReceivedHoistControl(IServerPlayer fromPlayer, HoistCageControlPacket packet)
    {
        if (sapi == null || fromPlayer.Entity == null) return;

        if (fromPlayer.Entity.MountedOn is not EntityHoistCage cage) return;
        if (cage.EntityId != packet.EntityId || cage.Passenger != fromPlayer.Entity) return;

        int climbDir = Math.Clamp(packet.ClimbDir, -1, 1);
        if (climbDir != 0)
        {
            if (!cage.IsAttachedToCrane)
            {
                cage.SoloClimbDir = 0;
                fromPlayer.SendIngameError("hoist-not-attached", Lang.Get(ModConstants.ModId + ":hoist-error-notattached"));
                return;
            }

            BlockEntityTimberCrane? crane = cage.GetAttachedCrane();
            if (crane == null)
            {
                cage.DetachFromCrane();
                return;
            }

            if (!crane.State.HasCounterweight)
            {
                cage.SoloClimbDir = 0;
                fromPlayer.SendIngameError("hoist-no-counterweight", Lang.Get(ModConstants.ModId + ":hoist-error-nocounterweight"));
                return;
            }
        }

        cage.SoloClimbDir = (sbyte)climbDir;
    }

    private void OnServerReceivedLaunchRailAim(IServerPlayer fromPlayer, LaunchRailAimPacket packet)
    {
        if (sapi == null || fromPlayer.Entity == null) return;

        int dim = fromPlayer.Entity.Pos.Dimension;
        var pos = new BlockPos(packet.PosX, packet.PosY, packet.PosZ, dim);
        if (sapi.World.BlockAccessor.GetBlockEntity(pos) is not BlockEntityLaunchRail rail)
        {
            return;
        }

        if (rail.IsFuseLit) return;

        bool isMounted = fromPlayer.Entity.MountedOn is BlockEntityLaunchRail mounted && mounted == rail;
        if (!isMounted)
        {
            // Allow the final LockFinal packet arriving just as the client finishes Shift-dismounting.
            if (!packet.LockFinal || fromPlayer.Entity.Pos.SquareDistanceTo(pos.X + 0.5, pos.InternalY + 0.5, pos.Z + 0.5) > 36.0)
            {
                return;
            }
        }

        rail.ApplyAimFromOperator(packet.YawDegrees, packet.PitchDegrees, packet.LockFinal);
    }

    private void OnClientReceivedState(CraneStatePacket packet)
    {
        if (capi?.World?.BlockAccessor == null) return;

        int dim = capi.World.Player?.Entity?.Pos?.Dimension ?? 0;
        var pos = new BlockPos(packet.PosX, packet.PosY, packet.PosZ, dim);
        if (capi.World.BlockAccessor.GetBlockEntity(pos) is not BlockEntityTimberCrane crane)
        {
            return;
        }

        CranePayloadData? payload = null;
        if (packet.HasPayload && !string.IsNullOrEmpty(packet.PayloadBlockCode))
        {
            payload = new CranePayloadData
            {
                BlockCode = packet.PayloadBlockCode!,
                AttributesBytes = packet.PayloadAttributes ?? Array.Empty<byte>(),
                OriginalMeshAngle = packet.PayloadOriginalMeshAngle,
                PickupJibYaw = packet.PayloadPickupJibYaw
            };
        }

        crane.ApplyServerState(
            packet.Yaw,
            packet.TrolleyOffset,
            packet.CableDepth,
            payload,
            packet.CounterweightCode,
            packet.LatchedEntityId,
            packet.LatchedEntityOriginalYaw,
            packet.LatchedEntityPickupJibYaw);
    }
}
