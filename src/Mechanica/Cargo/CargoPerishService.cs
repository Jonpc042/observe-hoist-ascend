using System;
using Mechanica.Entities;
using Mechanica.Payload;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Mechanica.Cargo;

/// <summary>
/// Targeted perishability &amp; transitionable hygiene for Suspended hooks and Stowed Hand Carts.
/// Flushes transition states at source rate before capture, ticks transitionable contents
/// occasionally at ambient rate while Suspended or Hand-Cart Stowed (preventing cellar exploits),
/// and avoids redundant ticking on vanilla sailboats (which catch up natively).
/// </summary>
public static class CargoPerishService
{
    public const float CoarseAmbientTickSeconds = 30.0f;

    public static void FlushBlockEntityTransitions(IWorldAccessor world, BlockEntity? be)
    {
        if (world?.Side != EnumAppSide.Server || be is not IBlockEntityContainer container || container.Inventory == null)
        {
            return;
        }

        foreach (ItemSlot slot in container.Inventory)
        {
            if (slot.Empty || slot.Itemstack == null) continue;
            if (!slot.Itemstack.Collectible.RequiresTransitionableTicking(world, slot.Itemstack)) continue;
            slot.Itemstack.Collectible.UpdateAndGetTransitionStates(world, slot);
        }
    }

    public static bool HasTransitionableContents(IWorldAccessor world, CranePayloadData? payload)
    {
        if (world == null || payload?.AttributesBytes == null || payload.AttributesBytes.Length == 0) return false;

        try
        {
            TreeAttribute tree = TreeAttribute.CreateFromBytes(payload.AttributesBytes);
            ITreeAttribute? slotsTree = tree.GetTreeAttribute("inventory")?.GetTreeAttribute("slots");
            if (slotsTree == null) return false;

            foreach (var kv in slotsTree)
            {
                if (kv.Value?.GetValue() is ItemStack stack && stack.StackSize > 0)
                {
                    stack.ResolveBlockOrItem(world);
                    if (stack.Collectible.RequiresTransitionableTicking(world, stack))
                    {
                        return true;
                    }
                }
            }
        }
        catch
        {
        }

        return false;
    }

