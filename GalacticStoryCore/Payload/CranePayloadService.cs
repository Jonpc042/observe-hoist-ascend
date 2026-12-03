using System;
using GalacticStoryCore.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace GalacticStoryCore.Payload;

/// <summary>
/// Server-authoritative service for validating, capturing, and losslessly placing
/// single-block vanilla containers lifted by a crane.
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

    /// <summary>
    /// Checks whether a block and its BlockEntity belong to the Milestone 1 single-block container allowlist.
    /// Explicitly excludes trunks (double chests) and any multiblock structures.
    /// </summary>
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

        bool isAllowedBlock = block is BlockGenericTypedContainer
            || block is BlockCrate
            || block is BlockBarrel;

        bool isAllowedEntity = be is BlockEntityGenericTypedContainer
            || be is BlockEntityCrate
            || be is BlockEntityBarrel;

        if (!isAllowedBlock || !isAllowedEntity)
        {
            rejectCode = ErrorUnsupported;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Resolves the candidate block position to pick up near <paramref name="hookCell"/>
    /// (checking <paramref name="hookCell"/> first, then one block below).
    /// </summary>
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

    /// <summary>
    /// Resolves the target grid cell for releasing <paramref name="payloadBlock"/> near <paramref name="payloadCell"/>.
    /// Checks <paramref name="payloadCell"/>, then 1 block down (for hovering just above a surface),
    /// then 1 block up (if the container bottom dipped slightly into the floor block).
    /// </summary>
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

    private static bool CanPlaceWithSupport(IWorldAccessor world, BlockPos candidate, Block payloadBlock)
    {
        IBlockAccessor ba = world.BlockAccessor;
        if (!ba.IsValidPos(candidate) || candidate.Y <= 0) return false;
        if (!ba.GetBlock(candidate).IsReplacableBy(payloadBlock)) return false;

        BlockPos supportPos = candidate.DownCopy();
        if (!ba.IsValidPos(supportPos)) return false;
        return ba.GetBlock(supportPos).SideSolid[BlockFacing.UP.Index];
    }

    /// <summary>
    /// Captures a supported single-block container from <paramref name="pos"/> into <paramref name="payload"/>
    /// and removes the world block without dropping its contents.
    /// </summary>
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

        // Prevent co-op duplication by closing any open inventories before removal.
        if (be is IBlockEntityContainer containerEntity)
        {
            CloseOpenInventories(world, sapi, pos, containerEntity.Inventory);
        }

        var tree = new TreeAttribute();
        be!.ToTreeAttributes(tree);

        // Preserve blockCode for BlockEntityCrate / generic containers that inspect it on restore.
        string fullCode = block.Code.ToString();
        tree.SetString("blockCode", fullCode);
        tree.SetString("forBlockCode", fullCode);

        payload = new CranePayloadData
        {
            BlockCode = fullCode,
            AttributesBytes = tree.ToBytes(),
            OriginalMeshAngle = tree.GetFloat("meshAngle", 0f),
            PickupJibYaw = CraneKinematics.NormalizeYaw(pickupJibYaw)
        };

        // SetBlock(0, pos) invokes OnBlockRemoved (not OnBlockBroken), avoiding item drops.
        ba.SetBlock(0, pos);
        ba.TriggerNeighbourBlockUpdate(pos);
        return true;
    }

    /// <summary>
    /// Validates support and claims, places <paramref name="payload"/> at <paramref name="targetPos"/>,
    /// restores all attributes/contents, and rotates orientation by the jib's yaw delta snapped to 90 degrees.
    /// </summary>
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

        if (!ba.IsValidPos(targetPos) || targetPos.Y <= 0)
        {
            errorCode = ErrorObstructed;
            return false;
        }

        Block? payloadBlock = world.GetBlock(new AssetLocation(payload.BlockCode));
        if (payloadBlock == null || payloadBlock.Id == 0)
        {
            errorCode = ErrorInvalidPayload;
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
        if (!ba.IsValidPos(supportPos))
        {
            errorCode = ErrorNoSupport;
            return false;
        }

        Block supportBlock = ba.GetBlock(supportPos);
        if (!supportBlock.SideSolid[BlockFacing.UP.Index])
        {
            errorCode = ErrorNoSupport;
            return false;
        }

        ba.SetBlock(payloadBlock.Id, targetPos);

        BlockEntity? placedBe = ba.GetBlockEntity(targetPos);
        if (placedBe == null)
        {
            // Fallback rollback if BlockEntity failed to spawn.
            ba.SetBlock(0, targetPos);
            errorCode = ErrorInvalidPayload;
            return false;
        }

        TreeAttribute restored = TreeAttribute.CreateFromBytes(payload.AttributesBytes);
        restored.SetInt("posx", targetPos.X);
        restored.SetInt("posy", targetPos.InternalY);
        restored.SetInt("posz", targetPos.Z);
        restored.SetString("blockCode", payload.BlockCode);
        restored.SetString("forBlockCode", payload.BlockCode);

        if (placedBe is BlockEntityGenericTypedContainer || placedBe is BlockEntityCrate)
        {
            float placedAngle = CraneKinematics.ComputePlacedPayloadYaw(
                payload.OriginalMeshAngle,
                payload.PickupJibYaw,
                jibYaw);
            restored.SetFloat("meshAngle", placedAngle);
        }

        placedBe.FromTreeAttributes(restored, world);
        if (placedBe is BlockEntityContainer containerEntity && containerEntity.Inventory != null)
        {
            containerEntity.Inventory.Pos = targetPos.Copy();
        }

        placedBe.MarkDirty(true);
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
}
