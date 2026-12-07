using System;
using System.Collections.Generic;
using Mechanica.Core;
using Mechanica.Entities;
using Mechanica.Items;
using Mechanica.Payload;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Mechanica.Cargo;

/// <summary>
/// Central registry for Cargo classification, Handling Tiers, Fixture separation,
/// SlingVisualProfile mapping, and extensible adapter / JSON-attribute Cargo opt-in.
/// </summary>
public static class CargoRegistry
{
    private static readonly List<ICargoAdapter> Adapters = new()
    {
        new TypedContainerCargoAdapter(),
        new CrateCargoAdapter(),
        new BarrelCargoAdapter(),
        new AttributeCargoAdapter()
    };

    private static readonly HashSet<string> FixtureCategoryCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        "davit", "seat", "lantern", "anchor", "ropetiepost", "plaque", "shield", "figurehead", "ratlines"
    };

    public static void RegisterAdapter(ICargoAdapter adapter)
    {
        if (adapter == null) return;
        for (int i = 0; i < Adapters.Count; i++)
        {
            if (Adapters[i].AdapterId == adapter.AdapterId)
            {
                Adapters[i] = adapter;
                SortAdapters();
                return;
            }
        }
        Adapters.Add(adapter);
        SortAdapters();
    }

    private static void SortAdapters()
    {
        Adapters.Sort((a, b) => b.Priority.CompareTo(a.Priority));
    }

    public static bool IsFixture(ItemStack? stack)
    {
        if (stack?.Collectible == null) return false;
        if (stack.Collectible is ItemSailboatDavit) return true;
        if (stack.Collectible.Attributes?["mechanicaFixture"]?.AsBool(false) == true) return true;

        IAttachableToEntity? att = IAttachableToEntity.FromCollectible(stack.Collectible);
        string? cat = att?.GetCategoryCode(stack);
        return !string.IsNullOrEmpty(cat) && FixtureCategoryCodes.Contains(cat);
    }

    public static SlotContentRole ClassifySlot(ItemSlot? slot)
    {
        if (slot == null || slot.Empty || slot.Itemstack == null) return SlotContentRole.Empty;
        return IsFixture(slot.Itemstack) ? SlotContentRole.Fixture : SlotContentRole.Cargo;
    }

    public static ICargoAdapter? FindBlockAdapter(Block? block, BlockEntity? be)
    {
        if (block == null || block.Id == 0) return null;
        if (block is BlockMultiblock || block is BlockGenericTypedContainerTrunk || block.HasBehavior<BlockBehaviorMultiblock>())
        {
            return null;
        }

        for (int i = 0; i < Adapters.Count; i++)
        {
            if (Adapters[i].CanHandleBlock(block, be))
            {
                return Adapters[i];
            }
        }
        return null;
    }

    public static ICargoAdapter? FindStackAdapter(ItemStack? stack)
    {
        if (stack?.Collectible == null || IsFixture(stack)) return null;
        for (int i = 0; i < Adapters.Count; i++)
        {
            if (Adapters[i].CanHandleStack(stack))
            {
                return Adapters[i];
            }
        }
        return null;
    }

    public static bool IsEquipmentCargoStack(ItemStack? stack)
    {
        return stack?.Collectible is ItemHoistCage;
    }

    public static CargoDescriptor? DescribeWorldEntity(Entity? entity)
    {
        if (entity is EntityHoistCage)
        {
            return new CargoDescriptor(
                CargoKind.Equipment,
                CargoHandlingTier.CartAndHoist,
                "hoistcage",
                SlingVisualProfile.BuiltInShackle,
                RequiresTwoBlocksHigh: true,
                AllowsMountedUseWhileSuspended: true);
        }

        return null;
    }

    public static CargoDescriptor? DescribeStowedStack(IWorldAccessor? world, ItemStack? stack)
    {
        if (stack?.Collectible == null || IsFixture(stack)) return null;

        if (stack.Collectible is ItemHoistCage)
        {
            return new CargoDescriptor(
                CargoKind.Equipment,
                CargoHandlingTier.CartAndHoist,
                "hoistcage",
                SlingVisualProfile.BuiltInShackle,
                RequiresTwoBlocksHigh: true,
                AllowsMountedUseWhileSuspended: true);
        }

        ICargoAdapter? adapter = FindStackAdapter(stack);
        if (adapter != null && world != null)
        {
            return adapter.DescribeStack(world, stack);
        }

        return null;
    }

    public static bool CanHandCartExtractOrLoad(IWorldAccessor? world, ItemStack? stack)
    {
        CargoDescriptor? desc = DescribeStowedStack(world, stack);
        return desc.HasValue && desc.Value.Tier <= CargoHandlingTier.CartAndHoist;
    }

    public static bool CanHandCartLoadBlock(IWorldAccessor? world, Block? block, BlockEntity? be)
    {
        if (world == null || block == null) return false;
        ICargoAdapter? adapter = FindBlockAdapter(block, be);
        if (adapter == null) return false;
        return adapter.DescribeBlock(world, block, be).Tier <= CargoHandlingTier.CartAndHoist;
    }

    public static bool CanHandCartLoadEntity(Entity? entity)
    {
        CargoDescriptor? desc = DescribeWorldEntity(entity);
        return desc.HasValue && desc.Value.Tier <= CargoHandlingTier.CartAndHoist;
    }

    public static bool IsCraneExtractableSlotStack(ItemStack? stack)
    {
        if (stack?.Collectible == null || IsFixture(stack)) return false;
        if (stack.Collectible is ItemHoistCage) return true;
        return FindStackAdapter(stack) != null;
    }

    public static bool IsNonPocketableCargo(IWorldAccessor? world, ItemSlot? slot)
    {
        if (slot == null || slot.Empty || slot.Itemstack?.Collectible == null) return false;
        ItemStack stack = slot.Itemstack;
        if (IsFixture(stack)) return false;
        if (stack.Collectible is ItemHoistCage) return true;

        IWorldAccessor? resolvedWorld = world ?? slot.Inventory?.Api?.World;
        ICargoAdapter? adapter = FindStackAdapter(stack);
        if (adapter != null)
        {
            return adapter.IsNonPocketable(resolvedWorld!, stack);
        }

        return false;
    }

    public static SlingVisualProfile GetSlingProfile(IWorldAccessor? world, CranePayloadData? payload)
    {
        if (world == null || payload == null || string.IsNullOrEmpty(payload.BlockCode))
        {
            return SlingVisualProfile.None;
        }

        Block? block = world.GetBlock(new AssetLocation(payload.BlockCode));
        if (block == null) return SlingVisualProfile.BoxCrate;

        ICargoAdapter? adapter = FindBlockAdapter(block, null);
        return adapter != null ? adapter.GetSlingProfile(world, payload) : SlingVisualProfile.BoxCrate;
    }

    public static string? GetCategoryCodeForPayload(IWorldAccessor world, CranePayloadData payload)
    {
        Block? block = world.GetBlock(new AssetLocation(payload.BlockCode));
        if (block == null) return null;

        ICargoAdapter? adapter = FindBlockAdapter(block, null);
        if (adapter != null)
        {
            return adapter.GetCategoryCode(world, payload);
        }

        return IAttachableToEntity.FromCollectible(block)?.GetCategoryCode(new ItemStack(block));
    }

    public static void ScrubWorldCoordinates(ITreeAttribute tree)
    {
        tree.RemoveAttribute("posx");
        tree.RemoveAttribute("posy");
        tree.RemoveAttribute("posz");
    }

    internal static void CopyBlockEntityInventoryToHeldBag(IWorldAccessor world, ITreeAttribute beTree, ItemStack bagStack, int qtySlots)
    {
        ITreeAttribute? beInv = beTree.GetTreeAttribute("inventory");
        ITreeAttribute? beSlots = beInv?.GetTreeAttribute("slots");
        int resolvedCount = Math.Max(qtySlots, beInv?.GetInt("qslots", qtySlots) ?? qtySlots);

        var bpTree = new TreeAttribute();
        var bpSlots = new TreeAttribute();

        for (int i = 0; i < resolvedCount; i++)
        {
            ItemStack? content = beSlots?.GetItemstack(i.ToString());
            if (content != null)
            {
                content.ResolveBlockOrItem(world);
                bpSlots["slot-" + i] = new ItemstackAttribute(content.Clone());
            }
            else
            {
                bpSlots["slot-" + i] = new ItemstackAttribute(null);
            }
        }

        bpTree["slots"] = bpSlots;
        bagStack.Attributes["backpack"] = bpTree;
    }

    internal static void CopyHeldBagToBlockEntityInventory(IWorldAccessor world, ItemStack bagStack, ITreeAttribute beTree, int qtySlots)
    {
        ITreeAttribute? bpSlots = bagStack.Attributes?.GetTreeAttribute("backpack")?.GetTreeAttribute("slots");

        int maxIdx = qtySlots - 1;
        if (bpSlots != null)
        {
            foreach (var kv in bpSlots)
            {
                if (kv.Key.StartsWith("slot-", StringComparison.Ordinal)
                    && int.TryParse(kv.Key.AsSpan(5), out int idx)
                    && idx > maxIdx)
                {
                    maxIdx = idx;
                }
            }
        }

        int finalCount = maxIdx + 1;
        var invTree = new TreeAttribute();
        invTree.SetInt("qslots", finalCount);
        var beSlots = new TreeAttribute();

        if (bpSlots != null)
        {
            for (int i = 0; i < finalCount; i++)
            {
                ItemStack? content = bpSlots.GetItemstack("slot-" + i);
                if (content != null && content.StackSize > 0)
                {
                    content.ResolveBlockOrItem(world);
                    beSlots.SetItemstack(i.ToString(), content.Clone());
                }
            }
        }

        invTree["slots"] = beSlots;
        beTree["inventory"] = invTree;
    }

    internal static bool HasAnyBagSlotItem(ItemStack stack)
    {
        ITreeAttribute? bpSlots = stack.Attributes?.GetTreeAttribute("backpack")?.GetTreeAttribute("slots");
        if (bpSlots == null) return false;
        foreach (var kv in bpSlots)
        {
            if (kv.Value?.GetValue() is ItemStack inner && inner.StackSize > 0)
            {
                return true;
            }
        }
        return false;
    }

    internal static void EjectStandardBlockPayload(IWorldAccessor world, Vec3d pos, CranePayloadData payload)
    {
        Block? block = world.GetBlock(new AssetLocation(payload.BlockCode));
        if (block != null && block.Id != 0)
        {
            world.SpawnItemEntity(new ItemStack(block), pos);
        }

        if (payload.AttributesBytes == null || payload.AttributesBytes.Length == 0) return;

        try
        {
            TreeAttribute tree = TreeAttribute.CreateFromBytes(payload.AttributesBytes);
            ITreeAttribute? slotsTree = tree.GetTreeAttribute("inventory")?.GetTreeAttribute("slots");
            if (slotsTree == null) return;

            foreach (var kv in slotsTree)
            {
                if (kv.Value?.GetValue() is ItemStack content && content.StackSize > 0)
                {
                    content.ResolveBlockOrItem(world);
                    world.SpawnItemEntity(content.Clone(), pos);
                }
            }
        }
        catch
        {
        }
    }

    private sealed class TypedContainerCargoAdapter : ICargoAdapter
    {
        public string AdapterId => "mechanica:typedcontainer";
        public int Priority => 100;

        public bool CanHandleBlock(Block block, BlockEntity? be)
        {
            return block is BlockGenericTypedContainer && (be == null || be is BlockEntityGenericTypedContainer);
        }

        public bool CanHandleStack(ItemStack stack) => stack.Block is BlockGenericTypedContainer;

        public CargoDescriptor DescribeBlock(IWorldAccessor world, Block block, BlockEntity? be)
        {
            bool isVessel = IsVesselBlock(block, null);
            bool hasItems = (be as BlockEntityContainer)?.Inventory?.Empty == false;
            return new CargoDescriptor(
                CargoKind.Container,
                hasItems ? CargoHandlingTier.CartAndHoist : CargoHandlingTier.HandCarriable,
                GetCategoryForBlock(block, null),
                isVessel ? SlingVisualProfile.StorageVessel : SlingVisualProfile.BoxCrate,
                RequiresTwoBlocksHigh: false,
                AllowsMountedUseWhileSuspended: false);
        }

        public CargoDescriptor DescribeStack(IWorldAccessor world, ItemStack stack)
        {
            Block? b = stack.Block;
            bool isVessel = b != null && IsVesselBlock(b, stack.Attributes);
            bool hasItems = HasAnyBagSlotItem(stack);
            string cat = b != null ? GetCategoryForBlock(b, stack.Attributes) : "chest";
            return new CargoDescriptor(
                CargoKind.Container,
                hasItems ? CargoHandlingTier.CartAndHoist : CargoHandlingTier.HandCarriable,
                cat,
                isVessel ? SlingVisualProfile.StorageVessel : SlingVisualProfile.BoxCrate,
                RequiresTwoBlocksHigh: false,
                AllowsMountedUseWhileSuspended: false);
        }

        public SlingVisualProfile GetSlingProfile(IWorldAccessor world, CranePayloadData payload)
        {
            Block? block = world.GetBlock(new AssetLocation(payload.BlockCode));
            TreeAttribute? tree = payload.AttributesBytes.Length > 0 ? TreeAttribute.CreateFromBytes(payload.AttributesBytes) : null;
            return block != null && IsVesselBlock(block, tree) ? SlingVisualProfile.StorageVessel : SlingVisualProfile.BoxCrate;
        }

        public string? GetCategoryCode(IWorldAccessor world, CranePayloadData payload)
        {
            Block? block = world.GetBlock(new AssetLocation(payload.BlockCode));
            if (block == null) return null;
            TreeAttribute? tree = null;
            if (payload.AttributesBytes.Length > 0)
            {
                try { tree = TreeAttribute.CreateFromBytes(payload.AttributesBytes); } catch { }
            }
            return GetCategoryForBlock(block, tree);
        }

        private static bool IsVesselBlock(Block block, ITreeAttribute? attrs)
        {
            string? path = block.Code?.Path;
            if (path != null && path.Contains("vessel", StringComparison.OrdinalIgnoreCase)) return true;
            string? type = attrs?.GetString("type");
            return !string.IsNullOrEmpty(type) && type!.Contains("vessel", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetCategoryForBlock(Block block, ITreeAttribute? attrs)
        {
            string defaultType = block.Attributes?["defaultType"]?.AsString("normal-generic") ?? "normal-generic";
            string type = attrs?.GetString("type", defaultType) ?? defaultType;
            return block.Attributes?["attachableCategoryCode"]?[type]?.AsString("chest") ?? "chest";
        }

        public CranePayloadData? CaptureFromWorld(IWorldAccessor world, BlockPos pos, Block block, BlockEntity be, float pickupJibYaw)
        {
            var tree = new TreeAttribute();
            be.ToTreeAttributes(tree);
            ScrubWorldCoordinates(tree);

            string fullCode = block.Code.ToString();
            tree.SetString("blockCode", fullCode);
            tree.SetString("forBlockCode", fullCode);

            return new CranePayloadData
            {
                BlockCode = fullCode,
                AttributesBytes = tree.ToBytes(),
                OriginalMeshAngle = tree.GetFloat("meshAngle", 0f),
                PickupJibYaw = CraneKinematics.NormalizeYaw(pickupJibYaw)
            };
        }

        public bool RestoreToWorld(IWorldAccessor world, ICoreServerAPI? sapi, BlockPos targetPos, Block block, BlockEntity placedBe, CranePayloadData payload, float jibYaw)
        {
            TreeAttribute restored = TreeAttribute.CreateFromBytes(payload.AttributesBytes);
            restored.SetInt("posx", targetPos.X);
            restored.SetInt("posy", targetPos.InternalY);
            restored.SetInt("posz", targetPos.Z);
            restored.SetString("blockCode", payload.BlockCode);
            restored.SetString("forBlockCode", payload.BlockCode);

            float placedAngle = CraneKinematics.ComputePlacedPayloadYaw(
                payload.OriginalMeshAngle,
                payload.PickupJibYaw,
                jibYaw);
            restored.SetFloat("meshAngle", placedAngle);

            placedBe.FromTreeAttributes(restored, world);
            if (placedBe is BlockEntityContainer containerEntity && containerEntity.Inventory != null)
            {
                containerEntity.Inventory.Pos = targetPos.Copy();
            }

            placedBe.MarkDirty(true);
            return true;
        }

        public ItemStack? ConvertPayloadToStowedStack(IWorldAccessor world, CranePayloadData payload)
        {
            Block? block = world.GetBlock(new AssetLocation(payload.BlockCode));
            if (block == null || block.Id == 0) return null;

            TreeAttribute tree = payload.AttributesBytes.Length > 0
                ? TreeAttribute.CreateFromBytes(payload.AttributesBytes)
                : new TreeAttribute();

            var stack = new ItemStack(block);
            string type = tree.GetString("type", block.Attributes?["defaultType"]?.AsString("normal-generic") ?? "normal-generic");
            stack.Attributes.SetString("type", type);

            int qtySlots = block.Attributes?["quantitySlots"]?[type]?.AsInt(16) ?? 16;
            CopyBlockEntityInventoryToHeldBag(world, tree, stack, qtySlots);
            return stack;
        }

        public CranePayloadData? ConvertStowedStackToPayload(IWorldAccessor world, ItemStack stack, float pickupJibYaw)
        {
            if (stack.Block is not BlockGenericTypedContainer gtc) return null;
            string fullCode = gtc.Code.ToString();
            string defaultType = gtc.Attributes?["defaultType"]?.AsString("normal-generic") ?? "normal-generic";
            string type = stack.Attributes?.GetString("type", defaultType) ?? defaultType;
            int qtySlots = gtc.Attributes?["quantitySlots"]?[type]?.AsInt(16) ?? 16;

            var tree = new TreeAttribute();
            tree.SetString("blockCode", fullCode);
            tree.SetString("forBlockCode", fullCode);
            tree.SetString("type", type);
            tree.SetFloat("meshAngle", 0f);
            CopyHeldBagToBlockEntityInventory(world, stack, tree, qtySlots);

            return new CranePayloadData
            {
                BlockCode = fullCode,
                AttributesBytes = tree.ToBytes(),
                OriginalMeshAngle = 0f,
                PickupJibYaw = CraneKinematics.NormalizeYaw(pickupJibYaw)
            };
        }

        public void EjectSuspended(IWorldAccessor world, Vec3d pos, CranePayloadData payload)
        {
            EjectStandardBlockPayload(world, pos, payload);
        }

        public bool IsNonPocketable(IWorldAccessor world, ItemStack stack) => HasAnyBagSlotItem(stack);
    }

    private sealed class CrateCargoAdapter : ICargoAdapter
    {
        public string AdapterId => "mechanica:crate";
        public int Priority => 100;

        public bool CanHandleBlock(Block block, BlockEntity? be) => block is BlockCrate && (be == null || be is BlockEntityCrate);
        public bool CanHandleStack(ItemStack stack) => stack.Block is BlockCrate;

        public CargoDescriptor DescribeBlock(IWorldAccessor world, Block block, BlockEntity? be)
        {
            bool hasItems = (be as BlockEntityContainer)?.Inventory?.Empty == false;
            return new CargoDescriptor(
                CargoKind.Container,
                hasItems ? CargoHandlingTier.CartAndHoist : CargoHandlingTier.HandCarriable,
                "crate",
                SlingVisualProfile.BoxCrate,
                RequiresTwoBlocksHigh: false,
                AllowsMountedUseWhileSuspended: false);
        }

        public CargoDescriptor DescribeStack(IWorldAccessor world, ItemStack stack)
        {
            bool hasItems = HasAnyBagSlotItem(stack);
            return new CargoDescriptor(
                CargoKind.Container,
                hasItems ? CargoHandlingTier.CartAndHoist : CargoHandlingTier.HandCarriable,
                "crate",
                SlingVisualProfile.BoxCrate,
                RequiresTwoBlocksHigh: false,
                AllowsMountedUseWhileSuspended: false);
        }

        public SlingVisualProfile GetSlingProfile(IWorldAccessor world, CranePayloadData payload) => SlingVisualProfile.BoxCrate;
        public string? GetCategoryCode(IWorldAccessor world, CranePayloadData payload) => "crate";

        public CranePayloadData? CaptureFromWorld(IWorldAccessor world, BlockPos pos, Block block, BlockEntity be, float pickupJibYaw)
        {
            var tree = new TreeAttribute();
            be.ToTreeAttributes(tree);
            ScrubWorldCoordinates(tree);

            string fullCode = block.Code.ToString();
            tree.SetString("blockCode", fullCode);
            tree.SetString("forBlockCode", fullCode);

            return new CranePayloadData
            {
                BlockCode = fullCode,
                AttributesBytes = tree.ToBytes(),
                OriginalMeshAngle = tree.GetFloat("meshAngle", 0f),
                PickupJibYaw = CraneKinematics.NormalizeYaw(pickupJibYaw)
            };
        }

        public bool RestoreToWorld(IWorldAccessor world, ICoreServerAPI? sapi, BlockPos targetPos, Block block, BlockEntity placedBe, CranePayloadData payload, float jibYaw)
        {
            TreeAttribute restored = TreeAttribute.CreateFromBytes(payload.AttributesBytes);
            restored.SetInt("posx", targetPos.X);
            restored.SetInt("posy", targetPos.InternalY);
            restored.SetInt("posz", targetPos.Z);
            restored.SetString("blockCode", payload.BlockCode);
            restored.SetString("forBlockCode", payload.BlockCode);

            float placedAngle = CraneKinematics.ComputePlacedPayloadYaw(
                payload.OriginalMeshAngle,
                payload.PickupJibYaw,
                jibYaw);
            restored.SetFloat("meshAngle", placedAngle);

            placedBe.FromTreeAttributes(restored, world);
            if (placedBe is BlockEntityContainer containerEntity && containerEntity.Inventory != null)
            {
                containerEntity.Inventory.Pos = targetPos.Copy();
            }

            placedBe.MarkDirty(true);
            if (sapi != null)
            {
                BlockPos refreshPos = targetPos.Copy();
                sapi.Event.RegisterCallback(_ =>
                {
                    if (world.BlockAccessor.GetBlockEntity(refreshPos) is BlockEntityCrate crateBe)
                    {
                        crateBe.MarkDirty(true);
                    }
                }, 50);
            }
            return true;
        }

        public ItemStack? ConvertPayloadToStowedStack(IWorldAccessor world, CranePayloadData payload)
        {
            if (world.GetBlock(new AssetLocation(payload.BlockCode)) is not BlockCrate crate) return null;

            TreeAttribute tree = payload.AttributesBytes.Length > 0
                ? TreeAttribute.CreateFromBytes(payload.AttributesBytes)
                : new TreeAttribute();

            var stack = new ItemStack(crate);
            string type = tree.GetString("type", crate.Props?.DefaultType ?? "wood-aged");
            stack.Attributes.SetString("type", type);

            string? label = tree.GetString("label");
            if (!string.IsNullOrEmpty(label)) stack.Attributes.SetString("label", label);

            string lidState = tree.GetString("lidState", "closed");
            if (!string.IsNullOrEmpty(lidState)) stack.Attributes.SetString("lidState", lidState);

            int labelColor = tree.GetInt("labelColor");
            if (labelColor != 0) stack.Attributes.SetInt("labelColor", labelColor);

            ItemStack? labelStack = tree.GetItemstack("labelStack");
            if (labelStack != null) stack.Attributes.SetItemstack("labelStack", labelStack.Clone());

            int qtySlots = crate.Props?[type]?.QuantitySlots ?? 16;
            CopyBlockEntityInventoryToHeldBag(world, tree, stack, qtySlots);
            return stack;
        }

        public CranePayloadData? ConvertStowedStackToPayload(IWorldAccessor world, ItemStack stack, float pickupJibYaw)
        {
            if (stack.Block is not BlockCrate crate) return null;
            string fullCode = crate.Code.ToString();
            string defaultType = crate.Props?.DefaultType ?? "wood-aged";
            string type = stack.Attributes?.GetString("type", defaultType) ?? defaultType;
            int qtySlots = crate.Props?[type]?.QuantitySlots ?? 16;

            var tree = new TreeAttribute();
            tree.SetString("blockCode", fullCode);
            tree.SetString("forBlockCode", fullCode);
            tree.SetString("type", type);
            tree.SetFloat("meshAngle", 0f);

            string? label = stack.Attributes?.GetString("label");
            if (!string.IsNullOrEmpty(label)) tree.SetString("label", label);

            string lidState = stack.Attributes?.GetString("lidState", "closed") ?? "closed";
            tree.SetString("lidState", lidState);

            int labelColor = stack.Attributes?.GetInt("labelColor", 0) ?? 0;
            if (labelColor != 0) tree.SetInt("labelColor", labelColor);

            ItemStack? labelStack = stack.Attributes?.GetItemstack("labelStack");
            if (labelStack != null) tree.SetItemstack("labelStack", labelStack.Clone());

            CopyHeldBagToBlockEntityInventory(world, stack, tree, qtySlots);

            return new CranePayloadData
            {
                BlockCode = fullCode,
                AttributesBytes = tree.ToBytes(),
                OriginalMeshAngle = 0f,
                PickupJibYaw = CraneKinematics.NormalizeYaw(pickupJibYaw)
            };
        }

        public void EjectSuspended(IWorldAccessor world, Vec3d pos, CranePayloadData payload)
        {
            EjectStandardBlockPayload(world, pos, payload);
        }

        public bool IsNonPocketable(IWorldAccessor world, ItemStack stack) => HasAnyBagSlotItem(stack);
    }

    private sealed class BarrelCargoAdapter : ICargoAdapter
    {
        public string AdapterId => "mechanica:barrel";
        public int Priority => 100;

        public bool CanHandleBlock(Block block, BlockEntity? be) => block is BlockBarrel && (be == null || be is BlockEntityBarrel);
        public bool CanHandleStack(ItemStack stack) => stack.Block is BlockBarrel;

        public CargoDescriptor DescribeBlock(IWorldAccessor world, Block block, BlockEntity? be)
        {
            bool hasContentsOrSealed = be is BlockEntityBarrel bbe && (bbe.Sealed || !bbe.Inventory.Empty);
            return new CargoDescriptor(
                CargoKind.Container,
                hasContentsOrSealed ? CargoHandlingTier.CartAndHoist : CargoHandlingTier.HandCarriable,
                "barrel",
                SlingVisualProfile.Barrel,
                RequiresTwoBlocksHigh: false,
                AllowsMountedUseWhileSuspended: false);
        }

        public CargoDescriptor DescribeStack(IWorldAccessor world, ItemStack stack)
        {
            bool hasContents = CargoFixBridge.HasBarrelContentsOrSealed(world?.Api, stack);
            return new CargoDescriptor(
                CargoKind.Container,
                hasContents ? CargoHandlingTier.CartAndHoist : CargoHandlingTier.HandCarriable,
                "barrel",
                SlingVisualProfile.Barrel,
                RequiresTwoBlocksHigh: false,
                AllowsMountedUseWhileSuspended: false);
        }

        public SlingVisualProfile GetSlingProfile(IWorldAccessor world, CranePayloadData payload) => SlingVisualProfile.Barrel;
        public string? GetCategoryCode(IWorldAccessor world, CranePayloadData payload) => "barrel";

        public CranePayloadData? CaptureFromWorld(IWorldAccessor world, BlockPos pos, Block block, BlockEntity be, float pickupJibYaw)
        {
            var tree = new TreeAttribute();
            be.ToTreeAttributes(tree);
            ScrubWorldCoordinates(tree);

            string fullCode = block.Code.ToString();
            tree.SetString("blockCode", fullCode);
            tree.SetString("forBlockCode", fullCode);

            return new CranePayloadData
            {
                BlockCode = fullCode,
                AttributesBytes = tree.ToBytes(),
                OriginalMeshAngle = tree.GetFloat("meshAngle", 0f),
                PickupJibYaw = CraneKinematics.NormalizeYaw(pickupJibYaw)
            };
        }

        public bool RestoreToWorld(IWorldAccessor world, ICoreServerAPI? sapi, BlockPos targetPos, Block block, BlockEntity placedBe, CranePayloadData payload, float jibYaw)
        {
            TreeAttribute restored = TreeAttribute.CreateFromBytes(payload.AttributesBytes);
            restored.SetInt("posx", targetPos.X);
            restored.SetInt("posy", targetPos.InternalY);
            restored.SetInt("posz", targetPos.Z);
            restored.SetString("blockCode", payload.BlockCode);
            restored.SetString("forBlockCode", payload.BlockCode);

            placedBe.FromTreeAttributes(restored, world);
            if (placedBe is BlockEntityContainer containerEntity && containerEntity.Inventory != null)
            {
                containerEntity.Inventory.Pos = targetPos.Copy();
            }
            placedBe.MarkDirty(true);
            return true;
        }

        public ItemStack? ConvertPayloadToStowedStack(IWorldAccessor world, CranePayloadData payload)
        {
            Block? block = world.GetBlock(new AssetLocation(payload.BlockCode));
            if (block == null || block.Id == 0) return null;

            TreeAttribute tree = payload.AttributesBytes.Length > 0
                ? TreeAttribute.CreateFromBytes(payload.AttributesBytes)
                : new TreeAttribute();
            ScrubWorldCoordinates(tree);

            var stack = new ItemStack(block);
            CargoFixBridge.SaveBarrelTreeToStack(world.Api, stack, tree.ToBytes(), tree.GetBool("sealed"));
            return stack;
        }

        public CranePayloadData? ConvertStowedStackToPayload(IWorldAccessor world, ItemStack stack, float pickupJibYaw)
        {
            if (stack.Block is not BlockBarrel barrel) return null;
            string fullCode = barrel.Code.ToString();
            byte[]? bytes = CargoFixBridge.GetBarrelTreeBytes(world.Api, stack);

            TreeAttribute tree;
            if (bytes != null && bytes.Length > 0)
            {
                tree = TreeAttribute.CreateFromBytes(bytes);
                ScrubWorldCoordinates(tree);
            }
            else
            {
                tree = new TreeAttribute();
                var inv = new TreeAttribute();
                inv.SetInt("qslots", 2);
                inv["slots"] = new TreeAttribute();
                tree["inventory"] = inv;
                tree.SetBool("sealed", stack.Attributes?.GetBool("sealed") == true);
            }

            tree.SetString("blockCode", fullCode);
            tree.SetString("forBlockCode", fullCode);

            return new CranePayloadData
            {
                BlockCode = fullCode,
                AttributesBytes = tree.ToBytes(),
                OriginalMeshAngle = 0f,
                PickupJibYaw = CraneKinematics.NormalizeYaw(pickupJibYaw)
            };
        }

        public void EjectSuspended(IWorldAccessor world, Vec3d pos, CranePayloadData payload)
        {
            Block? block = world.GetBlock(new AssetLocation(payload.BlockCode));
            if (block is not BlockBarrel barrel)
            {
                EjectStandardBlockPayload(world, pos, payload);
                return;
            }

            if (payload.AttributesBytes == null || payload.AttributesBytes.Length == 0)
            {
                world.SpawnItemEntity(new ItemStack(barrel), pos);
                return;
            }

            try
            {
                TreeAttribute tree = TreeAttribute.CreateFromBytes(payload.AttributesBytes);
                bool isSealed = tree.GetBool("sealed");
                ITreeAttribute? slotsTree = tree.GetTreeAttribute("inventory")?.GetTreeAttribute("slots");
                ItemStack? solid = slotsTree?.GetItemstack("0");
                solid?.ResolveBlockOrItem(world);
                ItemStack? liquid = slotsTree?.GetItemstack("1");
                liquid?.ResolveBlockOrItem(world);

                if (isSealed)
                {
                    var droppedBarrel = new ItemStack(barrel);
                    barrel.SetContents(droppedBarrel, new ItemStack?[] { solid, liquid });
                    droppedBarrel.Attributes.SetBool("sealed", true);
                    droppedBarrel.Attributes.SetDouble("sealedSinceTotalHours", tree.GetDouble("sealedSinceTotalHours", 0.0));
                    world.SpawnItemEntity(droppedBarrel, pos);
                }
                else
                {
                    world.SpawnItemEntity(new ItemStack(barrel), pos);
                    if (solid != null && solid.StackSize > 0)
                    {
                        world.SpawnItemEntity(solid.Clone(), pos);
                    }
                }
            }
            catch
            {
                world.SpawnItemEntity(new ItemStack(barrel), pos);
            }
        }

        public bool IsNonPocketable(IWorldAccessor world, ItemStack stack)
        {
            return CargoFixBridge.HasBarrelContentsOrSealed(world?.Api, stack);
        }
    }

    /// <summary>
    /// Declarative JSON opt-in adapter for sibling mods (e.g. Naturalia) or third-party mods
    /// via `attributes.mechanicaCargo: { tier: 1, category: "crate", sling: "box", twoBlocksHigh: false }`.
    /// </summary>
    private sealed class AttributeCargoAdapter : ICargoAdapter
    {
        public string AdapterId => "mechanica:attribute-optin";
        public int Priority => 10;

        public bool CanHandleBlock(Block block, BlockEntity? be)
        {
            return block.Attributes?["mechanicaCargo"]?.Exists == true && (be == null || be is BlockEntityContainer);
        }

        public bool CanHandleStack(ItemStack stack)
        {
            return stack.Collectible?.Attributes?["mechanicaCargo"]?.Exists == true;
        }

        public CargoDescriptor DescribeBlock(IWorldAccessor world, Block block, BlockEntity? be)
        {
            return ParseAttr(block.Attributes["mechanicaCargo"], block.Code?.ToShortString() ?? "cargo");
        }

        public CargoDescriptor DescribeStack(IWorldAccessor world, ItemStack stack)
        {
            return ParseAttr(stack.Collectible.Attributes["mechanicaCargo"], stack.Collectible.Code?.ToShortString() ?? "cargo");
        }

        private static CargoDescriptor ParseAttr(JsonObject cfg, string fallbackCat)
        {
            int tierInt = Math.Clamp(cfg["tier"].AsInt(1), 0, 2);
            string cat = cfg["category"].AsString(fallbackCat);
            string slingStr = cfg["sling"].AsString("box");
            bool twoHigh = cfg["twoBlocksHigh"].AsBool(false);

            SlingVisualProfile sling = slingStr.ToLowerInvariant() switch
            {
                "barrel" => SlingVisualProfile.Barrel,
                "vessel" => SlingVisualProfile.StorageVessel,
                "shackle" => SlingVisualProfile.BuiltInShackle,
                "net" => SlingVisualProfile.IrregularNet,
                "none" => SlingVisualProfile.None,
                _ => SlingVisualProfile.BoxCrate
            };

            return new CargoDescriptor(
                CargoKind.Container,
                (CargoHandlingTier)tierInt,
                cat,
                sling,
                twoHigh,
                AllowsMountedUseWhileSuspended: false);
        }

        public SlingVisualProfile GetSlingProfile(IWorldAccessor world, CranePayloadData payload)
        {
            Block? b = world.GetBlock(new AssetLocation(payload.BlockCode));
            return b?.Attributes?["mechanicaCargo"]?.Exists == true
                ? ParseAttr(b.Attributes["mechanicaCargo"], "cargo").SlingProfile
                : SlingVisualProfile.BoxCrate;
        }

        public string? GetCategoryCode(IWorldAccessor world, CranePayloadData payload)
        {
            Block? b = world.GetBlock(new AssetLocation(payload.BlockCode));
            if (b == null) return null;
            return b.Attributes?["mechanicaCargo"]?["category"].AsString()
                ?? IAttachableToEntity.FromCollectible(b)?.GetCategoryCode(new ItemStack(b));
        }

        public CranePayloadData? CaptureFromWorld(IWorldAccessor world, BlockPos pos, Block block, BlockEntity be, float pickupJibYaw)
        {
            var tree = new TreeAttribute();
            be.ToTreeAttributes(tree);
            ScrubWorldCoordinates(tree);

            string fullCode = block.Code.ToString();
            tree.SetString("blockCode", fullCode);
            tree.SetString("forBlockCode", fullCode);

            return new CranePayloadData
            {
                BlockCode = fullCode,
                AttributesBytes = tree.ToBytes(),
                OriginalMeshAngle = tree.GetFloat("meshAngle", 0f),
                PickupJibYaw = CraneKinematics.NormalizeYaw(pickupJibYaw)
            };
        }

        public bool RestoreToWorld(IWorldAccessor world, ICoreServerAPI? sapi, BlockPos targetPos, Block block, BlockEntity placedBe, CranePayloadData payload, float jibYaw)
        {
            TreeAttribute restored = TreeAttribute.CreateFromBytes(payload.AttributesBytes);
            restored.SetInt("posx", targetPos.X);
            restored.SetInt("posy", targetPos.InternalY);
            restored.SetInt("posz", targetPos.Z);
            restored.SetString("blockCode", payload.BlockCode);
            restored.SetString("forBlockCode", payload.BlockCode);
            placedBe.FromTreeAttributes(restored, world);
            if (placedBe is BlockEntityContainer ce && ce.Inventory != null)
            {
                ce.Inventory.Pos = targetPos.Copy();
            }
            placedBe.MarkDirty(true);
            return true;
        }

        public ItemStack? ConvertPayloadToStowedStack(IWorldAccessor world, CranePayloadData payload)
        {
            Block? block = world.GetBlock(new AssetLocation(payload.BlockCode));
            if (block == null || block.Id == 0) return null;
            TreeAttribute tree = payload.AttributesBytes.Length > 0
                ? TreeAttribute.CreateFromBytes(payload.AttributesBytes)
                : new TreeAttribute();
            var stack = new ItemStack(block);
            int qtySlots = block.Attributes?["quantitySlots"]?.AsInt(16) ?? 16;
            CopyBlockEntityInventoryToHeldBag(world, tree, stack, qtySlots);
            return stack;
        }

        public CranePayloadData? ConvertStowedStackToPayload(IWorldAccessor world, ItemStack stack, float pickupJibYaw)
        {
            if (stack.Block == null) return null;
            string fullCode = stack.Block.Code.ToString();
            int qtySlots = stack.Block.Attributes?["quantitySlots"]?.AsInt(16) ?? 16;
            var tree = new TreeAttribute();
            tree.SetString("blockCode", fullCode);
            tree.SetString("forBlockCode", fullCode);
            CopyHeldBagToBlockEntityInventory(world, stack, tree, qtySlots);
            return new CranePayloadData
            {
                BlockCode = fullCode,
                AttributesBytes = tree.ToBytes(),
                OriginalMeshAngle = 0f,
                PickupJibYaw = CraneKinematics.NormalizeYaw(pickupJibYaw)
            };
        }

        public void EjectSuspended(IWorldAccessor world, Vec3d pos, CranePayloadData payload)
        {
            EjectStandardBlockPayload(world, pos, payload);
        }

        public bool IsNonPocketable(IWorldAccessor world, ItemStack stack)
        {
            return stack.Collectible.Attributes["mechanicaCargo"]["tier"].AsInt(1) >= (int)CargoHandlingTier.CartAndHoist;
        }
    }
}
