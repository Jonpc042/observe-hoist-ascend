using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace GalacticStoryCore.Items;

/// <summary>
/// Bronze Age black-powder rocket loaded onto a Portable Timber Launch Rail.
/// </summary>
public sealed class ItemBlackPowderRocket : Item
{
    public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
    {
        base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
        dsc.AppendLine(Lang.Get(ModConstants.ModId + ":rocket-blackpowder-heldinfo"));
    }
}
