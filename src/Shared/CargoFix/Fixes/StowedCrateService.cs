using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

/// <summary>
/// Carrier-agnostic server-authoritative item transfer &amp; interaction-help helper for
/// stowed Crates (and Barrels when enabled) on any Entity carrying EntityBehaviorAttachable.
/// </summary>
internal static class StowedCrateService
{
    public static bool IsCrateStackEmpty(ItemStack? stack)
    {
        ITreeAttribute? bpSlots = stack?.Attributes?.GetTreeAttribute("backpack")?.GetTreeAttribute("slots");
        if (bpSlots == null) return true;

        foreach (var kv in bpSlots)
        {
            if (kv.Value?.GetValue() is ItemStack inner && inner.StackSize > 0)
            {
                return false;
            }
        }
        return true;
    }

    public static bool HandleCrateInteract(ICoreServerAPI sapi, IServerPlayer fromPlayer, StowedCrateInteractPacket packet)
    {
        if (sapi?.World == null || fromPlayer?.Entity == null) return false;

        Entity? entity = sapi.World.GetEntityById(packet.EntityId);
        if (entity == null || !entity.Alive) return false;
        if (!entity.HasBehavior<EntityBehaviorAttachable>()) return false;
        if (entity.Pos.XYZ.DistanceTo(fromPlayer.Entity.Pos.XYZ) > 5.5) return false;

        if (!sapi.World.Claims.TryAccess(fromPlayer, entity.Pos.AsBlockPos, EnumBlockAccessFlags.Use))
        {
            return false;
        }

        var ownable = entity.GetBehavior<EntityBehaviorOwnable>();
        if (ownable != null && !ownable.IsOwner(fromPlayer.Entity))
        {
            return false;
        }

        return TryTransferCrateItems(
            sapi,
            entity,
            packet.SlotIndex,
            fromPlayer.InventoryManager?.ActiveHotbarSlot,
            fromPlayer,
            packet.Put,
            packet.Bulk);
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
        if (sapi?.World == null || entity == null || !entity.Alive) return false;

        EntityBehaviorAttachable? attachable = entity.GetBehavior<EntityBehaviorAttachable>();
        if (attachable == null || slotIndex < 0 || slotIndex >= attachable.Inventory.Count) return false;

        ItemSlot bagSlot = attachable.Inventory[slotIndex];
        if (bagSlot.Empty || bagSlot.Itemstack?.Block is not BlockCrate crate) return false;

        var heldBag = crate.GetCollectibleBehavior(typeof(CollectibleBehaviorHeldBag), true) as CollectibleBehaviorHeldBag;
        if (heldBag == null) return false;

        AttachedContainerWorkspace ws = heldBag.getOrCreateContainerWorkspace(slotIndex, entity, attachable.storeInv);
        if (ws == null || !ws.TryLoadInv(bagSlot, slotIndex, entity) || ws.WrapperInv == null)
        {
            return false;
        }

        ItemSlot? ownSlot = ws.WrapperInv.FirstNonEmptySlot;
        bool moved = false;
        ItemStack? movedSoundStack = null;

        if (!put)
        {
            if (ownSlot == null || ownSlot.Empty) return false;

            ItemStack taken = bulk ? ownSlot.TakeOutWhole() : ownSlot.TakeOut(1);
            if (taken == null || taken.StackSize <= 0) return false;

            int takenCount = taken.StackSize;
            movedSoundStack = taken.Clone();

            if (player?.InventoryManager != null)
            {
                if (!player.InventoryManager.TryGiveItemstack(taken, true))
                {
                    sapi.World.SpawnItemEntity(taken, entity.Pos.XYZ.AddCopy(0, 0.7, 0));
                }
            }
            else if (fallbackReceiveSlot != null)
            {
                if (fallbackReceiveSlot.Empty)
                {
                    fallbackReceiveSlot.Itemstack = taken;
                    fallbackReceiveSlot.MarkDirty();
                }
                else
                {
                    new DummySlot(taken).TryPutInto(sapi.World, fallbackReceiveSlot, taken.StackSize);
                    fallbackReceiveSlot.MarkDirty();
                }
            }
            else
            {
                sapi.World.SpawnItemEntity(taken, entity.Pos.XYZ.AddCopy(0, 0.7, 0));
            }

            if (ownSlot is ItemSlotBagContent bagContent)
            {
                ws.BagInventory?.SaveSlotIntoBag(bagContent);
            }
            ownSlot.MarkDirty();

            sapi.World.Logger.Audit(
                "{0} Took {1}x{2} from stowed Crate on {3} at {4}.",
                player?.PlayerName ?? "CargoFix",
                takenCount,
                movedSoundStack.Collectible?.Code,
                entity.Code,
                entity.Pos.AsBlockPos);

            moved = true;
        }
        else
        {
            if (hotbarSlot == null || hotbarSlot.Empty || hotbarSlot.Itemstack == null) return false;

            string type = bagSlot.Itemstack.Attributes?.GetString("type", crate.Props?.DefaultType ?? "wood-aged")
                ?? (crate.Props?.DefaultType ?? "wood-aged");
            if (crate.Props?[type]?.RetrieveOnly == true) return false;

            int quantity = bulk ? hotbarSlot.StackSize : 1;
            if (ownSlot == null)
            {
                if (hotbarSlot.TryPutInto(sapi.World, ws.WrapperInv[0], quantity) > 0)
                {
                    movedSoundStack = ws.WrapperInv[0].Itemstack?.Clone();
                    if (ws.WrapperInv[0] is ItemSlotBagContent bagContent)
                    {
                        ws.BagInventory?.SaveSlotIntoBag(bagContent);
                    }
                    ws.WrapperInv[0].MarkDirty();
                    moved = true;
                }
            }
            else if (hotbarSlot.Itemstack.Equals(sapi.World, ownSlot.Itemstack, GlobalConstants.IgnoredStackAttributes))
            {
                var skipSlots = new List<ItemSlot>();
                while (hotbarSlot.StackSize > 0 && skipSlots.Count < ws.WrapperInv.Count)
                {
                    WeightedSlot wslot = ws.WrapperInv.GetBestSuitedSlot(hotbarSlot, null, skipSlots);
                    if (wslot.slot == null) break;

                    int putQty = bulk ? hotbarSlot.StackSize : 1;
                    if (hotbarSlot.TryPutInto(sapi.World, wslot.slot, putQty) > 0)
                    {
                        movedSoundStack = wslot.slot.Itemstack?.Clone();
                        if (wslot.slot is ItemSlotBagContent bagContent)
                        {
                            ws.BagInventory?.SaveSlotIntoBag(bagContent);
                        }
                        wslot.slot.MarkDirty();
                        moved = true;
                        if (!bulk) break;
                    }

                    skipSlots.Add(wslot.slot);
                }
            }

            if (moved)
            {
                hotbarSlot.MarkDirty();
                sapi.World.Logger.Audit(
                    "{0} Put {1}x{2} into stowed Crate on {3} at {4}.",
                    player?.PlayerName ?? "CargoFix",
                    movedSoundStack?.StackSize ?? quantity,
                    movedSoundStack?.Collectible?.Code,
                    entity.Code,
                    entity.Pos.AsBlockPos);
            }
        }

        if (!moved) return false;

        AssetLocation sound = movedSoundStack?.Block?.Sounds?.Place.Location ?? new AssetLocation("game:sounds/player/build");
        sapi.World.PlaySoundAt(sound, entity, null, true, 16f);

        bagSlot.MarkDirty();
        attachable.storeInv();
        entity.MarkShapeModified();
        sapi.World.BlockAccessor.GetChunkAtBlockPos(entity.Pos.AsBlockPos)?.MarkModified();
        return true;
    }

