using Mechanica.Cargo;
using Mechanica.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Mechanica.Payload;

/// <summary>
/// Server-authoritative service for validating, capturing, and losslessly placing
/// Placed Container Cargo via CargoRegistry and CargoPerishService.
/// </summary>
public static class CranePayloadService
{
    public const string ErrorNoTarget = "crane-error-notarget";
    public const string ErrorUnsupported = "crane-error-unsupported";
    public const string ErrorMultiblock = "crane-error-multiblock";
    public const string ErrorClaim = "crane-error-claim";
    public const string ErrorObstructed = "crane-error-obstructed";
    public const string ErrorNoSupport = "crane-error-nosupport";
    public const string ErrorInvalidPayload = "crane-error-invalidpayload";

    public static bool IsSupportedContainer(Block? block, BlockEntity? be, out string? rejectCode)
    {
        rejectCode = null;

        if (block == null || block.Id == 0)
        {
            rejectCode = ErrorNoTarget;
            return false;
        }

        if (block is BlockMultiblock
            || block is BlockGenericTypedContainerTrunk
            || block.HasBehavior<BlockBehaviorMultiblock>())
        {
            rejectCode = ErrorMultiblock;
            return false;
        }

        if (CargoRegistry.FindBlockAdapter(block, be) == null)
        {
            rejectCode = ErrorUnsupported;
            return false;
        }

        return true;
    }

    public static BlockPos? FindPickupTarget(IWorldAccessor world, BlockPos hookCell)
    {
        IBlockAccessor ba = world.BlockAccessor;
        if (ba.IsValidPos(hookCell) && ba.GetBlock(hookCell).Id != 0)
        {
            return hookCell.Copy();
        }

        BlockPos below = hookCell.DownCopy();
        if (ba.IsValidPos(below) && ba.GetBlock(below).Id != 0)
        {
            return below;
        }

        return null;
    }

    public static BlockPos ResolvePlacementTarget(IWorldAccessor world, BlockPos payloadCell, Block payloadBlock)
    {
        if (CanPlaceWithSupport(world, payloadCell, payloadBlock))
        {
            return payloadCell.Copy();
        }

        BlockPos below = payloadCell.DownCopy();
        if (CanPlaceWithSupport(world, below, payloadBlock))
        {
            return below;
        }

        BlockPos above = payloadCell.UpCopy();
        if (CanPlaceWithSupport(world, above, payloadBlock))
        {
            return above;
        }

        return payloadCell.Copy();
    }

    public static bool CanPlaceAt(
        IWorldAccessor world,
        IServerPlayer? player,
        BlockPos targetPos,
        Block payloadBlock,
        out string? errorCode)
    {
        errorCode = null;
        IBlockAccessor ba = world.BlockAccessor;

        if (!ba.IsValidPos(targetPos) || targetPos.Y <= 0)
        {
            errorCode = ErrorObstructed;
            return false;
        }

        if (player != null && !world.Claims.TryAccess(player, targetPos, EnumBlockAccessFlags.BuildOrBreak))
        {
            errorCode = ErrorClaim;
            return false;
        }

        Block existing = ba.GetBlock(targetPos);
        if (!existing.IsReplacableBy(payloadBlock))
        {
            errorCode = ErrorObstructed;
            return false;
        }

        BlockPos supportPos = targetPos.DownCopy();
        if (!ba.IsValidPos(supportPos) || !ba.GetBlock(supportPos).SideSolid[BlockFacing.UP.Index])
        {
            errorCode = ErrorNoSupport;
            return false;
        }

        return true;
    }

    private static bool CanPlaceWithSupport(IWorldAccessor world, BlockPos candidate, Block payloadBlock)
    {
        IBlockAccessor ba = world.BlockAccessor;
        if (!ba.IsValidPos(candidate) || candidate.Y <= 0) return false;
        if (!ba.GetBlock(candidate).IsReplacableBy(payloadBlock)) return false;

        BlockPos supportPos = candidate.DownCopy();
        if (!ba.IsValidPos(supportPos)) return false;
        return ba.GetBlock(supportPos).SideSolid[BlockFacing.UP.Index];
    }

