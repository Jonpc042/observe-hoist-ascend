using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

/// <summary>
/// Intercepts client right-click interactions on stowed Crates (and Barrels when enabled)
/// inside any Carrier's Cargo Slots BEFORE held-item eating/drinking/use runs, fixing
/// Shift+RMB edible collisions, Ctrl+Sprint bulk bugs, and stowed Barrel GUIs.
/// </summary>
internal sealed class StowedContainerInputHandler
{
    private readonly ICoreClientAPI capi;
    private readonly CargoFixRuntime runtime;
    private long tickListenerId;
    private bool prevRightMouseDown;
    private bool disposed;

    private static GuiDialogStowedBarrel? activeBarrelDialog;

    public StowedContainerInputHandler(ICoreClientAPI capi, CargoFixRuntime runtime)
    {
        this.capi = capi;
        this.runtime = runtime;
    }

    public void Register()
    {
        capi.Input.InWorldAction += OnInWorldAction;
        tickListenerId = capi.Event.RegisterGameTickListener(OnClientTick, 40);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;

        capi.Input.InWorldAction -= OnInWorldAction;
        if (tickListenerId != 0)
        {
            capi.Event.UnregisterGameTickListener(tickListenerId);
            tickListenerId = 0;
        }

        if (activeBarrelDialog != null)
        {
            if (activeBarrelDialog.IsOpened()) activeBarrelDialog.TryClose();
            activeBarrelDialog.Dispose();
            activeBarrelDialog = null;
        }
    }

    public static void ToggleBarrelGui(ICoreClientAPI capi, CargoFixRuntime runtime, Entity entity, int slotIndex)
    {
        if (entity == null || !entity.Alive) return;
        EntityBehaviorAttachable? attachable = entity.GetBehavior<EntityBehaviorAttachable>();
        if (attachable == null || slotIndex < 0 || slotIndex >= attachable.Inventory.Count) return;

        ItemSlot slot = attachable.Inventory[slotIndex];
        if (slot.Empty || slot.Itemstack?.Block is not BlockBarrel) return;
        if (slot.Itemstack.Attributes.GetBool("sealed")) return;

        if (activeBarrelDialog != null && activeBarrelDialog.IsOpened())
        {
            bool same = activeBarrelDialog.EntityId == entity.EntityId && activeBarrelDialog.SlotIndex == slotIndex;
            activeBarrelDialog.TryClose();
            activeBarrelDialog.Dispose();
            activeBarrelDialog = null;
            if (same) return;
        }

        activeBarrelDialog?.Dispose();
        activeBarrelDialog = new GuiDialogStowedBarrel(capi, runtime, entity, slotIndex, slot.Itemstack);
        activeBarrelDialog.TryOpen();
    }

    public static void CloseBarrelGuiIfMatching(long entityId, int slotIndex)
    {
        if (activeBarrelDialog == null) return;
        if (activeBarrelDialog.EntityId != entityId || activeBarrelDialog.SlotIndex != slotIndex) return;

        if (activeBarrelDialog.IsOpened())
        {
            activeBarrelDialog.TryClose();
        }
        activeBarrelDialog.Dispose();
        activeBarrelDialog = null;
    }

    private void OnClientTick(float _)
    {
        if (prevRightMouseDown && !capi.Input.MouseButton.Right && !capi.Input.InWorldMouseButton.Right)
        {
            prevRightMouseDown = false;
        }
    }

