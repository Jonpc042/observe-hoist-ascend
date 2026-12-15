using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

internal sealed class CargoFixNetwork
{
    private readonly CargoFixRuntime runtime;
    private IClientNetworkChannel? clientChannel;
    private IServerNetworkChannel? serverChannel;
    private ICoreServerAPI? sapi;

    public CargoFixNetwork(CargoFixRuntime runtime)
    {
        this.runtime = runtime;
    }

    public void InitializeCommon(ICoreAPI api)
    {
        if (api is ICoreClientAPI clientApi)
        {
            clientChannel = clientApi.Network.RegisterChannel(CargoFixConstants.NetworkChannelName)
                .RegisterMessageType<StowedCrateInteractPacket>()
                .RegisterMessageType<StowedBarrelLiquidPacket>()
                .RegisterMessageType<StowedBarrelGuiPacket>()
                .RegisterMessageType<CargoFixConfigSyncPacket>()
                .RegisterMessageType<StowedContainerLidPacket>()
                .SetMessageHandler<StowedBarrelGuiPacket>(OnClientReceivedStowedBarrelGui)
                .SetMessageHandler<CargoFixConfigSyncPacket>(OnClientReceivedConfigSync)
                .SetMessageHandler<StowedContainerLidPacket>(OnClientReceivedStowedContainerLid);
        }
        else if (api is ICoreServerAPI serverApi)
        {
            sapi = serverApi;
            serverChannel = serverApi.Network.RegisterChannel(CargoFixConstants.NetworkChannelName)
                .RegisterMessageType<StowedCrateInteractPacket>()
                .RegisterMessageType<StowedBarrelLiquidPacket>()
                .RegisterMessageType<StowedBarrelGuiPacket>()
                .RegisterMessageType<CargoFixConfigSyncPacket>()
                .RegisterMessageType<StowedContainerLidPacket>()
                .SetMessageHandler<StowedCrateInteractPacket>(OnServerReceivedStowedCrateInteract)
                .SetMessageHandler<StowedBarrelLiquidPacket>(OnServerReceivedStowedBarrelLiquid)
                .SetMessageHandler<StowedBarrelGuiPacket>(OnServerReceivedStowedBarrelGui);
        }
    }

    public void SendStowedCrateInteractToServer(StowedCrateInteractPacket packet)
    {
        clientChannel?.SendPacket(packet);
    }

    public void SendStowedBarrelLiquidToServer(StowedBarrelLiquidPacket packet)
    {
        clientChannel?.SendPacket(packet);
    }

    public void SendStowedBarrelGuiToServer(StowedBarrelGuiPacket packet)
    {
        clientChannel?.SendPacket(packet);
    }

    public void SendStowedBarrelGuiCloseToClient(IServerPlayer player, long entityId, int slotIndex)
    {
        serverChannel?.SendPacket(new StowedBarrelGuiPacket
        {
            EntityId = entityId,
            SlotIndex = slotIndex,
            Open = false
        }, player);
    }

    public void SendConfigSyncToPlayer(IServerPlayer player, CargoFixElectionResult election)
    {
        if (serverChannel == null || player == null) return;
        serverChannel.SendPacket(new CargoFixConfigSyncPacket
        {
            EnableStowedCrateControlFixes = election.EnableStowedCrateControlFixes,
            EnableStowedOpenCrateContentsRender = election.EnableStowedOpenCrateContentsRender,
            EnableBoatableBarrels = election.EnableBoatableBarrels,
            EnableRotatableStowedCargo = election.EnableRotatableStowedCargo
        }, player);
    }

    public void BroadcastStowedContainerLid(long entityId, int slotIndex, int viewerCount)
    {
        serverChannel?.BroadcastPacket(new StowedContainerLidPacket
        {
            EntityId = entityId,
            SlotIndex = slotIndex,
            ViewerCount = viewerCount
        });
    }

    public void SendStowedContainerLidToPlayer(IServerPlayer player, long entityId, int slotIndex, int viewerCount)
    {
        if (serverChannel == null || player == null) return;
        serverChannel.SendPacket(new StowedContainerLidPacket
        {
            EntityId = entityId,
            SlotIndex = slotIndex,
            ViewerCount = viewerCount
        }, player);
    }

    private void OnServerReceivedStowedCrateInteract(IServerPlayer fromPlayer, StowedCrateInteractPacket packet)
    {
        if (sapi == null || !runtime.Election.EnableStowedCrateControlFixes) return;
        StowedCrateService.HandleCrateInteract(sapi, fromPlayer, packet);
    }

    private void OnServerReceivedStowedBarrelLiquid(IServerPlayer fromPlayer, StowedBarrelLiquidPacket packet)
    {
        if (sapi?.World == null || fromPlayer?.Entity == null || !runtime.Election.EnableBoatableBarrels) return;
        Entity? entity = sapi.World.GetEntityById(packet.EntityId);
        if (entity == null) return;

        runtime.Barrels.TryHandleLiquidInteract(
            sapi,
            fromPlayer,
            entity,
            packet.SlotIndex,
            packet.ShiftKey,
            packet.CtrlKey);
    }

    private void OnServerReceivedStowedBarrelGui(IServerPlayer fromPlayer, StowedBarrelGuiPacket packet)
    {
        if (sapi?.World == null || fromPlayer?.Entity == null || !runtime.Election.EnableBoatableBarrels) return;
        Entity? entity = sapi.World.GetEntityById(packet.EntityId);
        if (entity == null) return;

        EnumHandling handled = EnumHandling.PassThrough;
        int localId = packet.Open ? StowedBarrelService.LocalPacketOpen : StowedBarrelService.LocalPacketClose;
        int fullPacketId = StowedBarrelService.PacketOffsetBase
            + packet.SlotIndex * StowedBarrelService.PacketStridePerSlot
            + localId;

        Action? saveAction = entity.GetBehavior<EntityBehaviorAttachable>() is EntityBehaviorAttachable acc
            ? acc.storeInv
            : null;
        runtime.Barrels.HandleInventoryPacket(
            sapi,
            fromPlayer,
            entity,
            packet.SlotIndex,
            fullPacketId,
            Array.Empty<byte>(),
            ref handled,
            saveAction);
    }

    private void OnClientReceivedStowedBarrelGui(StowedBarrelGuiPacket packet)
    {
        if (!packet.Open)
        {
            StowedContainerInputHandler.CloseBarrelGuiIfMatching(packet.EntityId, packet.SlotIndex);
        }
    }

    private void OnClientReceivedConfigSync(CargoFixConfigSyncPacket packet)
    {
        runtime.ApplyServerSyncedConfig(packet);
    }

    private void OnClientReceivedStowedContainerLid(StowedContainerLidPacket packet)
    {
        if (packet == null) return;
        runtime.Animations.OnServerLidUpdate(packet.EntityId, packet.SlotIndex, packet.ViewerCount);
    }
}
