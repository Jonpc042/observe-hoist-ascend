using System;
using System.Collections.Generic;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

/// <summary>
/// Instance-scoped (per ICoreAPI) manager for Barrels stowed inside Carrier Cargo Slots:
/// serialization (with legacy "mechanicaBarrelTree" read-fallback), liquid transfers,
/// sealed recipe auto-completion, hover info, and live interactive GUI sessions.
/// </summary>
internal sealed class StowedBarrelService
{
    public const int PacketOffsetBase = 65536;
    public const int PacketStridePerSlot = 2048;
    public const int LocalPacketClose = 1001;
    public const int LocalPacketOpen = 1002;
    public const int LocalPacketSeal = 1003;

    public sealed class StowedBarrelSession
    {
        public long EntityId { get; }
        public int SlotIndex { get; }
        public int CapacityLitres { get; set; }
        public InventoryGeneric Inventory { get; }
        public bool Sealed { get; set; }
        public double SealedSinceTotalHours { get; set; }
        public string? SealedRecipeCode { get; set; }
        public BarrelRecipe? CurrentRecipe { get; set; }
        public int CurrentOutSize { get; set; }
        public bool IgnoreSlotChange { get; set; }
        public IPlayer? ActivePlayer { get; set; }
        public bool CanSeal => CurrentRecipe != null && CurrentRecipe.SealHours > 0;

        public StowedBarrelSession(long entityId, int slotIndex, ICoreAPI api, int capacityLitres)
        {
            EntityId = entityId;
            SlotIndex = slotIndex;
            CapacityLitres = capacityLitres;
            Inventory = new InventoryGeneric(
                2,
                $"stowedbarrel-{entityId}-{slotIndex}",
                api,
                (id, self) => id == 0
                    ? new ItemSlotBarrelInput(self)
                    : new ItemSlotLiquidOnly(self, capacityLitres));

            if (Inventory[1] is ItemSlotLiquidOnly liquidSlot)
            {
                liquidSlot.CapacityLitres = capacityLitres;
            }
            Inventory.BaseWeight = 1f;
            Inventory.OnGetSuitability = GetSuitability;
        }

        private float GetSuitability(ItemSlot sourceSlot, ItemSlot targetSlot, bool isMerge)
        {
            if (targetSlot == Inventory[1] && !Inventory[0].Empty && sourceSlot.Itemstack != null)
            {
                ItemStack currentStack = Inventory[0].Itemstack;
                ItemStack testStack = sourceSlot.Itemstack;
                if (currentStack.Collectible.Equals(currentStack, testStack, GlobalConstants.IgnoredStackAttributes))
                {
                    return -1f;
                }
            }

            return (isMerge ? Inventory.BaseWeight + 3f : Inventory.BaseWeight + 1f)
                + (sourceSlot.Inventory is InventoryBasePlayer ? 1f : 0f);
        }
    }

    private sealed record SessionKey(long EntityId, int SlotIndex);

    private readonly CargoFixRuntime runtime;
    private readonly Dictionary<SessionKey, StowedBarrelSession> serverSessions = new();

    public StowedBarrelService(CargoFixRuntime runtime)
    {
        this.runtime = runtime;
    }

    public void ClearAllSessions()
    {
        serverSessions.Clear();
    }

    public static byte[]? GetBarrelTreeBytes(ItemStack? stack)
    {
        if (stack?.Attributes == null) return null;
        return stack.Attributes.GetBytes(CargoFixConstants.BarrelTreeAttributeKey, null)
            ?? stack.Attributes.GetBytes(CargoFixConstants.LegacyBarrelTreeAttributeKey, null);
    }

    public static StowedBarrelSession CreateAndLoadSession(ICoreAPI api, long entityId, int slotIndex, ItemStack barrelStack, IPlayer? forPlayer = null)
    {
        int capacity = barrelStack?.Block?.Attributes?["capacityLitres"]?.AsInt(50) ?? 50;
        var session = new StowedBarrelSession(entityId, slotIndex, api, capacity);
        LoadFromStack(api, barrelStack!, session, forPlayer);
        return session;
    }

