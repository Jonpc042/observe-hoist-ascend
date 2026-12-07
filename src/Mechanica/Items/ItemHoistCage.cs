using System;
using System.Collections.Generic;
using System.Text;
using Mechanica.Cargo;
using Mechanica.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace Mechanica.Items;

/// <summary>
/// Creative-deployable and vehicle-slot-stowable representation for the Mineshaft Elevator Cage
/// and Tier 1 Diving Bell. In Survival, finished cages/bells are constructed in-world and moved
/// exclusively by cranes or Hand Cart dollies (never pocketed or attached/detached by bare hands).
/// </summary>
public class ItemHoistCage : Item, IAttachableToEntity, IWearableShapeSupplier, IAttachedInteractions
{
    public bool IsAttachable(Entity toEntity, ItemStack itemStack)
    {
        return toEntity is not EntityPlayer;
    }

    public string GetCategoryCode(ItemStack stack) => "hoistcage";

    public CompositeShape? GetAttachedShape(ItemStack stack, string slotCode) => null;

    public Shape? GetShape(ItemStack stack, Entity forEntity, string texturePrefixCode)
    {
        string type = Variant.TryGetValue("type", out string? t) ? t : "elevator";
        AssetLocation shapeLoc = new(ModConstants.ModId, $"shapes/entity/hoistcage/{type}.json");
        Shape? shape = Vintagestory.API.Common.Shape.TryGet(forEntity.World.Api, shapeLoc);
        if (shape == null) return null;

        shape = shape.Clone();
        shape.SubclassForStepParenting(texturePrefixCode, 0);
        shape.ResolveReferences(forEntity.World.Logger, shapeLoc);
        return shape;
    }

    public void CollectTextures(ItemStack stack, Shape shape, string texturePrefixCode, Dictionary<string, CompositeTexture> intoDict)
    {
        if (shape?.Textures == null) return;
        foreach (var val in shape.Textures)
        {
            intoDict[texturePrefixCode + val.Key] = new CompositeTexture(val.Value);
        }
    }

    public string[]? GetDisableElements(ItemStack stack) => null;

    public string[]? GetKeepElements(ItemStack stack) => null;

    public string GetTexturePrefixCode(ItemStack stack) => Code.ToShortString() + "-";

    public int RequiresBehindSlots { get; set; }

    public void OnAttached(ItemSlot itemslot, int slotIndex, Entity toEntity, EntityAgent byEntity)
    {
    }

    public void OnDetached(ItemSlot itemslot, int slotIndex, Entity fromEntity, EntityAgent byEntity)
    {
    }

    public bool OnTryAttach(ItemSlot itemslot, int slotIndex, Entity toEntity)
    {
        // Prevent manual pocket-attaching; CarrierSlotService places stowed cages/bells directly.
        return false;
    }

