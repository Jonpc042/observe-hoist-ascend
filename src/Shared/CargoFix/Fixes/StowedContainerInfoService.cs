using System;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

/// <summary>
/// Builds vanilla-ground-parity hover titles/info text and resolves inherited open/close sounds
/// for stowed containers inside attachable cargo slots.
/// </summary>
internal static class StowedContainerInfoService
{
    public static bool TryGetStowedContainerTitle(
        ItemSlot? slot,
        CargoFixElectionResult election,
        out string title)
    {
        title = string.Empty;
        ItemStack? stack = slot?.Itemstack;
        Block? block = stack?.Block;
        if (stack == null || block == null) return false;

        bool isSupported = block is BlockCrate
            || (block is BlockBarrel && election.EnableBoatableBarrels)
            || IsHeldBagContainer(block, stack);

        if (!isSupported) return false;

        title = stack.GetName();
        return !string.IsNullOrEmpty(title);
    }

    public static bool TryBuildStowedContainerInfo(
        ICoreClientAPI? capi,
        Entity? entity,
        ItemSlot? slot,
        CargoFixElectionResult election,
        StringBuilder sb)
    {
        if (capi == null || entity == null || sb == null) return false;

        ItemStack? stack = slot?.Itemstack;
        Block? block = stack?.Block;
        if (stack == null || block == null) return false;

        bool isCrate = block is BlockCrate;
        bool isBarrel = block is BlockBarrel && election.EnableBoatableBarrels;
        bool isBag = !isCrate && !isBarrel && IsHeldBagContainer(block, stack);

        if (!isCrate && !isBarrel && !isBag) return false;

        AppendExtendedAttachPointDebugLine(capi, entity, sb);

        if (isCrate)
        {
            SummarizeCrateStack(capi.World, stack, out int totalCount, out string? firstItemName);
            if (totalCount > 0 && !string.IsNullOrEmpty(firstItemName))
            {
                sb.AppendLine(Lang.Get("Contents: {0}x{1}", totalCount, firstItemName));
            }
            else
            {
                sb.AppendLine(Lang.Get("Empty"));
            }

            AppendPerishRateLine(capi, entity, sb);
            AppendBlockDesc(block, sb);
            return true;
        }

        if (isBarrel)
        {
            StowedBarrelService.AppendBarrelInfoText(capi, capi.World, stack, sb);
            AppendBlockDesc(block, sb);
            return true;
        }

        AppendPerishRateLine(capi, entity, sb);
        AppendBlockDesc(block, sb);
        return true;
    }

    public static bool TryResolveOpenCloseSounds(
        ItemStack? stack,
        out AssetLocation? openSound,
        out AssetLocation? closeSound)
    {
        openSound = null;
        closeSound = null;
        if (stack?.Collectible == null) return false;

        JsonObject? attrs = stack.Block?.Attributes ?? stack.Collectible.Attributes;
        string domain = stack.Collectible.Code?.Domain ?? "game";
        string? type = stack.Attributes?.GetString("type") ?? attrs?["defaultType"]?.AsString();

        string? os = (type != null ? attrs?["typedOpenSound"]?[type]?.AsString() : null)
            ?? attrs?["openSound"]?.AsString();
        string? cs = (type != null ? attrs?["typedCloseSound"]?[type]?.AsString() : null)
            ?? attrs?["closeSound"]?.AsString();

        if (!string.IsNullOrEmpty(os))
        {
            openSound = AssetLocation.Create(os, domain);
        }

        if (!string.IsNullOrEmpty(cs))
        {
            closeSound = AssetLocation.Create(cs, domain);
        }

        if (stack.Block is BlockGenericTypedContainer)
        {
            openSound ??= new AssetLocation("game:sounds/block/chestopen");
            closeSound ??= new AssetLocation("game:sounds/block/chestclose");
        }

        return openSound != null || closeSound != null;
    }

    public static bool TryResolveGroundGuiAttributes(
        ItemStack? stack,
        out string? dialogTitleLangCode,
        out int columns)
    {
        dialogTitleLangCode = null;
        columns = 4;
        Block? block = stack?.Block;
        if (stack == null || block == null) return false;

        JsonObject? attrs = block.Attributes;
        string? type = stack.Attributes?.GetString("type") ?? attrs?["defaultType"]?.AsString();

        string? rawTitle = (type != null ? attrs?["dialogTitleLangCode"]?[type]?.AsString() : null)
            ?? attrs?["dialogTitleLangCode"]?.AsString();
        dialogTitleLangCode = string.IsNullOrWhiteSpace(rawTitle) ? null : rawTitle;

        int? typedCols = type != null ? attrs?["quantityColumns"]?[type]?.AsInt(0) : null;
        int? scalarCols = attrs?["quantityColumns"]?.AsInt(0);
        columns = typedCols > 0 ? typedCols.Value : (scalarCols > 0 ? scalarCols.Value : 4);

        return block is BlockGenericTypedContainer
            || dialogTitleLangCode != null
            || IsHeldBagContainer(block, stack);
    }

    public static string ResolveGroundGuiTitle(ItemStack stack, string? dialogTitleLangCode)
    {
        return !string.IsNullOrEmpty(dialogTitleLangCode)
            ? Lang.Get(dialogTitleLangCode)
            : stack.GetName();
    }

