using System;
using System.Collections.Generic;
using System.Text;
using Mechanica.Cargo;
using Mechanica.Core;
using Mechanica.Entities;
using Mechanica.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Mechanica.Items;

/// <summary>
/// Staged Sailboat Davit Crane item (stage0 -> stage1 -> stage2).
/// Only stage0 attaches to empty Sailboat storage slots (rejected on Hand Carts);
/// stage1 and stage2 are semi-permanent modifications built in-boat and dismantled lossily with a Saw.
/// Only stage2 defines seatConfig in JSON so the winch seat mounts exclusively once built.
/// </summary>
public class ItemSailboatDavit : Item, IAttachableToEntity, IWearableShapeSupplier, IAttachedInteractions
{
    public int Stage => Variant.TryGetValue("stage", out string? s) switch
    {
        true when s == "stage1" => 1,
        true when s == "stage2" => 2,
        _ => 0
    };

    public bool IsAttachable(Entity toEntity, ItemStack itemStack)
    {
        return toEntity is EntityBoat;
    }

    public string GetCategoryCode(ItemStack stack) => "davit";

    public CompositeShape? GetAttachedShape(ItemStack stack, string slotCode) => null;

    public Shape? GetShape(ItemStack stack, Entity forEntity, string texturePrefixCode)
    {
        string shapeName = Stage switch
        {
            1 => "mast",
            2 => "mast",
            _ => "base"
        };
        AssetLocation loc = new(ModConstants.ModId, $"shapes/entity/davit/{shapeName}.json");
        Shape? shape = Vintagestory.API.Common.Shape.TryGet(forEntity.World.Api, loc);
        if (shape == null) return null;

        shape = shape.Clone();
        if (Stage == 1)
        {
            shape.RemoveElementByName("DavitWinchDrum");
            shape.RemoveElementByName("DavitWinchCrank");
        }
        shape.SubclassForStepParenting(texturePrefixCode, 0);
        shape.ResolveReferences(forEntity.World.Logger, loc);
        return shape;
    }

    public void CollectTextures(ItemStack stack, Shape shape, string texturePrefixCode, Dictionary<string, CompositeTexture> intoDict)
    {
        if (shape?.Textures == null) return;
        foreach (var val in shape.Textures)
        {
            if (Textures != null && Textures.TryGetValue(val.Key, out CompositeTexture? itemTex))
            {
                intoDict[texturePrefixCode + val.Key] = itemTex;
            }
            else
            {
                var ct = new CompositeTexture(val.Value);
                if (api?.Assets != null)
                {
                    ct.Bake(api.Assets);
                }
                intoDict[texturePrefixCode + val.Key] = ct;
            }
        }
    }

    public string[]? GetDisableElements(ItemStack stack) => null;

    public string[]? GetKeepElements(ItemStack stack) => null;

    public string GetTexturePrefixCode(ItemStack stack) => Code.ToShortString() + "-";

    public int RequiresBehindSlots { get; set; }

    public void OnAttached(ItemSlot itemslot, int slotIndex, Entity toEntity, EntityAgent byEntity)
    {
        toEntity.GetBehavior<EntityBehaviorSailboatDavit>()?.RefreshHosts();
    }

    public void OnDetached(ItemSlot itemslot, int slotIndex, Entity fromEntity, EntityAgent byEntity)
    {
        fromEntity.GetBehavior<EntityBehaviorSailboatDavit>()?.RefreshHosts();
    }

    public static bool HasExistingDavit(EntityBoat boat)
    {
        EntityBehaviorRideableAccessories? acc = boat?.GetBehavior<EntityBehaviorRideableAccessories>();
        if (acc == null) return false;

        for (int i = 0; i < acc.Inventory.Count; i++)
        {
            ItemSlot slot = acc.Inventory[i];
            if (!slot.Empty && slot.Itemstack?.Collectible is ItemSailboatDavit)
            {
                return true;
            }
        }
        return false;
    }

    public bool OnTryAttach(ItemSlot itemslot, int slotIndex, Entity toEntity)
    {
        if (toEntity is not EntityBoat boat || Stage != 0)
        {
            if (toEntity.World.Api is ICoreClientAPI capi)
            {
                capi.TriggerIngameError(this, "davit-boatonly", Lang.Get(ModConstants.ModId + ":davit-error-boatonly"));
            }
            return false;
        }

        if (HasExistingDavit(boat))
        {
            if (toEntity.World.Api is ICoreClientAPI capi)
            {
                capi.TriggerIngameError(this, "davit-alreadyinstalled", Lang.Get(ModConstants.ModId + ":davit-error-alreadyinstalled"));
            }
            return false;
        }

        return true;
    }

