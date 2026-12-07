using System;
using System.Collections.Generic;
using System.Text;
using Mechanica.EmbeddedCargoFix;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace Mechanica.Payload;

/// <summary>
/// Cross-assembly safe bridge from Mechanica to whichever host (CargoFix or Mechanica)
/// won the CargoFix election in api.ObjectCache["oha.cargofix.activeRuntime"].
/// </summary>
internal static class CargoFixBridge
{
    private static Dictionary<string, object>? GetActiveMap(ICoreAPI? api)
    {
        if (api?.ObjectCache == null) return null;
        return api.ObjectCache.TryGetValue(CargoFixConstants.ObjectCacheActiveRuntimeKey, out object? obj)
            ? obj as Dictionary<string, object>
            : null;
    }

    public static bool IsCrateStackEmpty(ICoreAPI? api, ItemStack? stack)
    {
        if (GetActiveMap(api)?.TryGetValue("isCrateStackEmpty", out object? fnObj) == true
            && fnObj is System.Func<ItemStack?, bool> fn)
        {
            return fn(stack);
        }

        return StowedCrateService.IsCrateStackEmpty(stack);
    }

    public static bool TryTransferCrateItems(
        ICoreServerAPI sapi,
        Entity entity,
        int slotIndex,
        ItemSlot? hotbarSlot,
        IPlayer? player,
        bool put,
        bool bulk,
        ItemSlot? fallbackReceiveSlot = null)
    {
        if (GetActiveMap(sapi)?.TryGetValue("tryTransferCrateItems", out object? fnObj) == true
            && fnObj is System.Func<ICoreServerAPI, Entity, int, ItemSlot?, IPlayer?, bool, bool, ItemSlot?, bool> fn)
        {
            return fn(sapi, entity, slotIndex, hotbarSlot, player, put, bulk, fallbackReceiveSlot);
        }

        return StowedCrateService.TryTransferCrateItems(sapi, entity, slotIndex, hotbarSlot, player, put, bulk, fallbackReceiveSlot);
    }

    public static WorldInteraction[]? TryGetStowedInteractionHelp(
        IClientWorldAccessor world,
        ItemSlot slot,
        bool includeDetachWhenEmpty)
    {
        if (GetActiveMap(world?.Api)?.TryGetValue("tryGetStowedInteractionHelp", out object? fnObj) == true
            && fnObj is System.Func<IClientWorldAccessor, ItemSlot, bool, WorldInteraction[]?> fn)
        {
            return fn(world!, slot, includeDetachWhenEmpty);
        }

        return StowedCrateService.TryGetStowedInteractionHelp(world!, slot, includeDetachWhenEmpty, includeBarrels: true);
    }

    public static void CloseBarrelSessions(IWorldAccessor? world, Entity? entity, int slotIndex)
    {
        if (GetActiveMap(world?.Api)?.TryGetValue("closeBarrelSessions", out object? fnObj) == true
            && fnObj is System.Func<IWorldAccessor?, Entity?, int, bool> fn)
        {
            fn(world, entity, slotIndex);
        }
    }

    public static bool TickBarrelSlot(
        IWorldAccessor world,
        Entity entity,
        int slotIndex,
        ItemSlot barrelSlot,
        bool saveVehicle = true)
    {
        if (GetActiveMap(world?.Api)?.TryGetValue("tickBarrelSlot", out object? fnObj) == true
            && fnObj is System.Func<IWorldAccessor, Entity, int, ItemSlot, bool, bool> fn)
        {
            return fn(world, entity, slotIndex, barrelSlot, saveVehicle);
        }
        return false;
    }

    public static void TickVehicleBarrels(Entity entity)
    {
        if (GetActiveMap(entity?.Api)?.TryGetValue("tickVehicleBarrels", out object? fnObj) == true
            && fnObj is Action<Entity> fn)
        {
            fn(entity);
        }
    }

    public static bool HasBarrelContentsOrSealed(ICoreAPI? api, ItemStack? stack)
    {
        if (GetActiveMap(api)?.TryGetValue("hasBarrelContentsOrSealed", out object? fnObj) == true
            && fnObj is System.Func<ItemStack?, bool> fn)
        {
            return fn(stack);
        }
        return CollectibleBehaviorBoatableBarrel.HasStoredContentsOrSealed(stack);
    }