    public static void LoadFromStack(ICoreAPI api, ItemStack barrelStack, StowedBarrelSession target, IPlayer? forPlayer = null)
    {
        if (barrelStack == null || target == null) return;

        target.IgnoreSlotChange = true;
        try
        {
            target.CapacityLitres = barrelStack.Block?.Attributes?["capacityLitres"]?.AsInt(50) ?? 50;
            if (target.Inventory[1] is ItemSlotLiquidOnly liquidSlot)
            {
                liquidSlot.CapacityLitres = target.CapacityLitres;
            }

            byte[]? bytes = GetBarrelTreeBytes(barrelStack);
            TreeAttribute? tree = null;
            if (bytes != null && bytes.Length > 0)
            {
                try
                {
                    tree = TreeAttribute.CreateFromBytes(bytes);
                }
                catch
                {
                    tree = null;
                }
            }

            target.Inventory[0].Itemstack = null;
            target.Inventory[1].Itemstack = null;

            ITreeAttribute? invTree = tree?.GetTreeAttribute("inventory");
            if (invTree != null)
            {
                target.Inventory.FromTreeAttributes(invTree);
                if (api?.World != null)
                {
                    target.Inventory.ResolveBlocksOrItems();
                }
            }

            target.Sealed = (tree?.GetBool("sealed") == true) || (barrelStack.Attributes?.GetBool("sealed") == true);
            target.SealedSinceTotalHours = tree?.GetDouble("sealedSinceTotalHours", 0.0) ?? 0.0;
            target.SealedRecipeCode = target.Sealed ? tree?.GetString("sealedRecipeCode") : null;
        }
        finally
        {
            target.IgnoreSlotChange = false;
        }

        EvaluateRecipes(api, target, allowCraft: false, forPlayer: forPlayer);
    }

    public static void SaveToStack(ItemStack barrelStack, StowedBarrelSession session)
    {
        if (barrelStack == null || session == null) return;

        var tree = new TreeAttribute();
        byte[]? prevBytes = GetBarrelTreeBytes(barrelStack);
        if (prevBytes != null && prevBytes.Length > 0)
        {
            try
            {
                tree = TreeAttribute.CreateFromBytes(prevBytes);
            }
            catch
            {
                tree = new TreeAttribute();
            }
        }

        string blockCode = barrelStack.Block?.Code?.ToString() ?? "game:barrel";
        tree.SetString("blockCode", blockCode);
        tree.SetString("forBlockCode", blockCode);
        tree.SetBool("sealed", session.Sealed);
        tree.SetDouble("sealedSinceTotalHours", session.SealedSinceTotalHours);
        if (session.Sealed && !string.IsNullOrEmpty(session.SealedRecipeCode))
        {
            tree.SetString("sealedRecipeCode", session.SealedRecipeCode);
        }
        else
        {
            tree.RemoveAttribute("sealedRecipeCode");
        }

        var invTree = new TreeAttribute();
        session.Inventory.ToTreeAttributes(invTree);
        tree["inventory"] = invTree;

        barrelStack.Attributes.SetBytes(CargoFixConstants.BarrelTreeAttributeKey, tree.ToBytes());
        barrelStack.Attributes.RemoveAttribute(CargoFixConstants.LegacyBarrelTreeAttributeKey);
        barrelStack.Attributes.SetBool("sealed", session.Sealed);
    }

    public static bool EvaluateRecipes(ICoreAPI api, StowedBarrelSession session, bool allowCraft, IPlayer? forPlayer = null)
    {
        if (api == null || session == null) return false;
        return EvaluateRecipeList(api, api.GetBarrelRecipes(), session, allowCraft, forPlayer);
    }

    internal static (bool Matched, int OutSize) MatchRecipeForPlayer(BarrelRecipe recipe, ItemSlot[] inputSlots, IPlayer? forPlayer)
    {
        if (forPlayer != null)
        {
            if (forPlayer.Entity?.Api != null)
            {
                bool matched = recipe.Matches(forPlayer, inputSlots, out int outSize);
                return (matched, outSize);
            }

            if (!string.IsNullOrEmpty(recipe.RequiresTrait))
            {
                return (false, 0);
            }
        }

        bool fallbackMatched = recipe.Matches(inputSlots, out int fallbackOutSize);
        return (fallbackMatched, fallbackOutSize);
    }