    public bool OnTryDetach(ItemSlot itemslot, int slotIndex, Entity toEntity)
    {
        if (Stage > 0)
        {
            if (toEntity.World.Api is ICoreClientAPI capi)
            {
                capi.TriggerIngameError(this, "davit-semipermanent", Lang.Get(ModConstants.ModId + ":davit-error-semipermanent"));
            }
            return false;
        }
        return true;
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
        if (mode != EnumInteractMode.Interact || onEntity is not EntityBoat boat) return;
        IWorldAccessor world = onEntity.World;

        EntityBehaviorRideableAccessories? acc = boat.GetBehavior<EntityBehaviorRideableAccessories>();
        EntityBehaviorSelectionBoxes? selBoxes = boat.GetBehavior<EntityBehaviorSelectionBoxes>();
        int resolvedSlotIndex = (acc != null && selBoxes?.selectionBoxes != null && slotIndex >= 0 && slotIndex < selBoxes.selectionBoxes.Length)
            ? acc.GetSlotIndexFromSelectionBoxIndex(slotIndex)
            : slotIndex;
        if (resolvedSlotIndex < 0)
        {
            resolvedSlotIndex = slotIndex;
        }
        EntityControls controls = byEntity.MountedOn?.Controls ?? byEntity.Controls;

        if (Stage < 2)
        {
            if (controls.CtrlKey)
            {
                if (Stage >= 1 && IsHoldingSaw(byEntity.RightHandItemSlot))
                {
                    handled = EnumHandling.PreventSubsequent;
                    if (world.Side != EnumAppSide.Server) return;
                    TryLossySawDisassemble(itemslot, resolvedSlotIndex, boat, byEntity, onRequireSave);
                    return;
                }

                if (Stage == 0 && (byEntity.RightHandItemSlot == null || byEntity.RightHandItemSlot.Empty))
                {
                    return;
                }
            }

            handled = EnumHandling.PreventSubsequent;
            if (world.Side != EnumAppSide.Server) return;

            if (TryAdvanceInBoatStage(itemslot, resolvedSlotIndex, boat, byEntity, onRequireSave))
            {
                onRequireSave?.Invoke();
                boat.MarkShapeModified();
                boat.GetBehavior<EntityBehaviorSailboatDavit>()?.RefreshHosts();
            }
            return;
        }

        // Stage 2 with Ctrl held: allow Saw lossy disassembly when empty and unoccupied.
        if (controls.CtrlKey && IsHoldingSaw(byEntity.RightHandItemSlot))
        {
            handled = EnumHandling.PreventSubsequent;
            if (world.Side != EnumAppSide.Server) return;

            TryLossySawDisassemble(itemslot, resolvedSlotIndex, boat, byEntity, onRequireSave);
        }
    }

    public static bool TryAdvanceInBoatStage(
        ItemSlot davitSlot,
        int slotIndex,
        EntityBoat boat,
        EntityAgent byEntity,
        Action? onRequireSave)
    {
        IPlayer? player = (byEntity as EntityPlayer)?.Player;
        if (player == null) return false;

        if (!boat.World.Claims.TryAccess(player, boat.Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak))
        {
            (player as IServerPlayer)?.SendIngameError("davit-claim", Lang.Get(ModConstants.ModId + ":crane-error-claim"));
            return false;
        }

        EntityControls controls = byEntity.MountedOn?.Controls ?? byEntity.Controls;
        bool creativeInstant = player.WorldData?.CurrentGameMode == EnumGameMode.Creative
            && (controls.CtrlKey || controls.Sprint);
        return TryAdvanceInBoatStageWithInventory(
            davitSlot,
            slotIndex,
            boat,
            player.InventoryManager?.GetHotbarInventory(),
            player,
            creativeInstant,
            onRequireSave);
    }