    public static bool HasTransitionableContents(IWorldAccessor world, ItemStack? stowedStack)
    {
        if (world == null || stowedStack?.Attributes == null) return false;

        ITreeAttribute? bpSlots = stowedStack.Attributes.GetTreeAttribute("backpack")?.GetTreeAttribute("slots");
        if (bpSlots != null)
        {
            foreach (var kv in bpSlots)
            {
                if (kv.Value?.GetValue() is ItemStack stack && stack.StackSize > 0)
                {
                    stack.ResolveBlockOrItem(world);
                    if (stack.Collectible.RequiresTransitionableTicking(world, stack))
                    {
                        return true;
                    }
                }
            }
        }

        byte[]? barrelBytes = CargoFixBridge.GetBarrelTreeBytes(world.Api, stowedStack);
        if (barrelBytes != null && barrelBytes.Length > 0)
        {
            try
            {
                TreeAttribute tree = TreeAttribute.CreateFromBytes(barrelBytes);
                ITreeAttribute? slots = tree.GetTreeAttribute("inventory")?.GetTreeAttribute("slots");
                if (slots != null)
                {
                    foreach (var kv in slots)
                    {
                        if (kv.Value?.GetValue() is ItemStack stack && stack.StackSize > 0)
                        {
                            stack.ResolveBlockOrItem(world);
                            if (stack.Collectible.RequiresTransitionableTicking(world, stack))
                            {
                                return true;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
        }

        return false;
    }

    public static bool TickSuspendedPayloadAmbient(IWorldAccessor world, Vec3d worldPos, CranePayloadData? payload)
    {
        if (world?.Side != EnumAppSide.Server || payload?.AttributesBytes == null || payload.AttributesBytes.Length == 0)
        {
            return false;
        }

        if (!HasTransitionableContents(world, payload))
        {
            return false;
        }

        try
        {
            TreeAttribute tree = TreeAttribute.CreateFromBytes(payload.AttributesBytes);
            ITreeAttribute? slotsTree = tree.GetTreeAttribute("inventory")?.GetTreeAttribute("slots");
            if (slotsTree == null) return false;

            float ambientMul = ComputeAmbientPerishMultiplier(world, worldPos.AsBlockPos);
            var dummyInv = CreateAmbientDummyInventory(world, ambientMul);

            bool anyChanged = false;
            var keys = new System.Collections.Generic.List<string>();
            foreach (var kv in slotsTree) keys.Add(kv.Key);

            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                ItemStack? stack = slotsTree.GetItemstack(key);
                if (stack == null || stack.StackSize <= 0) continue;

                stack.ResolveBlockOrItem(world);
                if (!stack.Collectible.RequiresTransitionableTicking(world, stack)) continue;

                var slot = new DummySlot(stack, dummyInv);
                stack.Collectible.UpdateAndGetTransitionStates(world, slot);
                slotsTree.SetItemstack(key, slot.Itemstack);
                anyChanged = true;
            }

            if (anyChanged)
            {
                payload.AttributesBytes = tree.ToBytes();
            }
            return anyChanged;
        }
        catch
        {
            return false;
        }
    }

    public static bool TickHandCartCargoAmbient(EntityHandCart cart)
    {
        if (cart?.World?.Side != EnumAppSide.Server || !cart.Alive) return false;

        ItemSlot? cargoSlot = cart.GetCargoSlot();
        if (cargoSlot == null || cargoSlot.Empty || cargoSlot.Itemstack == null) return false;

        ItemStack stack = cargoSlot.Itemstack;
        if (!HasTransitionableContents(cart.World, stack)) return false;

        float ambientMul = ComputeAmbientPerishMultiplier(cart.World, cart.Pos.AsBlockPos);
        var dummyInv = CreateAmbientDummyInventory(cart.World, ambientMul);
        bool anyChanged = false;

        ITreeAttribute? bpSlots = stack.Attributes?.GetTreeAttribute("backpack")?.GetTreeAttribute("slots");
        if (bpSlots != null)
        {
            var keys = new System.Collections.Generic.List<string>();
            foreach (var kv in bpSlots) keys.Add(kv.Key);

            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                ItemStack? inner = bpSlots.GetItemstack(key);
                if (inner == null || inner.StackSize <= 0) continue;
                inner.ResolveBlockOrItem(cart.World);
                if (!inner.Collectible.RequiresTransitionableTicking(cart.World, inner)) continue;

                var slot = new DummySlot(inner, dummyInv);
                inner.Collectible.UpdateAndGetTransitionStates(cart.World, slot);
                bpSlots.SetItemstack(key, slot.Itemstack);
                anyChanged = true;
            }
        }

        byte[]? barrelBytes = CargoFixBridge.GetBarrelTreeBytes(cart.World.Api, stack);
        if (barrelBytes != null && barrelBytes.Length > 0)
        {
            try
            {
                TreeAttribute tree = TreeAttribute.CreateFromBytes(barrelBytes);
                ITreeAttribute? slots = tree.GetTreeAttribute("inventory")?.GetTreeAttribute("slots");
                if (slots != null)
                {
                    var keys = new System.Collections.Generic.List<string>();
                    foreach (var kv in slots) keys.Add(kv.Key);

                    bool barrelChanged = false;
                    for (int i = 0; i < keys.Count; i++)
                    {
                        string key = keys[i];
                        ItemStack? inner = slots.GetItemstack(key);
                        if (inner == null || inner.StackSize <= 0) continue;
                        inner.ResolveBlockOrItem(cart.World);
                        if (!inner.Collectible.RequiresTransitionableTicking(cart.World, inner)) continue;

                        var slot = new DummySlot(inner, dummyInv);
                        inner.Collectible.UpdateAndGetTransitionStates(cart.World, slot);
                        slots.SetItemstack(key, slot.Itemstack);
                        barrelChanged = true;
                    }

                    if (barrelChanged)
                    {
                        CargoFixBridge.SaveBarrelTreeToStack(cart.World.Api, stack, tree.ToBytes(), tree.GetBool("sealed"));
                        anyChanged = true;
                    }
                }
            }
            catch
            {
            }
        }

        if (anyChanged)
        {
            cargoSlot.MarkDirty();
            cart.GetAttachableBehavior()?.storeInv();
        }
        return anyChanged;
    }

    private static DummyInventory CreateAmbientDummyInventory(IWorldAccessor world, float ambientPerishMul)
    {
        var inv = new DummyInventory(world.Api);
        inv.OnAcquireTransitionSpeed += (transType, _, baseMul) =>
        {
            if (transType == EnumTransitionType.Perish) return baseMul * ambientPerishMul;
            if (transType == EnumTransitionType.Dry || transType == EnumTransitionType.Melt) return baseMul * 0.25f;
            return baseMul;
        };
        return inv;
    }

    private static float ComputeAmbientPerishMultiplier(IWorldAccessor world, BlockPos pos)
    {
        BlockPos seaPos = pos.Copy();
        seaPos.Y = world.SeaLevel;
        float temp = world.BlockAccessor.GetClimateAt(
            seaPos,
            EnumGetClimateMode.ForSuppliedDate_TemperatureOnly,
            world.Calendar.TotalDays).Temperature;
        return Math.Max(0.1f, Math.Min(2.4f, (float)Math.Pow(3.0, temp / 19.0 - 1.2) - 0.1f));
    }
}