    internal static bool EvaluateRecipeList(
        ICoreAPI? api,
        IReadOnlyList<BarrelRecipe>? recipes,
        StowedBarrelSession session,
        bool allowCraft,
        IPlayer? forPlayer = null,
        System.Func<BarrelRecipe, ItemSlot[], IPlayer?, (bool Matched, int OutSize)>? recipeMatcher = null)
    {
        if (session == null) return false;

        ItemSlot[] inputSlots = { session.Inventory[0], session.Inventory[1] };
        session.CurrentRecipe = null;
        session.CurrentOutSize = 0;

        if (recipes == null || recipes.Count == 0) return false;

        System.Func<BarrelRecipe, ItemSlot[], IPlayer?, (bool Matched, int OutSize)> matcher = recipeMatcher ?? MatchRecipeForPlayer;

        if (forPlayer != null)
        {
            for (int i = 0; i < recipes.Count; i++)
            {
                BarrelRecipe recipe = recipes[i];
                (bool matched, int outSize) = matcher(recipe, inputSlots, forPlayer);
                if (!matched) continue;
                return ApplyMatchedRecipe(api, session, recipe, outSize, inputSlots, allowCraft);
            }

            return false;
        }

        if (session.Sealed)
        {
            if (!string.IsNullOrEmpty(session.SealedRecipeCode))
            {
                for (int i = 0; i < recipes.Count; i++)
                {
                    BarrelRecipe recipe = recipes[i];
                    if (recipe.SealHours <= 0 || !string.Equals(recipe.Code, session.SealedRecipeCode, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    (bool matched, int outSize) = matcher(recipe, inputSlots, null);
                    if (!matched) continue;
                    return ApplyMatchedRecipe(api, session, recipe, outSize, inputSlots, allowCraft);
                }

                for (int i = 0; i < recipes.Count; i++)
                {
                    BarrelRecipe recipe = recipes[i];
                    if (recipe.SealHours <= 0 || !string.IsNullOrEmpty(recipe.RequiresTrait))
                    {
                        continue;
                    }

                    (bool matched, int outSize) = matcher(recipe, inputSlots, null);
                    if (!matched) continue;
                    return ApplyMatchedRecipe(api, session, recipe, outSize, inputSlots, allowCraft);
                }

                return false;
            }

            for (int i = 0; i < recipes.Count; i++)
            {
                BarrelRecipe recipe = recipes[i];
                if (recipe.SealHours <= 0) continue;

                (bool matched, int outSize) = matcher(recipe, inputSlots, null);
                if (!matched) continue;
                return ApplyMatchedRecipe(api, session, recipe, outSize, inputSlots, allowCraft);
            }

            return false;
        }

        for (int i = 0; i < recipes.Count; i++)
        {
            BarrelRecipe recipe = recipes[i];
            if (recipe.SealHours <= 0 || !string.IsNullOrEmpty(recipe.RequiresTrait))
            {
                continue;
            }

            (bool matched, int outSize) = matcher(recipe, inputSlots, null);
            if (!matched) continue;
            return ApplyMatchedRecipe(api, session, recipe, outSize, inputSlots, allowCraft);
        }

        return false;
    }

    private static bool ApplyMatchedRecipe(
        ICoreAPI? api,
        StowedBarrelSession session,
        BarrelRecipe recipe,
        int outSize,
        ItemSlot[] inputSlots,
        bool allowCraft)
    {
        if (recipe.SealHours > 0)
        {
            session.CurrentRecipe = recipe;
            session.CurrentOutSize = outSize;

            if (session.Sealed && allowCraft && api?.Side == EnumAppSide.Server && api.World?.Calendar != null)
            {
                double elapsed = api.World.Calendar.TotalHours - session.SealedSinceTotalHours;
                return TryCraftMatchedRecipe(api, session, recipe, elapsed, inputSlots);
            }

            return false;
        }

        if (allowCraft && api?.Side == EnumAppSide.Server)
        {
            return TryCraftMatchedRecipe(api, session, recipe, 0.0, inputSlots);
        }

        return false;
    }

    private static bool TryCraftMatchedRecipe(
        ICoreAPI api,
        StowedBarrelSession session,
        BarrelRecipe recipe,
        double sealedHours,
        ItemSlot[] inputSlots)
    {
        bool prevIgnore = session.IgnoreSlotChange;
        session.IgnoreSlotChange = true;
        try
        {
            if (!recipe.TryCraftNow(api, sealedHours, inputSlots))
            {
                return false;
            }

            session.Sealed = false;
            session.SealedRecipeCode = null;
            session.Inventory[0].MarkDirty();
            session.Inventory[1].MarkDirty();
            return true;
        }
        finally
        {
            session.IgnoreSlotChange = prevIgnore;
        }
    }

    public static string FormatSealedDurationLine(
        double hoursPassed,
        double sealHours,
        float hoursPerDay,
        System.Func<string, object[], string>? localize = null)
    {
        System.Func<string, object[], string> tr = localize ?? Lang.Get;
        if (hoursPassed < 3)
        {
            hoursPassed = Math.Max(0.0, hoursPassed + 0.2);
        }

        string timePassedText = hoursPassed > 24.0
            ? tr("{0} days", new object[] { Math.Floor(hoursPassed / hoursPerDay * 10.0) / 10.0 })
            : tr("{0} hours", new object[] { Math.Floor(hoursPassed) });

        string timeTotalText = sealHours > 24.0
            ? tr("{0} days", new object[] { Math.Round(sealHours / hoursPerDay, 1) })
            : tr("{0} hours", new object[] { Math.Round(sealHours) });

        return tr("Sealed for {0} / {1}", new object[] { timePassedText, timeTotalText });
    }

    public void TickVehicleBarrels(Entity entity)
    {
        if (entity?.World == null || entity.World.Side != EnumAppSide.Server || !entity.Alive) return;
        EntityBehaviorAttachable? attachable = entity.GetBehavior<EntityBehaviorAttachable>();
        if (attachable == null) return;

        bool anySaved = false;
        for (int i = 0; i < attachable.Inventory.Count; i++)
        {
            ItemSlot slot = attachable.Inventory[i];
            if (slot.Empty || slot.Itemstack?.Block is not BlockBarrel) continue;
            if (!slot.Itemstack.Attributes.GetBool("sealed")) continue;

            if (TickBarrelSlot(entity.World, entity, i, slot, saveVehicle: false))
            {
                anySaved = true;
            }
        }

        if (anySaved)
        {
            attachable.storeInv();
            entity.MarkShapeModified();
            entity.World.BlockAccessor.GetChunkAtBlockPos(entity.Pos.AsBlockPos)?.MarkModified();
        }
    }

    public bool TickBarrelSlot(
        IWorldAccessor world,
        Entity entity,
        int slotIndex,
        ItemSlot barrelSlot,
        bool saveVehicle = true)
    {
        if (world?.Api == null || world.Side != EnumAppSide.Server) return false;
        if (barrelSlot == null || barrelSlot.Empty || barrelSlot.Itemstack?.Block is not BlockBarrel) return false;

        StowedBarrelSession session = GetOrCreateServerSession(world.Api, entity, slotIndex, barrelSlot.Itemstack);
        if (!session.Sealed)
        {
            if (!HasAnyOpened(session.Inventory))
            {
                serverSessions.Remove(new SessionKey(entity.EntityId, slotIndex));
            }
            return false;
        }

        bool changed = EvaluateRecipes(world.Api, session, allowCraft: true, forPlayer: null);
        if (!changed)
        {
            if (!HasAnyOpened(session.Inventory))
            {
                serverSessions.Remove(new SessionKey(entity.EntityId, slotIndex));
            }
            return false;
        }

        SaveToStack(barrelSlot.Itemstack, session);
        barrelSlot.MarkDirty();

        if (saveVehicle)
        {
            entity.GetBehavior<EntityBehaviorAttachable>()?.storeInv();
            entity.MarkShapeModified();
            world.BlockAccessor.GetChunkAtBlockPos(entity.Pos.AsBlockPos)?.MarkModified();
        }

        if (!serverSessions.TryGetValue(new SessionKey(entity.EntityId, slotIndex), out StowedBarrelSession? openSess)
            || !HasAnyOpened(openSess.Inventory))
        {
            serverSessions.Remove(new SessionKey(entity.EntityId, slotIndex));
        }

        return true;
    }

    public bool TryHandleLiquidInteract(
        ICoreServerAPI sapi,
        IServerPlayer fromPlayer,
        Entity entity,
        int slotIndex,
        bool shiftKey,
        bool ctrlKey)
    {
        if (sapi?.World == null || fromPlayer?.Entity == null) return false;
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

        return TryHandleLiquidWithSlot(
            sapi,
            entity,
            slotIndex,
            fromPlayer.InventoryManager?.ActiveHotbarSlot,
            fromPlayer.Entity,
            fromPlayer,
            shiftKey,
            ctrlKey);
    }

    public bool TryHandleLiquidWithSlot(
        ICoreServerAPI sapi,
        Entity entity,
        int slotIndex,
        ItemSlot? hotbarSlot,
        EntityAgent actingEntity,
        IPlayer? player,
        bool shiftKey,
        bool ctrlKey)
    {
        if (sapi?.World == null || entity == null || !entity.Alive || actingEntity == null) return false;

        EntityBehaviorAttachable? attachable = entity.GetBehavior<EntityBehaviorAttachable>();
        if (attachable == null || slotIndex < 0 || slotIndex >= attachable.Inventory.Count) return false;

        ItemSlot barrelSlot = attachable.Inventory[slotIndex];
        if (barrelSlot.Empty || barrelSlot.Itemstack?.Block is not BlockBarrel blockBarrel) return false;

        StowedBarrelSession session = GetOrCreateServerSession(sapi, entity, slotIndex, barrelSlot.Itemstack);
        IPlayer? prevActivePlayer = session.ActivePlayer;
        session.ActivePlayer = player;
        try
        {
            if (session.Sealed && EvaluateRecipes(sapi, session, allowCraft: true, forPlayer: null))
            {
                SaveToStack(barrelSlot.Itemstack, session);
                barrelSlot.MarkDirty();
                attachable.storeInv();
                entity.MarkShapeModified();
            }

            if (session.Sealed) return false;
            if (hotbarSlot == null || hotbarSlot.Empty || hotbarSlot.Itemstack == null) return false;
            if (hotbarSlot.Itemstack.Collectible is not ILiquidInterface liqIface) return false;

            bool singleTake = shiftKey;
            bool singlePut = ctrlKey;
            bool movedAny = false;

            if (liqIface is ILiquidSource objLso && objLso.AllowHeldLiquidTransfer && !singleTake)
            {
                ItemStack? contentToMove = objLso.GetContent(hotbarSlot.Itemstack);
                WaterTightContainableProps? liqProps = contentToMove != null
                    ? BlockLiquidContainerBase.GetContainableProps(contentToMove)
                    : null;

                if (contentToMove != null && liqProps != null && liqProps.Containable && contentToMove.StackSize > 0)
                {
                    float desiredLitres = singlePut ? objLso.TransferSizeLitres : objLso.CapacityLitres;
                    int desiredItems = (int)(liqProps.ItemsPerLitre * desiredLitres);
                    ItemSlot liquidSlot = session.Inventory[1];

                    bool compatible = liquidSlot.Empty
                        || liquidSlot.Itemstack.Equals(sapi.World, contentToMove, GlobalConstants.IgnoredStackAttributes);

                    if (compatible && desiredItems > 0)
                    {
                        int maxItems = (int)(liqProps.ItemsPerLitre * session.CapacityLitres);
                        int curItems = liquidSlot.Empty ? 0 : liquidSlot.StackSize;
                        int moved = Math.Min(maxItems - curItems, Math.Min(desiredItems, contentToMove.StackSize));
                        if (moved > 0)
                        {
                            ItemStack movedPreview = contentToMove.Clone();
                            session.IgnoreSlotChange = true;
                            try
                            {
                                if (liquidSlot.Empty)
                                {
                                    ItemStack inserted = contentToMove.Clone();
                                    inserted.StackSize = moved;
                                    liquidSlot.Itemstack = inserted;
                                }
                                else
                                {
                                    liquidSlot.Itemstack.StackSize += moved;
                                }

                                liquidSlot.MarkDirty();
                            }
                            finally
                            {
                                session.IgnoreSlotChange = false;
                            }

                            blockBarrel.SplitStackAndPerformAction(actingEntity, hotbarSlot, stack =>
                            {
                                objLso.TryTakeContent(stack, moved);
                                return moved;
                            });
                            blockBarrel.DoLiquidMovedEffects(player, movedPreview, moved, BlockLiquidContainerBase.EnumLiquidDirection.Pour);
                            movedAny = true;
                        }
                    }
                }
            }

            if (!movedAny && liqIface is ILiquidSink objLsi && objLsi.AllowHeldLiquidTransfer && !singlePut)
            {
                ItemSlot liquidSlot = session.Inventory[1];
                if (!liquidSlot.Empty && liquidSlot.Itemstack != null)
                {
                    ItemStack ownContent = liquidSlot.Itemstack;
                    ItemStack particlesStack = ownContent.Clone();
                    float desiredLitres = singleTake ? objLsi.TransferSizeLitres : objLsi.CapacityLitres;

                    int moved = blockBarrel.SplitStackAndPerformAction(
                        actingEntity,
                        hotbarSlot,
                        stack => objLsi.TryPutLiquid(stack, ownContent, desiredLitres));

                    if (moved > 0)
                    {
                        session.IgnoreSlotChange = true;
                        try
                        {
                            ownContent.StackSize -= moved;
                            if (ownContent.StackSize <= 0)
                            {
                                liquidSlot.Itemstack = null;
                            }

                            liquidSlot.MarkDirty();
                        }
                        finally
                        {
                            session.IgnoreSlotChange = false;
                        }

                        blockBarrel.DoLiquidMovedEffects(player, particlesStack, moved, BlockLiquidContainerBase.EnumLiquidDirection.Fill);
                        movedAny = true;
                    }
                }
            }

            if (!movedAny) return false;

            EvaluateRecipes(sapi, session, allowCraft: true, forPlayer: player);
            SaveToStack(barrelSlot.Itemstack, session);
            barrelSlot.MarkDirty();
            attachable.storeInv();
            entity.MarkShapeModified();
            sapi.World.BlockAccessor.GetChunkAtBlockPos(entity.Pos.AsBlockPos)?.MarkModified();
            return true;
        }
        finally
        {
            session.ActivePlayer = prevActivePlayer;
            if (!HasAnyOpened(session.Inventory))
            {
                serverSessions.Remove(new SessionKey(entity.EntityId, slotIndex));
            }
        }
    }

    public void HandleInventoryPacket(
        ICoreServerAPI sapi,
        IServerPlayer player,
        Entity entity,
        int slotIndex,
        int packetId,
        byte[] data,
        ref EnumHandling handled,
        Action? onRequireSave)
    {
        int baseOffset = PacketOffsetBase + slotIndex * PacketStridePerSlot;
        if (packetId < baseOffset || packetId >= baseOffset + PacketStridePerSlot) return;

        handled = EnumHandling.PreventSubsequent;
        if (sapi?.World == null || player?.Entity == null || entity == null || !entity.Alive) return;
        if (entity.Pos.XYZ.DistanceTo(player.Entity.Pos.XYZ) > 6.5) return;

        if (!sapi.World.Claims.TryAccess(player, entity.Pos.AsBlockPos, EnumBlockAccessFlags.Use)) return;
        var ownable = entity.GetBehavior<EntityBehaviorOwnable>();
        if (ownable != null && !ownable.IsOwner(player.Entity)) return;

        EntityBehaviorAttachable? attachable = entity.GetBehavior<EntityBehaviorAttachable>();
        if (attachable == null || slotIndex < 0 || slotIndex >= attachable.Inventory.Count) return;

        ItemSlot barrelSlot = attachable.Inventory[slotIndex];
        if (barrelSlot.Empty || barrelSlot.Itemstack?.Block is not BlockBarrel)
        {
            CloseSessionsForSlot(sapi.World, entity, slotIndex);
            return;
        }

        int localId = packetId - baseOffset;

        if (localId == LocalPacketOpen)
        {
            StowedBarrelSession session = GetOrCreateServerSession(sapi, entity, slotIndex, barrelSlot.Itemstack);
            if (session.Sealed && EvaluateRecipes(sapi, session, allowCraft: true, forPlayer: null))
            {
                SaveToStack(barrelSlot.Itemstack, session);
                barrelSlot.MarkDirty();
                onRequireSave?.Invoke();
                entity.MarkShapeModified();
            }

            if (session.Sealed)
            {
                CloseSessionsForSlot(sapi.World, entity, slotIndex);
                return;
            }

            EvaluateRecipes(sapi, session, allowCraft: false, forPlayer: player);
            player.InventoryManager?.OpenInventory(session.Inventory);
            return;
        }

        if (localId == LocalPacketClose)
        {
            CloseSessionForPlayer(player, entity.EntityId, slotIndex);
            return;
        }

        if (localId == LocalPacketSeal)
        {
            TrySealBarrel(sapi, player, entity, slotIndex, barrelSlot, attachable, onRequireSave);
            return;
        }

        if (localId < 1000)
        {
            StowedBarrelSession session = GetOrCreateServerSession(sapi, entity, slotIndex, barrelSlot.Itemstack);
            if (!session.Sealed)
            {
                IPlayer? prevActivePlayer = session.ActivePlayer;
                bool prevIgnore = session.IgnoreSlotChange;
                session.ActivePlayer = player;
                session.IgnoreSlotChange = true;
                try
                {
                    session.Inventory.InvNetworkUtil?.HandleClientPacket(player, localId, data);
                }
                finally
                {
                    session.IgnoreSlotChange = prevIgnore;
                    session.ActivePlayer = prevActivePlayer;
                }

                EvaluateRecipes(sapi, session, allowCraft: true, forPlayer: player);
                SaveToStack(barrelSlot.Itemstack, session);
                barrelSlot.MarkDirty();
                onRequireSave?.Invoke();
                entity.MarkShapeModified();
                sapi.World.BlockAccessor.GetChunkAtBlockPos(entity.Pos.AsBlockPos)?.MarkModified();
            }

            if (!HasAnyOpened(session.Inventory))
            {
                serverSessions.Remove(new SessionKey(entity.EntityId, slotIndex));
            }
        }
    }

    public bool TrySealBarrel(
        ICoreServerAPI sapi,
        IServerPlayer? player,
        Entity entity,
        int slotIndex,
        ItemSlot barrelSlot,
        EntityBehaviorAttachable attachable,
        Action? onRequireSave)
    {
        if (sapi?.World == null || player == null || barrelSlot.Empty || barrelSlot.Itemstack?.Block is not BlockBarrel) return false;

        StowedBarrelSession session = GetOrCreateServerSession(sapi, entity, slotIndex, barrelSlot.Itemstack);
        EvaluateRecipes(sapi, session, allowCraft: false, forPlayer: player);
        if (session.Sealed || !session.CanSeal) return false;

        session.Sealed = true;
        session.SealedSinceTotalHours = sapi.World.Calendar.TotalHours;
        session.SealedRecipeCode = session.CurrentRecipe?.Code;

        SaveToStack(barrelSlot.Itemstack, session);
        barrelSlot.MarkDirty();
        onRequireSave?.Invoke();
        attachable.storeInv();
        entity.MarkShapeModified();
        sapi.World.BlockAccessor.GetChunkAtBlockPos(entity.Pos.AsBlockPos)?.MarkModified();
        sapi.World.PlaySoundAt(new AssetLocation("game:sounds/player/seal"), entity, player, true, 16f, 0.4f);

        CloseSessionsForSlot(sapi.World, entity, slotIndex);
        return true;
    }

    public void CloseSessionForPlayer(IServerPlayer player, long entityId, int slotIndex)
    {
        var key = new SessionKey(entityId, slotIndex);
        if (!serverSessions.TryGetValue(key, out StowedBarrelSession? session)) return;

        player.InventoryManager?.CloseInventory(session.Inventory);
        if (!HasAnyOpened(session.Inventory))
        {
            serverSessions.Remove(key);
        }
    }

    public void CloseSessionsForPlayer(IServerPlayer player)
    {
        if (player == null || serverSessions.Count == 0) return;

        var keys = new List<SessionKey>(serverSessions.Keys);
        for (int i = 0; i < keys.Count; i++)
        {
            SessionKey k = keys[i];
            if (serverSessions.TryGetValue(k, out StowedBarrelSession? session)
                && session.Inventory.HasOpened(player))
            {
                player.InventoryManager?.CloseInventory(session.Inventory);
                if (!HasAnyOpened(session.Inventory))
                {
                    serverSessions.Remove(k);
                }
            }
        }
    }

    public void CloseSessionsForSlot(IWorldAccessor? world, Entity? entity, int slotIndex)
    {
        if (entity == null) return;
        var key = new SessionKey(entity.EntityId, slotIndex);
        if (!serverSessions.TryGetValue(key, out StowedBarrelSession? session)) return;

        if (world != null)
        {
            IPlayer[] players = world.AllOnlinePlayers;
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] is IServerPlayer sp && session.Inventory.HasOpened(sp))
                {
                    sp.InventoryManager?.CloseInventory(session.Inventory);
                    runtime.Network.SendStowedBarrelGuiCloseToClient(sp, entity.EntityId, slotIndex);
                }
            }
        }