    private bool IsSuppressedByHostHook(EntityPlayer player, Entity targetEntity, int slotIndex)
    {
        if (capi.ObjectCache.TryGetValue(CargoFixConstants.ObjectCacheInputSuppressorsKey, out object? obj)
            && obj is List<System.Func<EntityPlayer, Entity, int, bool>> suppressors)
        {
            for (int i = 0; i < suppressors.Count; i++)
            {
                if (suppressors[i](player, targetEntity, slotIndex))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private void OnInWorldAction(EnumEntityAction action, bool on, ref EnumHandling handled)
    {
        if (action != EnumEntityAction.RightMouseDown && action != EnumEntityAction.InWorldRightMouseDown)
        {
            return;
        }

        if (!on)
        {
            prevRightMouseDown = false;
            return;
        }

        if (!capi.Input.MouseGrabbed || capi.IsGamePaused) return;
        EntityPlayer? player = capi.World?.Player?.Entity;
        if (player == null) return;

        EntitySelection? es = capi.World?.Player?.CurrentEntitySelection;
        if (es?.Entity == null || !es.Entity.Alive || es.SelectionBoxIndex <= 0) return;
        if (!es.Entity.HasBehavior<EntityBehaviorAttachable>()) return;
        if (es.Entity.Pos.XYZ.DistanceTo(player.Pos.XYZ) > 5.2) return;

        if (!AttachableSlotHelper.TryResolveAttachableSlot(es.Entity, es.SelectionBoxIndex, out int slotIndex, out ItemSlot? targetSlot, out _)
            || targetSlot == null
            || targetSlot.Empty
            || targetSlot.Itemstack?.Block == null)
        {
            return;
        }

        if (IsSuppressedByHostHook(player, es.Entity, slotIndex))
        {
            return;
        }

        EntityControls controls = player.MountedOn?.Controls ?? player.Controls;
        ItemSlot? activeHotbar = capi.World?.Player?.InventoryManager?.ActiveHotbarSlot;
        bool handEmpty = activeHotbar == null || activeHotbar.Empty;

        if (runtime.Election.EnableStowedCrateControlFixes && targetSlot.Itemstack.Block is BlockCrate)
        {
            bool put = controls.ShiftKey;
            bool bulk = controls.CtrlKey;
            bool crateEmpty = StowedCrateService.IsCrateStackEmpty(targetSlot.Itemstack);

            if (put && !handEmpty)
            {
                handled = EnumHandling.PreventDefault;
                TriggerClickOnce(() =>
                {
                    runtime.Network.SendStowedCrateInteractToServer(new StowedCrateInteractPacket
                    {
                        EntityId = es.Entity.EntityId,
                        SlotIndex = slotIndex,
                        Put = true,
                        Bulk = bulk
                    });
                    capi.World?.Player?.TriggerFpAnimation(EnumHandInteract.HeldItemInteract);
                });
                return;
            }

            if (!put && !crateEmpty)
            {
                handled = EnumHandling.PreventDefault;
                TriggerClickOnce(() =>
                {
                    runtime.Network.SendStowedCrateInteractToServer(new StowedCrateInteractPacket
                    {
                        EntityId = es.Entity.EntityId,
                        SlotIndex = slotIndex,
                        Put = false,
                        Bulk = bulk
                    });
                    capi.World?.Player?.TriggerFpAnimation(EnumHandInteract.HeldItemInteract);
                });
            }
            return;
        }

        if (runtime.Election.EnableBoatableBarrels && targetSlot.Itemstack.Block is BlockBarrel)
        {
            bool isSealed = targetSlot.Itemstack.Attributes.GetBool("sealed");
            bool holdingLiquidTool = !handEmpty
                && activeHotbar!.Itemstack?.Collectible is ILiquidInterface li
                && li.AllowHeldLiquidTransfer;

            if (holdingLiquidTool)
            {
                handled = EnumHandling.PreventDefault;
                if (!isSealed)
                {
                    bool shiftKey = controls.ShiftKey;
                    bool ctrlKey = controls.CtrlKey;
                    TriggerClickOnce(() =>
                    {
                        runtime.Network.SendStowedBarrelLiquidToServer(new StowedBarrelLiquidPacket
                        {
                            EntityId = es.Entity.EntityId,
                            SlotIndex = slotIndex,
                            ShiftKey = shiftKey,
                            CtrlKey = ctrlKey
                        });
                    });
                }
                return;
            }

            if (!controls.CtrlKey && !controls.ShiftKey)
            {
                handled = EnumHandling.PreventDefault;
                if (!isSealed)
                {
                    TriggerClickOnce(() => ToggleBarrelGui(capi, runtime, es.Entity, slotIndex));
                }
            }
        }
    }

    private void TriggerClickOnce(Action action)
    {
        if (prevRightMouseDown) return;
        prevRightMouseDown = true;
        action();
    }
}
