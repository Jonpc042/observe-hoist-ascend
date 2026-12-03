using System;
using GalacticStoryCore.Blocks;
using GalacticStoryCore.Core;
using GalacticStoryCore.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace GalacticStoryCore.Network;

/// <summary>
/// Manages the Protobuf channel synchronizing crane operator controls and authoritative state.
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
                .SetMessageHandler<CraneStatePacket>(OnClientReceivedState);
        }
        else if (api is ICoreServerAPI serverApi)
        {
            sapi = serverApi;
            serverChannel = serverApi.Network.RegisterChannel(ModConstants.CraneChannelName)
                .RegisterMessageType<CraneControlPacket>()
                .RegisterMessageType<CraneStatePacket>()
                .SetMessageHandler<CraneControlPacket>(OnServerReceivedControl);
        }
    }

    public void SendControlToServer(CraneControlPacket packet)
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
            PayloadPickupJibYaw = state.Payload?.PickupJibYaw ?? 0f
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

        if (packet.ToggleLatch)
        {
            if (!crane.TryToggleLatch(fromPlayer, out string? feedbackCode) && !string.IsNullOrEmpty(feedbackCode))
            {
                fromPlayer.SendIngameError(feedbackCode, Lang.Get(ModConstants.ModId + ":" + feedbackCode));
            }
        }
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

        crane.ApplyServerState(packet.Yaw, packet.TrolleyOffset, packet.CableDepth, payload);
    }
}