    public bool OnTryDetach(ItemSlot itemslot, int slotIndex, Entity toEntity)
    {
        // Strictly crane or Hand Cart dolly removal.
        if (toEntity.World.Api is ICoreClientAPI capi)
        {
            capi.TriggerIngameError(this, "hoist-craneonly", Lang.Get(ModConstants.ModId + ":hoist-error-slot-craneonly"));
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

        handled = EnumHandling.PreventDefault;
        if (onEntity.World.Api is ICoreServerAPI && (byEntity as EntityPlayer)?.Player is IServerPlayer splr)
        {
            splr.SendIngameError("hoist-slot-craneonly", Lang.Get(ModConstants.ModId + ":hoist-error-slot-craneonly"));
        }
    }

    public void OnEntityDespawn(ItemSlot itemslot, int slotIndex, Entity onEntity, EntityDespawnData despawn)
    {
    }

    public void OnEntityDeath(ItemSlot itemslot, int slotIndex, Entity onEntity, DamageSource damageSourceForDeath)
    {
        if (onEntity?.World?.Side == EnumAppSide.Server)
        {
            CargoTransferService.EjectStowedHoistCageAsEntity(onEntity.World, itemslot, onEntity);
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

    public override void OnHeldInteractStart(
        ItemSlot slot,
        EntityAgent byEntity,
        BlockSelection blockSel,
        EntitySelection entitySel,
        bool firstEvent,
        ref EnumHandHandling handHandling)
    {
        if (blockSel == null || byEntity?.World == null) return;

        string? playerUid = (byEntity as EntityPlayer)?.PlayerUID;
        IPlayer? player = playerUid != null ? byEntity.World.PlayerByUid(playerUid) : null;
        if (player?.WorldData?.CurrentGameMode != EnumGameMode.Creative)
        {
            if (byEntity.World.Api is ICoreClientAPI capiDenied)
            {
                capiDenied.TriggerIngameError(this, "hoist-build-inworld", Lang.Get(ModConstants.ModId + ":hoist-error-build-inworld"));
            }
            return;
        }

        if (!byEntity.World.Claims.TryAccess(player, blockSel.Position, EnumBlockAccessFlags.BuildOrBreak))
        {
            return;
        }

        AssetLocation asset = Code;
        EntityProperties? type = byEntity.World.GetEntityType(asset);
        if (type == null)
        {
            byEntity.World.Logger.Error("[{0}] ItemHoistCage: No such entity '{1}' loaded.", ModConstants.ModId, asset);
            if (api is ICoreClientAPI capi)
            {
                capi.TriggerIngameError(this, "nosuchentity", $"No such entity '{asset}' loaded.");
            }
            return;
        }

        Entity? entity = byEntity.World.ClassRegistry.CreateEntity(type);
        if (entity == null) return;

        entity.Pos.X = blockSel.Position.X + (blockSel.DidOffset ? 0 : blockSel.Face.Normali.X) + 0.5;
        entity.Pos.Y = blockSel.Position.Y + (blockSel.DidOffset ? 0 : blockSel.Face.Normali.Y);
        entity.Pos.Z = blockSel.Position.Z + (blockSel.DidOffset ? 0 : blockSel.Face.Normali.Z) + 0.5;
        entity.Pos.Yaw = byEntity.Pos.Yaw;
        entity.PositionBeforeFalling.Set(entity.Pos.X, entity.Pos.Y, entity.Pos.Z);
        entity.Attributes.SetString("origin", "playerplaced");

        if (slot.Itemstack?.Attributes != null && entity is Entities.EntityHoistCage cage && cage.IsDivingBell)
        {
            cage.AirState.FromTreeAttributes(slot.Itemstack.Attributes);
        }

        byEntity.World.SpawnEntity(entity);
        handHandling = EnumHandHandling.PreventDefaultAction;
    }

    public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot)
    {
        return new[]
        {
            new WorldInteraction
            {
                ActionLangCode = "heldhelp-place",
                MouseButton = EnumMouseButton.Right
            }
        }.Append(base.GetHeldInteractionHelp(inSlot));
    }

    public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
    {
        base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
        if (Code?.Path?.EndsWith("-divingbell", StringComparison.Ordinal) == true)
        {
            bool isSealed = inSlot?.Itemstack?.Attributes?.GetBool("bellSealed", false) == true;
            if (isSealed)
            {
                float airSec = inSlot!.Itemstack!.Attributes!.GetFloat("bellAirSeconds", CraneConfig.DivingBellMaxAirSeconds);
                int pct = (int)MathF.Round((airSec / CraneConfig.DivingBellMaxAirSeconds) * 100f);
                dsc.AppendLine(Lang.Get(ModConstants.ModId + ":divingbell-info-sealed", pct, (int)airSec / 60, (int)airSec % 60));
            }
            else
            {
                dsc.AppendLine(Lang.Get(ModConstants.ModId + ":iteminfo-divingbell-unsealed"));
            }
        }
    }
}
