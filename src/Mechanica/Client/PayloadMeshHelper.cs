using System;
using System.Text;
using Mechanica.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Mechanica.Client;

/// <summary>
/// Shared client meshing helpers for crane/davit Suspended Container Cargo.
/// </summary>
public static class PayloadMeshHelper
{
    public static MeshData? BuildCarriedPayloadMesh(
        ICoreClientAPI capi,
        CranePayloadData payload,
        out bool needsBlend)
    {
        needsBlend = false;
        if (string.IsNullOrEmpty(payload.BlockCode)) return null;

        Block? payloadBlock = capi.World.GetBlock(new AssetLocation(payload.BlockCode));
        if (payloadBlock == null || payloadBlock.Id == 0) return null;

        TreeAttribute? tree = TryDeserializeTree(payload.AttributesBytes);

        if (payloadBlock is BlockBarrel barrel)
        {
            ExtractBarrelContents(
                capi.World,
                tree,
                out ItemStack? solidStack,
                out ItemStack? liquidStack,
                out bool isSealed);

            if (!isSealed && liquidStack != null)
            {
                JsonObject? containerProps = liquidStack.ItemAttributes?["waterTightContainerProps"];
                if (containerProps?.Exists == true && containerProps["isopaque"].AsBool(false) != true)
                {
                    needsBlend = true;
                }
            }

            return barrel.GenMesh(solidStack, liquidStack, isSealed, null);
        }

        if (payloadBlock is BlockGenericTypedContainer gtc)
        {
            string? type = tree?.GetString("type", string.Empty);
            string resolvedType = string.IsNullOrEmpty(type)
                ? gtc.Attributes?["defaultType"]?.AsString("normal-generic") ?? "normal-generic"
                : type!;
            string? shapename = gtc.Attributes?["shape"]?[resolvedType]?.AsString();
            if (!string.IsNullOrEmpty(shapename))
            {
                return gtc.GenMesh(capi, resolvedType, shapename, capi.Tesselator, new Vec3f());
            }
        }
        else if (payloadBlock is BlockCrate crate)
        {
            string? type = tree?.GetString("type", string.Empty);
            string? label = tree?.GetString("label", string.Empty);
            string? lidState = tree?.GetString("lidState", string.Empty);

            string resolvedType = string.IsNullOrEmpty(type)
                ? (crate.Props?.DefaultType ?? "wood-aged")
                : type!;
            string resolvedLid = string.IsNullOrEmpty(lidState) ? "closed" : lidState!;
            CompositeShape? cshape = crate.Props?[resolvedType]?.Shape;
            if (cshape != null)
            {
                ItemStack? contentStack = resolvedLid != "closed"
                    ? ExtractFirstInventoryStack(capi.World, tree?.GetTreeAttribute("inventory")?.GetTreeAttribute("slots"))
                    : null;

                return crate.GenMesh(
                    capi,
                    contentStack,
                    resolvedType,
                    string.IsNullOrEmpty(label) ? null : label,
                    resolvedLid,
                    cshape,
                    new Vec3f());
            }
        }

        capi.Tesselator.TesselateBlock(payloadBlock, out MeshData fallbackMesh);
        if (payloadBlock.Shape != null && MathF.Abs(payloadBlock.Shape.rotateY) > 0.01f)
        {
            fallbackMesh.Rotate(
                new Vec3f(0.5f, 0.5f, 0.5f),
                0f,
                -payloadBlock.Shape.rotateY * GameMath.DEG2RAD,
                0f);
        }

        return fallbackMesh;
    }

    public static string BuildCarriedPayloadCacheKey(CranePayloadData? payload, bool hasPayload)
    {
        if (!hasPayload || payload == null || string.IsNullOrEmpty(payload.BlockCode))
        {
            return string.Empty;
        }

        TreeAttribute? tree = TryDeserializeTree(payload.AttributesBytes);
        string type = tree?.GetString("type", string.Empty) ?? string.Empty;
        string label = tree?.GetString("label", string.Empty) ?? string.Empty;
        string lidState = tree?.GetString("lidState", string.Empty) ?? string.Empty;
        bool isSealed = tree?.GetBool("sealed") ?? false;

        var sb = new StringBuilder(64);
        sb.Append(payload.BlockCode).Append('|')
          .Append(type).Append('|')
          .Append(label).Append('|')
          .Append(lidState).Append('|')
          .Append(isSealed ? '1' : '0');

        ITreeAttribute? slots = tree?.GetTreeAttribute("inventory")?.GetTreeAttribute("slots");
        if (slots != null)
        {
            AppendInventoryKey(sb, slots);
        }

        return sb.ToString();
    }

    private static TreeAttribute? TryDeserializeTree(byte[]? bytes)
    {
        if (bytes == null || bytes.Length == 0) return null;

        try
        {
            return TreeAttribute.CreateFromBytes(bytes);
        }
        catch
        {
            return null;
        }
    }

    private static void ExtractBarrelContents(
        IWorldAccessor world,
        TreeAttribute? tree,
        out ItemStack? solidStack,
        out ItemStack? liquidStack,
        out bool isSealed)
    {
        solidStack = null;
        liquidStack = null;
        isSealed = false;
        if (tree == null) return;

        isSealed = tree.GetBool("sealed");
        ITreeAttribute? slots = tree.GetTreeAttribute("inventory")?.GetTreeAttribute("slots");
        if (slots == null) return;

        solidStack = slots.GetItemstack("0");
        if (solidStack != null && solidStack.StackSize > 0)
        {
            solidStack.ResolveBlockOrItem(world);
        }
        else
        {
            solidStack = null;
        }

        liquidStack = slots.GetItemstack("1");
        if (liquidStack != null && liquidStack.StackSize > 0)
        {
            liquidStack.ResolveBlockOrItem(world);
        }
        else
        {
            liquidStack = null;
        }
    }

    private static ItemStack? ExtractFirstInventoryStack(IWorldAccessor world, ITreeAttribute? slots)
    {
        if (slots == null) return null;

        int qslots = Math.Max(slots.Count, 32);
        for (int i = 0; i < qslots; i++)
        {
            ItemStack? stack = slots.GetItemstack(i.ToString());
            if (stack != null && stack.StackSize > 0)
            {
                stack.ResolveBlockOrItem(world);
                return stack;
            }
        }

        return null;
    }

    private static void AppendInventoryKey(StringBuilder sb, ITreeAttribute slots)
    {
        for (int i = 0; i < 32; i++)
        {
            ItemStack? stack = slots.GetItemstack(i.ToString());
            if (stack != null && stack.StackSize > 0)
            {
                sb.Append('|').Append(i).Append(':');
                AppendStackKey(sb, stack);
                if (i > 1) break;
            }
        }
    }

    private static void AppendStackKey(StringBuilder sb, ItemStack? stack)
    {
        if (stack == null || stack.StackSize <= 0)
        {
            sb.Append('-');
            return;
        }

        sb.Append(stack.Collectible?.Code?.ToString() ?? stack.Id.ToString())
          .Append('x')
          .Append(stack.StackSize);
    }
}