    public static bool TryPickUp(
        IWorldAccessor world,
        ICoreServerAPI sapi,
        IServerPlayer? player,
        BlockPos pos,
        float pickupJibYaw,
        out CranePayloadData? payload,
        out string? errorCode)
    {
        payload = null;
        errorCode = null;
        IBlockAccessor ba = world.BlockAccessor;

        if (!ba.IsValidPos(pos))
        {
            errorCode = ErrorNoTarget;
            return false;
        }

        if (player != null && !world.Claims.TryAccess(player, pos, EnumBlockAccessFlags.BuildOrBreak))
        {
            errorCode = ErrorClaim;
            return false;
        }

        Block block = ba.GetBlock(pos);
        BlockEntity? be = ba.GetBlockEntity(pos);

        if (!IsSupportedContainer(block, be, out errorCode))
        {
            return false;
        }

        ICargoAdapter? adapter = CargoRegistry.FindBlockAdapter(block, be);
        if (adapter == null || be == null)
        {
            errorCode = ErrorUnsupported;
            return false;
        }

        if (be is IBlockEntityContainer containerEntity)
        {
            CloseOpenInventories(world, sapi, pos, containerEntity.Inventory);
        }

        // Flush transitionable states at source room/cellar rate right before lifting.
        CargoPerishService.FlushBlockEntityTransitions(world, be);

        payload = adapter.CaptureFromWorld(world, pos, block, be, pickupJibYaw);
        if (payload == null)
        {
            errorCode = ErrorInvalidPayload;
            return false;
        }

        ba.SetBlock(0, pos);
        ba.TriggerNeighbourBlockUpdate(pos);
        return true;
    }

    public static bool TryPlace(
        IWorldAccessor world,
        ICoreServerAPI sapi,
        IServerPlayer? player,
        BlockPos targetPos,
        CranePayloadData payload,
        float jibYaw,
        out string? errorCode)
    {
        errorCode = null;
        IBlockAccessor ba = world.BlockAccessor;

        Block? payloadBlock = world.GetBlock(new AssetLocation(payload.BlockCode));
        if (payloadBlock == null || payloadBlock.Id == 0)
        {
            errorCode = ErrorInvalidPayload;
            return false;
        }

        if (!CanPlaceAt(world, player, targetPos, payloadBlock, out errorCode))
        {
            return false;
        }

        ICargoAdapter? adapter = CargoRegistry.FindBlockAdapter(payloadBlock, null);
        if (adapter == null)
        {
            errorCode = ErrorInvalidPayload;
            return false;
        }

        ba.SetBlock(payloadBlock.Id, targetPos);

        BlockEntity? placedBe = ba.GetBlockEntity(targetPos);
        if (placedBe == null)
        {
            ba.SetBlock(0, targetPos);
            errorCode = ErrorInvalidPayload;
            return false;
        }

        if (!adapter.RestoreToWorld(world, sapi, targetPos, payloadBlock, placedBe, payload, jibYaw))
        {
            ba.SetBlock(0, targetPos);
            errorCode = ErrorInvalidPayload;
            return false;
        }

        ba.TriggerNeighbourBlockUpdate(targetPos);
        return true;
    }

    private static void CloseOpenInventories(
        IWorldAccessor world,
        ICoreServerAPI sapi,
        BlockPos pos,
        IInventory? inventory)
    {
        if (inventory == null) return;

        IPlayer[] players = world.AllOnlinePlayers;
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] is not IServerPlayer serverPlayer) continue;
            if (serverPlayer.InventoryManager == null) continue;

            if (serverPlayer.InventoryManager.OpenedInventories.Contains(inventory))
            {
                serverPlayer.InventoryManager.CloseInventory(inventory);
                sapi.Network.SendBlockEntityPacket(serverPlayer, pos, (int)EnumBlockEntityPacketId.Close, null);
            }
        }
    }

    public static void DropOrSpawnFailedPayload(IWorldAccessor world, Vec3d pos, CranePayloadData payload)
    {
        CargoTransferService.EjectSuspendedPayload(world, pos, payload);
    }
}
