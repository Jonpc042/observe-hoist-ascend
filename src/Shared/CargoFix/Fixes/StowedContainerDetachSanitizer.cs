using System;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

/// <summary>
/// Sanitizes lingering empty "backpack" attributes written onto attached cargo containers
/// when opened or inspected in an EntityBehaviorAttachable slot, restoring vanilla stacking,
/// tooltip cleanliness, and Handbook page lookup upon detach.
/// </summary>
internal static class StowedContainerDetachSanitizer
{
    public static bool TryStripEmptyBackpack(ItemStack? stack, out ITreeAttribute? removedBackpack)
    {
        removedBackpack = null;
        if (stack?.Attributes == null)
        {
            return false;
        }

        ITreeAttribute? bp = stack.Attributes.GetTreeAttribute("backpack");
        if (bp == null)
        {
            return false;
        }

        foreach (var entry in bp)
        {
            if (!string.Equals(entry.Key, "slots", StringComparison.Ordinal))
            {
                return false;
            }
        }

        ITreeAttribute? slotsTree = bp.GetTreeAttribute("slots");
        if (slotsTree != null)
        {
            foreach (var entry in slotsTree)
            {
                if (entry.Value?.GetValue() is IItemStack itemStack && itemStack.StackSize > 0)
                {
                    return false;
                }
            }
        }

        removedBackpack = bp;
        stack.Attributes.RemoveAttribute("backpack");
        return true;
    }

    public static void RestoreBackpack(ItemStack? stack, ITreeAttribute? backpack)
    {
        if (stack?.Attributes != null && backpack != null)
        {
            stack.Attributes["backpack"] = backpack;
        }
    }
}
