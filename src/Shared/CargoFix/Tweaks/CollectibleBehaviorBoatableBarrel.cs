using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

/// <summary>
/// Dynamically attached to game:barrel in AssetsFinalize when EnableBoatableBarrels is active.
/// Enables placing Barrels into Carrier Cargo Slots, in-slot liquid transfers, interactive GUI,
/// sealed recipe auto-unseal, and safe unpacking on Carrier death.
/// </summary>
public sealed class CollectibleBehaviorBoatableBarrel : CollectibleBehavior, IAttachableToEntity, IAttachedInteractions
{
    private ICoreAPI? api;
    private readonly CargoFixRuntime? boundRuntime;

    public CollectibleBehaviorBoatableBarrel(CollectibleObject collObj) : base(collObj)
    {
    }

    internal CollectibleBehaviorBoatableBarrel(CollectibleObject collObj, CargoFixRuntime runtime) : base(collObj)
    {
        boundRuntime = runtime;
    }

    public override void OnLoaded(ICoreAPI api)
    {
        base.OnLoaded(api);
        this.api = api;
    }

    private CargoFixRuntime? ResolveRuntime(ICoreAPI? fallbackApi)
    {
        return boundRuntime ?? CargoFixRuntime.GetActiveRuntime(fallbackApi ?? api);
    }

    public bool IsAttachable(Entity toEntity, ItemStack itemStack)
    {
        return toEntity is not EntityPlayer;
    }

    public string GetCategoryCode(ItemStack stack) => "barrel";

    public CompositeShape GetAttachedShape(ItemStack stack, string slotCode)
    {
        bool isSealed = stack?.Attributes?.GetBool("sealed") == true;
        return new CompositeShape
        {
            Base = AssetLocation.Create(isSealed ? "block/wood/barrel/closed" : "block/wood/barrel/empty")
        };
    }

    public void CollectTextures(ItemStack stack, Shape shape, string texturePrefixCode, Dictionary<string, CompositeTexture> intoDict)
    {
        if (shape?.Textures != null)
        {
            foreach (var val in shape.Textures)
            {
                intoDict[texturePrefixCode + val.Key] = new CompositeTexture(val.Value);
            }
        }

        if (collObj is Block block && block.Textures != null)
        {
            foreach (var val in block.Textures)
            {
                intoDict[texturePrefixCode + val.Key] = val.Value;
            }
        }
    }

    public string[]? GetDisableElements(ItemStack stack) => null;

    public string[]? GetKeepElements(ItemStack stack) => null;

    public string GetTexturePrefixCode(ItemStack stack)
    {
        bool isSealed = stack?.Attributes?.GetBool("sealed") == true;
        return $"{collObj.Code.ToShortString()}-{(isSealed ? "sealed" : "open")}-";
    }

    public int RequiresBehindSlots { get; set; }

    public void OnAttached(ItemSlot itemslot, int slotIndex, Entity toEntity, EntityAgent byEntity)
    {
    }

    public void OnDetached(ItemSlot itemslot, int slotIndex, Entity fromEntity, EntityAgent byEntity)
    {
        if (fromEntity?.World != null)
        {
            ResolveRuntime(fromEntity.Api)?.Barrels.CloseSessionsForSlot(fromEntity.World, fromEntity, slotIndex);
        }
    }

    public bool OnTryAttach(ItemSlot itemslot, int slotIndex, Entity toEntity)
    {
        return toEntity is not EntityPlayer;
    }

    public bool OnTryDetach(ItemSlot itemslot, int slotIndex, Entity toEntity)
    {
        return !HasStoredContentsOrSealed(itemslot?.Itemstack);
    }