    public static void AppendBarrelInfoText(ICoreAPI? api, IWorldAccessor? world, ItemStack? barrelStack, StringBuilder sb)
    {
        if (GetActiveMap(api)?.TryGetValue("appendBarrelInfoText", out object? fnObj) == true
            && fnObj is Action<ICoreAPI?, IWorldAccessor?, ItemStack?, StringBuilder> fn)
        {
            fn(api, world, barrelStack, sb);
            return;
        }
        StowedBarrelService.AppendBarrelInfoText(api, world, barrelStack, sb);
    }

    public static byte[]? GetBarrelTreeBytes(ICoreAPI? api, ItemStack? stack)
    {
        if (GetActiveMap(api)?.TryGetValue("getBarrelTreeBytes", out object? fnObj) == true
            && fnObj is System.Func<ItemStack?, byte[]?> fn)
        {
            return fn(stack);
        }
        return StowedBarrelService.GetBarrelTreeBytes(stack);
    }

    public static void SaveBarrelTreeToStack(ICoreAPI? api, ItemStack stack, byte[] bytes, bool isSealed)
    {
        if (GetActiveMap(api)?.TryGetValue("saveBarrelTreeToStack", out object? fnObj) == true
            && fnObj is Action<ItemStack, byte[], bool> fn)
        {
            fn(stack, bytes, isSealed);
            return;
        }
        stack.Attributes.SetBytes(CargoFixConstants.BarrelTreeAttributeKey, bytes);
        stack.Attributes.RemoveAttribute(CargoFixConstants.LegacyBarrelTreeAttributeKey);
        stack.Attributes.SetBool("sealed", isSealed);
    }

    public static void EjectStowedBarrelOnDeath(IWorldAccessor world, ItemSlot barrelSlot, Entity carrier)
    {
        if (GetActiveMap(world?.Api)?.TryGetValue("ejectStowedBarrelOnDeath", out object? fnObj) == true
            && fnObj is Action<IWorldAccessor, ItemSlot, Entity> fn)
        {
            fn(world!, barrelSlot, carrier);
            return;
        }
        StowedBarrelService.EjectStowedBarrelOnCarrierDeath(world, barrelSlot, carrier);
    }

    public static bool TryHandleBarrelLiquidWithSlot(
        ICoreServerAPI sapi,
        Entity entity,
        int slotIndex,
        ItemSlot? hotbarSlot,
        EntityAgent actingEntity,
        IPlayer? player,
        bool shiftKey,
        bool ctrlKey)
    {
        if (GetActiveMap(sapi)?.TryGetValue("tryHandleBarrelLiquidWithSlot", out object? fnObj) == true
            && fnObj is System.Func<ICoreServerAPI, Entity, int, ItemSlot?, EntityAgent, IPlayer?, bool, bool, bool> fn)
        {
            return fn(sapi, entity, slotIndex, hotbarSlot, actingEntity, player, shiftKey, ctrlKey);
        }
        return false;
    }

    public static void SendStowedCrateInteract(ICoreAPI? api, long entityId, int slotIndex, bool put, bool bulk)
    {
        if (GetActiveMap(api)?.TryGetValue("sendStowedCrateInteract", out object? fnObj) == true
            && fnObj is Action<long, int, bool, bool> fn)
        {
            fn(entityId, slotIndex, put, bulk);
        }
    }

    public static void RegisterInputSuppressor(ICoreAPI api, System.Func<EntityPlayer, Entity, int, bool> suppressor)
    {
        if (!api.ObjectCache.TryGetValue(CargoFixConstants.ObjectCacheInputSuppressorsKey, out object? obj)
            || obj is not List<System.Func<EntityPlayer, Entity, int, bool>> list)
        {
            list = new List<System.Func<EntityPlayer, Entity, int, bool>>();
            api.ObjectCache[CargoFixConstants.ObjectCacheInputSuppressorsKey] = list;
        }
        list.Add(suppressor);
    }
}
