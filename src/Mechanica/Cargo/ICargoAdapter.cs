using Mechanica.Payload;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace Mechanica.Cargo;

/// <summary>
/// Extensible adapter contract for Cargo types (Container Cargo or Equipment/Rig Cargo).
/// Replaces scattered hardcoded `if (block is ...)` chains across transfer, slot, and render code.
/// </summary>
public interface ICargoAdapter
{
    string AdapterId { get; }
    int Priority { get; }

    bool CanHandleBlock(Block block, BlockEntity? be);
    bool CanHandleStack(ItemStack stack);

    CargoDescriptor DescribeBlock(IWorldAccessor world, Block block, BlockEntity? be);
    CargoDescriptor DescribeStack(IWorldAccessor world, ItemStack stack);

    SlingVisualProfile GetSlingProfile(IWorldAccessor world, CranePayloadData payload);
    string? GetCategoryCode(IWorldAccessor world, CranePayloadData payload);

    CranePayloadData? CaptureFromWorld(
        IWorldAccessor world,
        BlockPos pos,
        Block block,
        BlockEntity be,
        float pickupJibYaw);

    bool RestoreToWorld(
        IWorldAccessor world,
        ICoreServerAPI? sapi,
        BlockPos targetPos,
        Block block,
        BlockEntity placedBe,
        CranePayloadData payload,
        float jibYaw);

    ItemStack? ConvertPayloadToStowedStack(IWorldAccessor world, CranePayloadData payload);
    CranePayloadData? ConvertStowedStackToPayload(IWorldAccessor world, ItemStack stack, float pickupJibYaw);

    void EjectSuspended(IWorldAccessor world, Vec3d pos, CranePayloadData payload);
    bool IsNonPocketable(IWorldAccessor world, ItemStack stack);
}