    public static bool TryAdvanceInBoatStageWithInventory(
        ItemSlot davitSlot,
        int slotIndex,
        EntityBoat boat,
        IInventory? hotbar,
        IPlayer? player = null,
        bool creativeInstant = false,
        Action? onRequireSave = null)
    {
        if (boat.World.Side != EnumAppSide.Server || davitSlot.Empty) return false;
        if (davitSlot.Itemstack.Collectible is not ItemSailboatDavit davitItem) return false;

        int curStage = davitItem.Stage;
        if (curStage >= 2) return false;

        string? chosenMetal = davitSlot.Itemstack.Attributes.GetString("mechanicaMetalPlate");
        var takeFrom = new List<(ItemSlot Slot, int Qty, string Code)>();

        if (!creativeInstant && hotbar != null)
        {
            int needPlanks = curStage == 0 ? 4 : 2;
            int needPlates = 1;
            int needRope = curStage == 0 ? 0 : 4;

            if (!CollectMatchingFromHotbar(hotbar, s => s.Domain == "game" && s.Path.StartsWith("plank-", StringComparison.Ordinal), needPlanks, takeFrom))
            {
                (player as IServerPlayer)?.SendIngameError("missingstack", null, needPlanks, Lang.Get(ModConstants.ModId + ":cranesite-req-planks"));
                return false;
            }
            if (!CollectMatchingFromHotbar(hotbar, s => IsValidMetalPlate(s), needPlates, takeFrom))
            {
                (player as IServerPlayer)?.SendIngameError("missingstack", null, needPlates, Lang.Get(ModConstants.ModId + ":cranesite-req-metalplates"));
                return false;
            }
            if (needRope > 0 && !CollectMatchingFromHotbar(hotbar, s => s.Domain == "game" && s.Path == "rope", needRope, takeFrom))
            {
                (player as IServerPlayer)?.SendIngameError("missingstack", null, needRope, Lang.Get(ModConstants.ModId + ":cranesite-req-rope"));
                return false;
            }

            foreach (var (slot, qty, code) in takeFrom)
            {
                if (code.Contains("metalplate-", StringComparison.Ordinal))
                {
                    chosenMetal = code;
                }
                slot.TakeOut(qty);
                slot.MarkDirty();
            }
        }

        string nextCode = curStage == 0 ? ModConstants.SailboatDavitStage1Code : ModConstants.SailboatDavitStage2Code;
        Item? nextItem = boat.World.GetItem(new AssetLocation(nextCode));
        if (nextItem == null) return false;

        var newStack = new ItemStack(nextItem);
        if (!string.IsNullOrEmpty(chosenMetal))
        {
            newStack.Attributes.SetString("mechanicaMetalPlate", chosenMetal);
        }

        davitSlot.Itemstack = newStack;
        davitSlot.MarkDirty();
        onRequireSave?.Invoke();

        // Trigger seat registration & host refresh cleanly when upgrading stage1 -> stage2.
        EntityBehaviorSailboatDavit? davitBh = boat.GetBehavior<EntityBehaviorSailboatDavit>();
        davitBh?.RefreshHosts();
        boat.MarkShapeModified();
        if (curStage == 1)
        {
            davitBh?.GetDavitInstance(slotIndex)?.SyncState();
        }
        boat.World.PlaySoundAt(new AssetLocation("game:sounds/player/build"), boat, null, true, 16f);
        return true;
    }

    public static bool CanLossySawDisassemble(
        int slotIndex,
        EntityBoat boat,
        EntityAgent? byEntity,
        bool emitFeedback,
        out string? errorCode)
    {
        errorCode = null;
        if (boat == null) return false;

        IPlayer? player = (byEntity as EntityPlayer)?.Player;
        if (player != null && !boat.World.Claims.TryAccess(player, boat.Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak))
        {
            errorCode = CranePayloadService.ErrorClaim;
            if (emitFeedback) EmitSawError(boat, player, "crane-claim", errorCode);
            return false;
        }

        EntityBehaviorSailboatDavit? davitBh = boat.GetBehavior<EntityBehaviorSailboatDavit>();
        SailboatDavitInstance? host = davitBh?.GetDavitInstance(slotIndex);
        if (host != null)
        {
            if (host.Controller != null)
            {
                errorCode = "crane-error-occupied";
                if (emitFeedback) EmitSawError(boat, player, "crane-occupied", errorCode);
                return false;
            }
            if (host.State.HasAnyPayload)
            {
                errorCode = "crane-error-loaded-break";
                if (emitFeedback) EmitSawError(boat, player, "crane-loaded-break", errorCode);
                return false;
            }
        }

        return true;
    }

    public static void EmitSawError(EntityBoat boat, IPlayer? player, string errCode, string langSuffix)
    {
        string msg = Lang.Get(ModConstants.ModId + ":" + langSuffix);
        if (boat.World.Api is ICoreClientAPI capi && player == capi.World?.Player)
        {
            capi.TriggerIngameError(boat, errCode, msg);
        }
        else if (player is IServerPlayer splayer)
        {
            splayer.SendIngameError(errCode, msg);
        }
    }

