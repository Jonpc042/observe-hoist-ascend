using System;
using Astronautica.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace Astronautica.Network;

/// <summary>
/// Manages the Protobuf channel synchronizing launch rail mouse aiming from operator client to server.
/// </summary>
public sealed class RocketNetworkSystem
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
            clientChannel = clientApi.Network.RegisterChannel(ModConstants.RocketChannelName)
                .RegisterMessageType<LaunchRailAimPacket>();
        }
        else if (api is ICoreServerAPI serverApi)
        {
            sapi = serverApi;
            serverChannel = serverApi.Network.RegisterChannel(ModConstants.RocketChannelName)
                .RegisterMessageType<LaunchRailAimPacket>()
                .SetMessageHandler<LaunchRailAimPacket>(OnServerReceivedLaunchRailAim);
        }
    }

    public void SendLaunchRailAimToServer(LaunchRailAimPacket packet)
    {
        clientChannel?.SendPacket(packet);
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
}