    public static bool HasStoredContentsOrSealed(ItemStack? stack)
    {
        if (stack?.Attributes == null) return false;
        if (stack.Attributes.GetBool("sealed")) return true;

        byte[]? treeBytes = StowedBarrelService.GetBarrelTreeBytes(stack);
        if (treeBytes == null || treeBytes.Length == 0) return false;

        try
        {
            TreeAttribute tree = TreeAttribute.CreateFromBytes(treeBytes);
            if (tree.GetBool("sealed")) return true;
            ITreeAttribute? slotsTree = tree.GetTreeAttribute("inventory")?.GetTreeAttribute("slots");
            if (slotsTree != null)
            {
                foreach (var val in slotsTree)
                {
                    if (val.Value?.GetValue() is ItemStack content && content.StackSize > 0)
                    {
                        return true;
                    }
                }
            }
        }
        catch
        {
            return true;
        }

        return false;
    }

    public void OnInteract(
        ItemSlot itemslot,
        int slotIndex,
        Entity onEntity,
        EntityAgent byEntity,
        Vec3d hitPosition,
        EnumInteractMode mode,
        ref EnumHandling handled,
        Action onRequireSave)
    {
        EntityControls controls = byEntity.MountedOn?.Controls ?? byEntity.Controls;
        if (mode != EnumInteractMode.Interact || controls.CtrlKey)
        {
            return;
        }

        CargoFixRuntime? rt = ResolveRuntime(onEntity?.Api);
        if (onEntity?.World?.Side == EnumAppSide.Server && itemslot?.Itemstack?.Attributes?.GetBool("sealed") == true)
        {
            rt?.Barrels.TickBarrelSlot(onEntity.World, onEntity, slotIndex, itemslot, saveVehicle: true);
        }

        bool isSealed = itemslot?.Itemstack?.Attributes?.GetBool("sealed") == true;
        ItemSlot? heldSlot = byEntity.RightHandItemSlot;
        bool holdingLiquidContainer = heldSlot != null
            && !heldSlot.Empty
            && heldSlot.Itemstack?.Collectible is ILiquidInterface liq
            && liq.AllowHeldLiquidTransfer;

        handled = EnumHandling.PreventDefault;
        if (isSealed) return;

        if (holdingLiquidContainer)
        {
            if ((api ?? onEntity?.Api) is ICoreServerAPI sapi && (byEntity as EntityPlayer)?.Player is IServerPlayer splr)
            {
                rt?.Barrels.TryHandleLiquidInteract(sapi, splr, onEntity!, slotIndex, controls.ShiftKey, controls.CtrlKey);
            }
            return;
        }

        if (!controls.ShiftKey
            && (api ?? onEntity?.Api) is ICoreClientAPI capi
            && byEntity == capi.World?.Player?.Entity
            && rt != null)
        {
            StowedContainerInputHandler.ToggleBarrelGui(capi, rt, onEntity!, slotIndex);
        }
    }

    public void OnEntityDespawn(ItemSlot itemslot, int slotIndex, Entity onEntity, EntityDespawnData despawn)
    {
        if (onEntity?.World != null)
        {
            ResolveRuntime(onEntity.Api)?.Barrels.CloseSessionsForSlot(onEntity.World, onEntity, slotIndex);
            if (despawn?.Reason == EnumDespawnReason.Death)
            {
                StowedBarrelService.EjectStowedBarrelOnCarrierDeath(onEntity.World, itemslot, onEntity);
            }
        }
    }

    public void OnEntityDeath(ItemSlot itemslot, int slotIndex, Entity onEntity, DamageSource damageSourceForDeath)
    {
        if (onEntity?.World != null)
        {
            ResolveRuntime(onEntity.Api)?.Barrels.CloseSessionsForSlot(onEntity.World, onEntity, slotIndex);
            StowedBarrelService.EjectStowedBarrelOnCarrierDeath(onEntity.World, itemslot, onEntity);
        }
    }

    public void OnReceivedClientPacket(
        ItemSlot itemslot,
        int slotIndex,
        Entity onEntity,
        IServerPlayer player,
        int packetid,
        byte[] data,
        ref EnumHandling handled,
        Action onRequireSave)
    {
        if ((api ?? onEntity?.Api) is ICoreServerAPI sapi)
        {
            ResolveRuntime(sapi)?.Barrels.HandleInventoryPacket(
                sapi,
                player,
                onEntity,
                slotIndex,
                packetid,
                data,
                ref handled,
                onRequireSave);
        }
    }
}