    public static bool TryLossySawDisassemble(
        ItemSlot davitSlot,
        int slotIndex,
        EntityBoat boat,
        EntityAgent byEntity,
        Action? onRequireSave)
    {
        if (boat.World.Side != EnumAppSide.Server || davitSlot.Empty) return false;
        if (!CanLossySawDisassemble(slotIndex, boat, byEntity, emitFeedback: true, out _)) return false;

        IPlayer? player = (byEntity as EntityPlayer)?.Player;
        EntityBehaviorSailboatDavit? davitBh = boat.GetBehavior<EntityBehaviorSailboatDavit>();

        int stage = (davitSlot.Itemstack?.Collectible as ItemSailboatDavit)?.Stage ?? 2;
        if (player?.WorldData?.CurrentGameMode != EnumGameMode.Creative)
        {
            string? metalCode = davitSlot.Itemstack?.Attributes?.GetString("mechanicaMetalPlate");
            foreach (var (code, isBlock, qty) in ConstructionRules.GetSailboatDavitLossyDrops(stage, metalCode))
            {
                CollectibleObject? coll = isBlock ? boat.World.GetBlock(new AssetLocation(code)) : boat.World.GetItem(new AssetLocation(code));
                if (coll == null) continue;
                var stack = new ItemStack(coll, qty);
                if (byEntity == null || !byEntity.TryGiveItemStack(stack))
                {
                    boat.World.SpawnItemEntity(stack, boat.Pos.XYZ);
                }
            }
        }

        davitSlot.Itemstack = null;
        davitSlot.MarkDirty();
        onRequireSave?.Invoke();
        davitBh?.RefreshHosts();
        boat.MarkShapeModified();
        boat.World.PlaySoundAt(new AssetLocation("game:sounds/block/wood-tool"), boat, null, true, 14f, 0.85f);
        return true;
    }

    public static bool IsHoldingSaw(ItemSlot? slot)
    {
        if (slot == null || slot.Empty || slot.Itemstack?.Collectible == null) return false;
        return slot.Itemstack.Collectible.Tool == EnumTool.Saw
            || (slot.Itemstack.Collectible.Code?.Path?.StartsWith("saw-", StringComparison.Ordinal) == true);
    }

    private static bool CollectMatchingFromHotbar(
        IInventory hotbar,
        System.Func<AssetLocation, bool> predicate,
        int needed,
        List<(ItemSlot Slot, int Qty, string Code)> output)
    {
        int remaining = needed;
        foreach (ItemSlot slot in hotbar)
        {
            if (slot.Empty || remaining <= 0) continue;
            AssetLocation? code = slot.Itemstack?.Collectible?.Code;
            if (code == null || !predicate(code)) continue;

            int take = Math.Min(remaining, slot.Itemstack!.StackSize);
            output.Add((slot, take, code.ToString()));
            remaining -= take;
        }
        return remaining <= 0;
    }

    public static bool IsValidMetalPlate(AssetLocation code)
    {
        if (code.Domain != "game") return false;
        string p = code.Path;
        return p == "metalplate-tinbronze"
            || p == "metalplate-bismuthbronze"
            || p == "metalplate-blackbronze"
            || p == "metalplate-iron"
            || p == "metalplate-meteoriciron"
            || p == "metalplate-steel";
    }

    public void OnEntityDespawn(ItemSlot itemslot, int slotIndex, Entity onEntity, EntityDespawnData despawn)
    {
        bool destructive = despawn?.Reason != EnumDespawnReason.Unload;
        onEntity.GetBehavior<EntityBehaviorSailboatDavit>()?.CleanupSlotOnDespawn(slotIndex, destructive);
    }

    public void OnEntityDeath(ItemSlot itemslot, int slotIndex, Entity onEntity, DamageSource damageSourceForDeath)
    {
        onEntity.GetBehavior<EntityBehaviorSailboatDavit>()?.CleanupSlotOnDespawn(slotIndex, destructive: true);
        if (onEntity?.World?.Side == EnumAppSide.Server)
        {
            CargoTransferService.EjectStowedDavitFixture(onEntity.World, itemslot, onEntity, this);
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
    }

    public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
    {
        base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
        dsc.AppendLine(Lang.Get(ModConstants.ModId + ":davit-item-hint"));
    }
}
