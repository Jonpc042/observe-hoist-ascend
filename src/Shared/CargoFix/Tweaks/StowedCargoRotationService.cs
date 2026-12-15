using System;
using System.Collections.Generic;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

/// <summary>
/// Player-relative 90-degree placement rotation for 1x1 cargo containers stowed in
/// EntityBehaviorAttachable Cargo Slots.
/// </summary>
internal static class StowedCargoRotationService
{
    private const string StepParentRotYCacheKey = "cargofix-stepparent-roty";

    private static readonly FieldInfo? WearableSlotsField = typeof(EntityBehaviorAttachable).GetField(
        "wearableSlots",
        BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
    public static bool IsRotatableCargo(ItemStack? stack)
    {
        if (stack?.Collectible == null || stack.Class != EnumItemClass.Block || stack.Block == null)
        {
            return false;
        }

        Block block = stack.Block;
        if (block is BlockGenericTypedContainer || block is BlockCrate || block is BlockBarrel)
        {
            return true;
        }

        IHeldBag? bag = stack.Collectible.GetCollectibleInterface<IHeldBag>();
        return bag != null && bag.GetQuantitySlots(stack) > 0;
    }

    public static int NormalizeCardinalDeg(int deg)
    {
        int snapped = (int)Math.Round(deg / 90.0) * 90;
        int mod = ((snapped % 360) + 360) % 360;
        return mod;
    }

    public static int GetSlotRotationDeg(ItemStack? stack)
    {
        if (stack?.Attributes == null || !stack.Attributes.HasAttribute(CargoFixConstants.SlotRotationAttributeKey))
        {
            return 0;
        }

        return NormalizeCardinalDeg(stack.Attributes.GetInt(CargoFixConstants.SlotRotationAttributeKey, 0));
    }

    public static void SetSlotRotationDeg(ItemStack? stack, int deg)
    {
        if (stack?.Attributes == null) return;

        int normalized = NormalizeCardinalDeg(deg);
        if (normalized == 0)
        {
            stack.Attributes.RemoveAttribute(CargoFixConstants.SlotRotationAttributeKey);
        }
        else
        {
            stack.Attributes.SetInt(CargoFixConstants.SlotRotationAttributeKey, normalized);
        }
    }

    public static void ClearSlotRotation(ItemStack? stack)
    {
        stack?.Attributes?.RemoveAttribute(CargoFixConstants.SlotRotationAttributeKey);
    }

    public static int ComputeRelativeCardinalRotationDeg(
        float playerYawRad,
        float entityYawRad,
        float entityShapeRotateYDeg = 0f,
        float stepParentChainRotateYDeg = 0f)
    {
        float slotBaseWorldYaw = entityYawRad + (entityShapeRotateYDeg + stepParentChainRotateYDeg + 90f) * GameMath.DEG2RAD;
        float desiredFrontWorldYaw = playerYawRad + GameMath.PI;
        float relDeg = (desiredFrontWorldYaw - slotBaseWorldYaw) * GameMath.RAD2DEG;
        int snapped = (int)Math.Round(relDeg / 90f) * 90;
        return NormalizeCardinalDeg(snapped);
    }

    public static bool TryComputeElementChainRotationYDeg(
        Shape? shape,
        string? elementName,
        out float totalRotYDeg)
    {
        totalRotYDeg = 0f;
        if (shape?.Elements == null || string.IsNullOrEmpty(elementName))
        {
            return false;
        }

        return TryAccumulateElementChainRotationY(shape.Elements, elementName, 0f, out totalRotYDeg);
    }

    private static bool TryAccumulateElementChainRotationY(
        ShapeElement[]? elements,
        string elementName,
        float parentRotY,
        out float totalRotYDeg)
    {
        totalRotYDeg = 0f;
        if (elements == null) return false;

        for (int i = 0; i < elements.Length; i++)
        {
            ShapeElement el = elements[i];
            if (el == null) continue;

            float accum = parentRotY + (float)el.RotationY;
            if (string.Equals(el.Name, elementName, StringComparison.OrdinalIgnoreCase))
            {
                totalRotYDeg = accum;
                return true;
            }

            if (el.Children != null
                && el.Children.Length > 0
                && TryAccumulateElementChainRotationY(el.Children, elementName, accum, out totalRotYDeg))
            {
                return true;
            }
        }

        return false;
    }

    public static float ResolveStepParentRotationYDeg(EntityBehaviorAttachable? attachable, int invSlotIndex)
    {
        Entity? entity = attachable?.entity;
        if (entity == null || invSlotIndex < 0)
        {
            return 0f;
        }

        WearableSlotConfig[]? configs = WearableSlotsField?.GetValue(attachable) as WearableSlotConfig[]
            ?? AttachableSlotHelper.GetWearableSlotConfigs(entity);
        if (configs == null || invSlotIndex >= configs.Length)
        {
            return 0f;
        }

        Dictionary<string, StepParentElementTo>? stepParentTo = configs[invSlotIndex]?.StepParentTo;
        if (stepParentTo == null || stepParentTo.Count == 0)
        {
            return 0f;
        }

        StepParentElementTo? spEntry = null;
        if (!stepParentTo.TryGetValue(string.Empty, out spEntry) || spEntry == null)
        {
            foreach (StepParentElementTo val in stepParentTo.Values)
            {
                if (val != null)
                {
                    spEntry = val;
                    break;
                }
            }
        }

        if (spEntry == null)
        {
            return 0f;
        }

        float extraRotY = spEntry.Rotation.Y;
        if (string.IsNullOrEmpty(spEntry.ElementName) || entity.Api == null)
        {
            return extraRotY;
        }

        string cacheKey = $"{entity.Code?.ToShortString() ?? string.Empty}|{spEntry.ElementName}";
        if (!entity.Api.ObjectCache.TryGetValue(StepParentRotYCacheKey, out object? rawDict)
            || rawDict is not Dictionary<string, float> cacheDict)
        {
            cacheDict = new Dictionary<string, float>(StringComparer.Ordinal);
            entity.Api.ObjectCache[StepParentRotYCacheKey] = cacheDict;
        }

        if (cacheDict.TryGetValue(cacheKey, out float cachedChainRotY))
        {
            return cachedChainRotY + extraRotY;
        }

        Shape? shape = entity.Properties?.Client?.LoadedShapeForEntity;
        if (shape == null && entity.Properties?.Client?.Shape?.Base is AssetLocation baseLoc)
        {
            AssetLocation fullPath = baseLoc.Clone().WithPathPrefixOnce("shapes/").WithPathAppendixOnce(".json");
            shape = Shape.TryGet(entity.Api, fullPath);
        }

        if (shape == null)
        {
            return extraRotY;
        }

        TryComputeElementChainRotationYDeg(shape, spEntry.ElementName, out float chainRotY);
        cacheDict[cacheKey] = chainRotY;
        return chainRotY + extraRotY;
    }

    public static bool TryApplySlotRotation(
        Shape? childShape,
        int slotIndex,
        int rotDeg,
        int pivotSeq = 0)
    {
        int normalized = NormalizeCardinalDeg(rotDeg);
        if (normalized == 0 || slotIndex < 0 || childShape?.Elements == null || childShape.Elements.Length == 0)
        {
            return false;
        }

        var groupOrder = new List<string>();
        var grouped = new Dictionary<string, List<ShapeElement>>(StringComparer.Ordinal);
        var unparented = new List<ShapeElement>();

        for (int i = 0; i < childShape.Elements.Length; i++)
        {
            ShapeElement el = childShape.Elements[i];
            if (el == null) continue;

            if (string.IsNullOrEmpty(el.StepParentName))
            {
                unparented.Add(el);
                continue;
            }

            if (!grouped.TryGetValue(el.StepParentName, out List<ShapeElement>? list))
            {
                list = new List<ShapeElement>();
                grouped[el.StepParentName] = list;
                groupOrder.Add(el.StepParentName);
            }

            list.Add(el);
        }

        if (groupOrder.Count == 0)
        {
            return false;
        }

        var newTopElements = new List<ShapeElement>(groupOrder.Count + unparented.Count);

        for (int gi = 0; gi < groupOrder.Count; gi++)
        {
            string stepParentName = groupOrder[gi];
            List<ShapeElement> children = grouped[stepParentName];

            var pivot = new ShapeElement
            {
                Name = $"{CargoFixConstants.SlotElementPrefixPrefix}{slotIndex}-rotpivot-{pivotSeq}-{gi}",
                StepParentName = stepParentName,
                From = new[] { 0.0, 0.0, 0.0 },
                To = new[] { 0.0, 0.0, 0.0 },
                RotationOrigin = new[] { 8.0, 0.0, 8.0 },
                RotationY = normalized,
                Children = children.ToArray()
            };

            for (int ci = 0; ci < children.Count; ci++)
            {
                ShapeElement child = children[ci];
                child.StepParentName = null;
                ClearInverseTransformsRecursive(child, pivot);
            }

            newTopElements.Add(pivot);
        }

        for (int ui = 0; ui < unparented.Count; ui++)
        {
            newTopElements.Add(unparented[ui]);
        }

        childShape.Elements = newTopElements.ToArray();
        return true;
    }

    private static void ClearInverseTransformsRecursive(ShapeElement el, ShapeElement? parent)
    {
        if (parent != null)
        {
            el.ParentElement = parent;
        }
        el.inverseModelTransform = null;

        if (el.Children == null) return;
        for (int i = 0; i < el.Children.Length; i++)
        {
            if (el.Children[i] != null)
            {
                ClearInverseTransformsRecursive(el.Children[i], el);
            }
        }
    }
}