    public static WorldInteraction[] FilterOutDetachInteractions(WorldInteraction[]? interactions)
    {
        if (interactions == null || interactions.Length == 0)
        {
            return Array.Empty<WorldInteraction>();
        }

        var filtered = new List<WorldInteraction>(interactions.Length);
        for (int i = 0; i < interactions.Length; i++)
        {
            WorldInteraction? wi = interactions[i];
            if (wi == null || string.Equals(wi.ActionLangCode, "attachableentity-detach", StringComparison.Ordinal))
            {
                continue;
            }
            filtered.Add(wi);
        }

        return filtered.ToArray();
    }

    public static WorldInteraction[]? TryGetStowedInteractionHelp(
        IClientWorldAccessor world,
        ItemSlot slot,
        bool includeDetachWhenEmpty,
        bool includeBarrels)
    {
        if (world?.Api == null || slot == null || slot.Empty || slot.Itemstack?.Block == null)
        {
            return null;
        }

        if (slot.Itemstack.Block is BlockCrate)
        {
            var list = new List<WorldInteraction>
            {
                new()
                {
                    ActionLangCode = "blockhelp-crate-add",
                    MouseButton = EnumMouseButton.Right,
                    HotKeyCode = "shift"
                },
                new()
                {
                    ActionLangCode = "blockhelp-crate-addall",
                    MouseButton = EnumMouseButton.Right,
                    HotKeyCodes = new[] { "shift", "ctrl" }
                }
            };

            if (!IsCrateStackEmpty(slot.Itemstack))
            {
                list.Add(new WorldInteraction
                {
                    ActionLangCode = "blockhelp-crate-remove",
                    MouseButton = EnumMouseButton.Right
                });
                list.Add(new WorldInteraction
                {
                    ActionLangCode = "blockhelp-crate-removeall",
                    MouseButton = EnumMouseButton.Right,
                    HotKeyCode = "ctrl"
                });
            }
            else if (includeDetachWhenEmpty)
            {
                list.Add(new WorldInteraction
                {
                    ActionLangCode = "attachableentity-detach",
                    HotKeyCode = "ctrl",
                    RequireFreeHand = true,
                    MouseButton = EnumMouseButton.Right
                });
            }

            return list.ToArray();
        }

        if (includeBarrels && slot.Itemstack.Block is BlockBarrel)
        {
            if (slot.Itemstack.Attributes.GetBool("sealed"))
            {
                return Array.Empty<WorldInteraction>();
            }

            string openLangCode = Lang.HasTranslation("cargofix:entityhelp-barrel-open", false)
                ? "cargofix:entityhelp-barrel-open"
                : (Lang.HasTranslation("mechanica:entityhelp-barrel-open", false)
                    ? "mechanica:entityhelp-barrel-open"
                    : "blockhelp-open");

            ItemStack[] liquidStacks = GetCachedLiquidContainerStacks(world.Api);
            var list = new List<WorldInteraction>
            {
                new()
                {
                    ActionLangCode = openLangCode,
                    MouseButton = EnumMouseButton.Right
                },
                new()
                {
                    ActionLangCode = "blockhelp-bucket-rightclick",
                    MouseButton = EnumMouseButton.Right,
                    Itemstacks = liquidStacks,
                    GetMatchingStacks = (wi, bs, es) => liquidStacks
                }
            };

            if (includeDetachWhenEmpty && !CollectibleBehaviorBoatableBarrel.HasStoredContentsOrSealed(slot.Itemstack))
            {
                list.Add(new WorldInteraction
                {
                    ActionLangCode = "attachableentity-detach",
                    HotKeyCode = "ctrl",
                    RequireFreeHand = true,
                    MouseButton = EnumMouseButton.Right
                });
            }

            return list.ToArray();
        }

        return null;
    }

    private static ItemStack[] GetCachedLiquidContainerStacks(ICoreAPI api)
    {
        return ObjectCacheUtil.GetOrCreate(api, "oha-cargofix-interactionhelp-liquidcontainers", () =>
        {
            var list = new List<ItemStack>();
            ICoreClientAPI? capi = api as ICoreClientAPI;
            foreach (CollectibleObject obj in api.World.Collectibles)
            {
                if (obj is ILiquidSource li && li.AllowHeldLiquidTransfer)
                {
                    List<ItemStack>? hb = capi != null ? obj.GetHandBookStacks(capi) : null;
                    if (hb != null && hb.Count > 0)
                    {
                        list.AddRange(hb);
                    }
                    else
                    {
                        list.Add(new ItemStack(obj));
                    }
                }
            }
            return list.ToArray();
        });
    }
}