    public static void SummarizeCrateStack(
        IWorldAccessor? world,
        ItemStack? crateStack,
        out int totalCount,
        out string? firstItemName)
    {
        totalCount = 0;
        firstItemName = null;

        ITreeAttribute? backPackTree = crateStack?.Attributes?.GetTreeAttribute("backpack");
        ITreeAttribute? slotsTree = backPackTree?.GetTreeAttribute("slots");
        if (slotsTree == null) return;

        foreach (var entry in slotsTree.SortedCopy())
        {
            if (entry.Value?.GetValue() is not ItemStack contentStack || contentStack.StackSize <= 0)
            {
                continue;
            }

            if (world != null)
            {
                contentStack.ResolveBlockOrItem(world);
            }

            totalCount += contentStack.StackSize;
            if (firstItemName == null && contentStack.Collectible != null)
            {
                firstItemName = world != null
                    ? contentStack.GetName()
                    : contentStack.Collectible.Code?.ToShortString();
            }
        }
    }

    public static float ComputePerishRateAtPos(ICoreAPI? api, BlockPos? pos)
    {
        if (api?.World?.BlockAccessor == null || pos == null) return 1f;

        RoomRegistry? roomReg = api.ModLoader?.GetModSystem<RoomRegistry>();
        if (roomReg == null) return 1f;

        BlockPos seaLevelPos = pos.Copy();
        seaLevelPos.Y = api.World.SeaLevel;

        float temperature = api.World.BlockAccessor
            .GetClimateAt(seaLevelPos, EnumGetClimateMode.ForSuppliedDate_TemperatureOnly, api.World.Calendar.TotalDays)
            .Temperature;

        Room? room = roomReg.GetRoomForPosition(pos);
        if (room == null) return 1f;

        float soilTempWeight = 0f;
        float skyLightProportion = (float)room.SkylightCount / Math.Max(1, room.SkylightCount + room.NonSkylightCount);

        if (room.IsSmallRoom)
        {
            soilTempWeight = 1f;
            soilTempWeight -= 0.4f * skyLightProportion;
            soilTempWeight -= 0.5f * GameMath.Clamp((float)room.NonCoolingWallCount / Math.Max(1, room.CoolingWallCount), 0f, 1f);
        }

        int lightLevel = api.World.BlockAccessor.GetLightLevel(pos, EnumLightLevelType.OnlySunLight);

        float lightImportance = 0.1f;
        if (room.IsSmallRoom)
        {
            lightImportance += 0.3f * soilTempWeight + 1.75f * skyLightProportion;
        }
        else if (room.ExitCount <= 0.1f * (room.CoolingWallCount + room.NonCoolingWallCount))
        {
            lightImportance += 1.25f * skyLightProportion;
        }
        else
        {
            lightImportance += 0.5f * skyLightProportion;
        }

        lightImportance = GameMath.Clamp(lightImportance, 0f, 1.5f);
        float airTemp = temperature + GameMath.Clamp(lightLevel - 11, 0, 10) * lightImportance;

        const float cellarTemp = 5f;
        float hereTemp = Math.Min(GameMath.Lerp(airTemp, cellarTemp, soilTempWeight), airTemp);

        return Math.Max(0.1f, Math.Min(2.4f, (float)Math.Pow(3, hereTemp / 19f - 1.2f) - 0.1f));
    }

    private static bool IsHeldBagContainer(Block block, ItemStack stack)
    {
        IHeldBag? bag = stack.Collectible?.GetCollectibleInterface<IHeldBag>();
        return bag != null && bag.GetQuantitySlots(stack) > 0;
    }

    private static void AppendExtendedAttachPointDebugLine(ICoreClientAPI capi, Entity entity, StringBuilder sb)
    {
        if (!capi.Settings.Bool["extendedDebugInfo"]) return;

        EntitySelection? sel = capi.World?.Player?.CurrentEntitySelection;
        if (sel == null || sel.Entity != entity || sel.SelectionBoxIndex <= 0) return;

        EntityBehaviorSelectionBoxes? selBoxes = entity.GetBehavior<EntityBehaviorSelectionBoxes>();
        int hitIndex = sel.SelectionBoxIndex - 1;
        if (selBoxes == null || hitIndex < 0 || hitIndex >= selBoxes.selectionBoxes.Length) return;

        string? apCode = selBoxes.selectionBoxes[hitIndex]?.AttachPoint?.Code;
        if (!string.IsNullOrEmpty(apCode))
        {
            sb.AppendLine("<font color=\"#bbbbbb\">looking at AP " + apCode + "</font>");
        }
    }

    private static void AppendPerishRateLine(ICoreClientAPI capi, Entity entity, StringBuilder sb)
    {
        float rate = ComputePerishRateAtPos(capi, entity.Pos.AsBlockPos);
        sb.AppendLine(Lang.Get("Stored food perish speed: {0}x", Math.Round(rate, 2)));
    }

    private static void AppendBlockDesc(Block block, StringBuilder sb)
    {
        if (block.Code == null) return;

        string descLangCode = block.Code.Domain + ":blockdesc-" + block.Code.Path;
        string desc = Lang.GetMatching(descLangCode);
        if (desc != descLangCode && !string.IsNullOrWhiteSpace(desc))
        {
            sb.AppendLine(desc);
        }
    }
}
