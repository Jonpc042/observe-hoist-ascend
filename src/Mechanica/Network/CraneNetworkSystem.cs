using System;
using Mechanica.Blocks;
using Mechanica.Client;
using Mechanica.Core;
using Mechanica.Entities;
using Mechanica.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Mechanica.Network;

/// <summary>
/// Manages the Protobuf channel synchronizing crane operator controls, hoist cage solo winch controls,
/// Hand Cart pulling/dolly actions, and authoritative crane/cart state.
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
                .RegisterMessageType<HandCartPullPacket>()
                .RegisterMessageType<HandCartDollyPacket>()
                .RegisterMessageType<HandCartStatePacket>()
                .RegisterMessageType<HandCartDisassemblePacket>()
                .SetMessageHandler<CraneStatePacket>(OnClientReceivedState)
                .SetMessageHandler<HandCartStatePacket>(OnClientReceivedHandCartState);
        }
        else if (api is ICoreServerAPI serverApi)
        {
            sapi = serverApi;
            serverChannel = serverApi.Network.RegisterChannel(ModConstants.CraneChannelName)
                .RegisterMessageType<CraneControlPacket>()
                .RegisterMessageType<CraneStatePacket>()
                .RegisterMessageType<HoistCageControlPacket>()
                .RegisterMessageType<HandCartPullPacket>()
                .RegisterMessageType<HandCartDollyPacket>()
                .RegisterMessageType<HandCartStatePacket>()
                .RegisterMessageType<HandCartDisassemblePacket>()
                .SetMessageHandler<CraneControlPacket>(OnServerReceivedControl)
                .SetMessageHandler<HoistCageControlPacket>(OnServerReceivedHoistControl)
                .SetMessageHandler<HandCartPullPacket>(OnServerReceivedHandCartPull)
                .SetMessageHandler<HandCartDollyPacket>(OnServerReceivedHandCartDolly)
                .SetMessageHandler<HandCartDisassemblePacket>(OnServerReceivedHandCartDisassemble);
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

    public void SendHandCartPullToServer(HandCartPullPacket packet)
    {
        clientChannel?.SendPacket(packet);
    }

    public void SendHandCartDollyToServer(HandCartDollyPacket packet)
    {
        clientChannel?.SendPacket(packet);
    }

    public void SendHandCartDisassembleToServer(HandCartDisassemblePacket packet)
    {
        clientChannel?.SendPacket(packet);
    }

    public void BroadcastHandCartState(HandCartStatePacket packet)
    {
        serverChannel?.BroadcastPacket(packet);
    }

    public void BroadcastState(ICraneHost host)
    {
        if (serverChannel == null || sapi == null) return;

        CraneState state = host.State;
        CraneHostId hostId = host.HostId;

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
            LatchedEntityPickupJibYaw = state.LatchedEntityPickupJibYaw,
            HostKind = (byte)hostId.Kind,
            HostEntityId = hostId.EntityId,
            HostSlotIndex = hostId.SlotIndex
        };

        serverChannel.BroadcastPacket(packet);
    }

    public static ICraneHost? ResolveMountedCraneHost(IMountableSeat? seat)
    {
        if (seat == null) return null;
        if (seat is ICraneHost direct) return direct;

        Entity? onEntity = seat.MountSupplier?.OnEntity;
        if (onEntity != null)
        {
            foreach (var bh in onEntity.SidedProperties.Behaviors)
            {
                if (bh is ISailboatDavitHostProvider provider)
                {
                    return provider.GetDavitHostForSeat(seat);
                }
            }
        }

        return null;
    }

    public static ICraneHost? ResolveHostById(IWorldAccessor world, CraneHostId hostId)
    {
        if (hostId.Kind == CraneHostKind.Block)
        {
            return world.BlockAccessor?.GetBlockEntity(hostId.ToBlockPos()) as ICraneHost;
        }

        Entity? entity = world.GetEntityById(hostId.EntityId);
        if (entity != null)
        {
            foreach (var bh in entity.SidedProperties.Behaviors)
            {
                if (bh is ISailboatDavitHostProvider provider)
                {
                    return provider.GetDavitHost(hostId.SlotIndex);
                }
            }
        }

        return null;
    }

    private void OnServerReceivedControl(IServerPlayer fromPlayer, CraneControlPacket packet)
    {
        if (sapi == null || fromPlayer.Entity == null) return;

        ICraneHost? crane = ResolveMountedCraneHost(fromPlayer.Entity.MountedOn);
        if (crane == null || crane.Controller != fromPlayer.Entity) return;

        CraneHostId packetHost = packet.HostKind == (byte)CraneHostKind.EntitySlot
            ? CraneHostId.ForEntitySlot(packet.HostEntityId, packet.HostSlotIndex)
            : CraneHostId.ForBlock(packet.PosX, packet.PosY, packet.PosZ, crane.AnchorPos.dimension);

        if (crane.HostId != packetHost) return;

        if (crane is SailboatDavitInstance davit && !davit.IsSailFurled)
        {
            crane.ActiveInput.Reset();
            if (packet.ToggleLatch || Math.Abs(packet.TrolleyScrollDelta) > 1e-4f || packet.RotateDir != 0 || packet.CableDir != 0)
            {
                fromPlayer.SendIngameError("davit-furl-sail", Lang.Get(ModConstants.ModId + ":davit-error-furl-sail"));
            }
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

            ICraneHost? crane = cage.GetAttachedCraneHost();
            if (crane == null)
            {
                cage.DetachFromCrane();
                return;
            }

            if (!crane.IsCounterweighted)
            {
                cage.SoloClimbDir = 0;
                fromPlayer.SendIngameError("hoist-no-counterweight", Lang.Get(ModConstants.ModId + ":hoist-error-nocounterweight"));
                return;
            }
        }

        cage.SoloClimbDir = (sbyte)climbDir;
    }

    private void OnServerReceivedHandCartPull(IServerPlayer fromPlayer, HandCartPullPacket packet)
    {
        if (sapi == null || fromPlayer.Entity == null) return;
        if (sapi.World.GetEntityById(packet.CartEntityId) is not IHandCartController cart) return;

        if (packet.Detach && cart.PullerEntityId == fromPlayer.Entity.EntityId)
        {
            cart.DetachPuller(true);
        }
    }

    private void OnServerReceivedHandCartDolly(IServerPlayer fromPlayer, HandCartDollyPacket packet)
    {
        if (sapi == null || fromPlayer.Entity == null) return;
        if (sapi.World.GetEntityById(packet.CartEntityId) is not IHandCartController cart) return;

        bool isPuller = cart.PullerEntityId == fromPlayer.Entity.EntityId;
        bool isParkedUnload = !packet.IsLoad
            && cart.PullerEntityId == 0
            && (cart as Entity)?.Pos.XYZ.DistanceTo(fromPlayer.Entity.Pos.XYZ) <= 4.5
            && (fromPlayer.InventoryManager?.ActiveHotbarSlot?.Empty ?? true);

        if (!isPuller && !isParkedUnload) return;

        int dim = fromPlayer.Entity.Pos.Dimension;
        var blockPos = packet.HasBlockTarget ? new BlockPos(packet.TargetX, packet.TargetY, packet.TargetZ, dim) : null;
        if (!cart.TryDollyAction(fromPlayer, packet.IsLoad, packet.HasBlockTarget, blockPos, packet.TargetEntityId, out string? errorCode)
            && !string.IsNullOrEmpty(errorCode))
        {
            fromPlayer.SendIngameError(errorCode, Lang.Get(ModConstants.ModId + ":" + errorCode));
        }
    }

    private void OnServerReceivedHandCartDisassemble(IServerPlayer fromPlayer, HandCartDisassemblePacket packet)
    {
        if (sapi == null || fromPlayer.Entity == null) return;
        if (!(fromPlayer.InventoryManager?.ActiveHotbarSlot?.Empty ?? true)) return;

        Entity? entity = sapi.World.GetEntityById(packet.EntityId);
        if (entity == null || !entity.Alive) return;
        if (entity.Pos.XYZ.DistanceTo(fromPlayer.Entity.Pos.XYZ) > 5.0) return;

        if (entity is EntityHandCart cart)
        {
            if (!cart.TryRevertToConstructionStage(fromPlayer.Entity, out _, out string? errorCode) && !string.IsNullOrEmpty(errorCode))
            {
                fromPlayer.SendIngameError(errorCode, Lang.Get(ModConstants.ModId + ":" + errorCode));
            }
        }
        else if (entity is EntityMechanicaConstruction site && site.IsHandCartConstruction)
        {
            if (!site.TryRevertOneStage(fromPlayer.Entity, out string? errorCode) && !string.IsNullOrEmpty(errorCode))
            {
                fromPlayer.SendIngameError(errorCode, Lang.Get(ModConstants.ModId + ":" + errorCode));
            }
        }
    }

    private void OnClientReceivedHandCartState(HandCartStatePacket packet)
    {
        if (capi?.World == null) return;
        if (capi.World.GetEntityById(packet.CartEntityId) is IHandCartController cart)
        {
            cart.ApplyClientSync(packet.PullerEntityId, packet.WheelRotationRad);
        }
    }

    private void OnClientReceivedState(CraneStatePacket packet)
    {
        if (capi?.World == null) return;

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

        if (packet.HostKind == (byte)CraneHostKind.EntitySlot)
        {
            Entity? boat = capi.World.GetEntityById(packet.HostEntityId);
            if (boat == null) return;

            foreach (var bh in boat.SidedProperties.Behaviors)
            {
                if (bh is ISailboatDavitClientReceiver receiver)
                {
                    receiver.ApplyDavitServerState(
                        packet.HostSlotIndex,
                        packet.Yaw,
                        packet.TrolleyOffset,
                        packet.CableDepth,
                        payload,
                        packet.CounterweightCode,
                        packet.LatchedEntityId,
                        packet.LatchedEntityOriginalYaw,
                        packet.LatchedEntityPickupJibYaw);
                    return;
                }
            }
            return;
        }

        if (capi.World.BlockAccessor == null) return;
        int dim = capi.World.Player?.Entity?.Pos?.Dimension ?? 0;
        var pos = new BlockPos(packet.PosX, packet.PosY, packet.PosZ, dim);
        if (capi.World.BlockAccessor.GetBlockEntity(pos) is not BlockEntityTimberCrane crane)
        {
            return;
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

/// <summary>
/// Client-side receiver interface implemented by EntityBehaviorSailboatDavit.
/// </summary>
public interface ISailboatDavitClientReceiver
{
    void ApplyDavitServerState(
        int slotIndex,
        float yaw,
        float trolleyOffset,
        float cableDepth,
        CranePayloadData? payload,
        string? counterweightCode,
        long latchedEntityId,
        float latchedEntityOrigYaw,
        float latchedEntityPickupJibYaw);
}