        serverSessions.Remove(key);
    }

    /// <summary>
    /// Unpacks a stowed barrel on Carrier death so contents are never silently trapped in an
    /// orphaned ohaBarrelTree ItemStack. Sealed barrels convert to vanilla BlockBarrel item contents;
    /// unsealed barrels spawn solid contents and the empty barrel block item.
    /// </summary>
    public static void EjectStowedBarrelOnCarrierDeath(IWorldAccessor world, ItemSlot barrelSlot, Entity carrier)
    {
        if (world?.Side != EnumAppSide.Server || barrelSlot?.Empty != false || barrelSlot.Itemstack?.Block is not BlockBarrel barrel)
        {
            return;
        }

        ItemStack stack = barrelSlot.Itemstack;
        byte[]? bytes = GetBarrelTreeBytes(stack);
        if (bytes == null || bytes.Length == 0)
        {
            return;
        }

        try
        {
            TreeAttribute tree = TreeAttribute.CreateFromBytes(bytes);
            bool isSealed = tree.GetBool("sealed") || stack.Attributes.GetBool("sealed");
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
                world.SpawnItemEntity(droppedBarrel, carrier.Pos.XYZ);
            }
            else
            {
                world.SpawnItemEntity(new ItemStack(barrel), carrier.Pos.XYZ);
                if (solid != null && solid.StackSize > 0)
                {
                    world.SpawnItemEntity(solid.Clone(), carrier.Pos.XYZ);
                }
            }

            barrelSlot.Itemstack = null;
            barrelSlot.MarkDirty();
        }
        catch
        {
            world.SpawnItemEntity(new ItemStack(barrel), carrier.Pos.XYZ);
            barrelSlot.Itemstack = null;
            barrelSlot.MarkDirty();
        }
    }

    public static void AppendBarrelInfoText(ICoreAPI? api, IWorldAccessor? world, ItemStack? barrelStack, StringBuilder sb)
    {
        if (api == null || world == null || barrelStack?.Block is not BlockBarrel) return;

        StowedBarrelSession session = CreateAndLoadSession(api, 0, 0, barrelStack);
        ItemSlot inputSlot = session.Inventory[0];
        ItemSlot liquidSlot = session.Inventory[1];

        if (inputSlot.Empty && liquidSlot.Empty)
        {
            sb.AppendLine(Lang.Get("Empty"));
        }
        else
        {
            sb.AppendLine(Lang.Get("Contents:"));
            if (!liquidSlot.Empty && liquidSlot.Itemstack != null)
            {
                WaterTightContainableProps? props = BlockLiquidContainerBase.GetContainableProps(liquidSlot.Itemstack);
                if (props != null)
                {
                    string incontainerName = Lang.Get(
                        liquidSlot.Itemstack.Collectible.Code.Domain + ":incontainer-"
                        + liquidSlot.Itemstack.Class.ToString().ToLowerInvariant() + "-"
                        + liquidSlot.Itemstack.Collectible.Code.Path);
                    float litres = liquidSlot.StackSize / props.ItemsPerLitre;
                    sb.AppendLine(" " + Lang.Get("{0} litres of {1}", litres, incontainerName));
                }
                else
                {
                    sb.AppendLine(" " + Lang.Get("{0}x {1}", liquidSlot.StackSize, liquidSlot.Itemstack.GetName()));
                }
            }

            if (!inputSlot.Empty && inputSlot.Itemstack != null)
            {
                sb.AppendLine(" " + Lang.Get("{0}x {1}", inputSlot.StackSize, inputSlot.Itemstack.GetName()));
            }
        }

        if (session.Sealed && session.CurrentRecipe != null && world.Calendar != null)
        {
            double hoursPassed = world.Calendar.TotalHours - session.SealedSinceTotalHours;
            sb.AppendLine(FormatSealedDurationLine(hoursPassed, session.CurrentRecipe.SealHours, world.Calendar.HoursPerDay));
        }
    }

    private StowedBarrelSession GetOrCreateServerSession(ICoreAPI api, Entity entity, int slotIndex, ItemStack barrelStack)
    {
        var key = new SessionKey(entity.EntityId, slotIndex);
        if (serverSessions.TryGetValue(key, out StowedBarrelSession? existing))
        {
            return existing;
        }

        StowedBarrelSession session = CreateAndLoadSession(api, entity.EntityId, slotIndex, barrelStack);
        session.Inventory.SlotModified += _ =>
        {
            if (session.IgnoreSlotChange || api.Side != EnumAppSide.Server || !entity.Alive) return;
            EntityBehaviorAttachable? attachable = entity.GetBehavior<EntityBehaviorAttachable>();
            if (attachable == null || slotIndex < 0 || slotIndex >= attachable.Inventory.Count) return;

            ItemSlot slot = attachable.Inventory[slotIndex];
            if (slot.Empty || slot.Itemstack?.Block is not BlockBarrel) return;

            EvaluateRecipes(api, session, allowCraft: true, forPlayer: session.ActivePlayer);
            SaveToStack(slot.Itemstack, session);
            slot.MarkDirty();
            attachable.storeInv();
            entity.MarkShapeModified();
            api.World.BlockAccessor.GetChunkAtBlockPos(entity.Pos.AsBlockPos)?.MarkModified();
        };

        serverSessions[key] = session;
        return session;
    }

    private static bool HasAnyOpened(InventoryGeneric inv)
    {
        return inv.openedByPlayerGUIds != null && inv.openedByPlayerGUIds.Count > 0;
    }
}
