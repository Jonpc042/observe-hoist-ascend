#if DEBUG
using System;
using Naturalia.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Naturalia.Testing;

/// <summary>
/// Tier 2 headless server integration suite for Naturalia:
/// - Vanilla Grinding Wheel subclass patch + Clear Quartz / multiple sand variants -> quartzlens (and glass-quartz rejection)
/// - Brass Spyglass tool rack + WallHalves GroundStorable + recipe resolution
/// </summary>
public static class NaturaliaSmokeTestSuite
{
    public static void Run(ICoreServerAPI sapi)
    {
        try
        {
            sapi.Logger.Notification("[Naturalia:SmokeTest] Loaded on VS {0}, modid={1}",
                GameVersion.ShortGameVersion,
                ModConstants.ModId);

            RunAllAssertions(sapi);

            sapi.Logger.Notification("[Naturalia:SmokeTest] PASS");
        }
        catch (Exception ex)
        {
            sapi.Logger.Error("[Naturalia:SmokeTest] FAIL: {0}", ex);
        }
        finally
        {
            sapi.Server.ShutDown();
        }
    }

    private static void RunAllAssertions(ICoreServerAPI sapi)
    {
        BlockPos spawn = sapi.World.DefaultSpawnPosition.AsBlockPos;
        int baseX = spawn.X;
        int baseZ = spawn.Z;
        int baseY = Math.Clamp(spawn.InternalY + 20, 40, sapi.WorldManager.MapSizeY - 20);

        // 1. Verify optics items, blocks & grinding wheel subclass patch
        Block wheelBlock = RequireBlock(sapi.World, "game:grindingwheel-wood-north");
        Assert(wheelBlock is BlockLensGrindingWheel,
            "Vanilla grindingwheel-wood-north must use BlockLensGrindingWheel class");
        Assert(wheelBlock.PlacedPriorityInteract,
            "BlockLensGrindingWheel must set PlacedPriorityInteract for Shift+RMB lens grinding with glass blocks");

        Item quartzLensItem = RequireItem(sapi.World, ModConstants.QuartzLensCode);
        Item spyglassItem = RequireItem(sapi.World, ModConstants.BrassSpyglassCode);
        Assert(spyglassItem.Attributes?["rackable"].AsBool() == true,
            "Brass Spyglass must be rackable on tool racks");
        var groundStorable = spyglassItem.GetBehavior<CollectibleBehaviorGroundStorable>();
        Assert(groundStorable != null && groundStorable.StorageProps.CtrlKey,
            "Brass Spyglass must match vanilla tools with CtrlKey=true WallHalves leaning");

        Item clearQuartz = RequireItem(sapi.World, "game:clearquartz");
        Block quartzGlass = RequireBlock(sapi.World, "game:glass-quartz");
        Block graniteSand = RequireBlock(sapi.World, "game:sand-granite");
        Block sandstoneSand = RequireBlock(sapi.World, "game:sand-sandstone");
        Assert((graniteSand.StorageFlags & EnumItemStorageFlags.Offhand) != 0
            && (sandstoneSand.StorageFlags & EnumItemStorageFlags.Offhand) != 0,
            "Vanilla sand variants must support offhand placement via sand-offhand.json patch");

        // 2. Lens grinding validates Clear Quartz + multiple sand types, and rejects redundant glass-quartz
        var mainSlot = new DummySlot(new ItemStack(clearQuartz, 3));
        var offGraniteSlot = new DummySlot(new ItemStack(graniteSand, 2));
        var offSandstoneSlot = new DummySlot(new ItemStack(sandstoneSand, 2));
        var quartzGlassSlot = new DummySlot(new ItemStack(quartzGlass, 1));
        var wheelPos = new BlockPos(baseX + 4, baseY, baseZ, 0);

        Assert(!BlockBehaviorLensGrinding.TryCompleteLensGrindServer(sapi.World, wheelPos, mainSlot, offGraniteSlot, null, 0f),
            "Lens grinding must fail cleanly when grinding wheel speed is zero");
        Assert(!BlockBehaviorLensGrinding.TryCompleteLensGrindServer(sapi.World, wheelPos, quartzGlassSlot, offGraniteSlot, null, 0.5f),
            "Quartz glass must no longer be accepted as a lens grinding blank");

        int itemsBefore = CountItemsAround(sapi.World, wheelPos);
        Assert(BlockBehaviorLensGrinding.TryCompleteLensGrindServer(sapi.World, wheelPos, mainSlot, offGraniteSlot, null, 0.5f),
            "Powered lens grinding must succeed with clear quartz + granite sand");
        Assert(BlockBehaviorLensGrinding.TryCompleteLensGrindServer(sapi.World, wheelPos, mainSlot, offSandstoneSlot, null, 0.5f),
            "Powered lens grinding must succeed with clear quartz + sandstone sand");
        Assert(mainSlot.StackSize == 1 && offGraniteSlot.StackSize == 1 && offSandstoneSlot.StackSize == 1,
            "Powered lens grinds must consume 1 quartz and 1 sand per lens");
        Assert(CountItemsAround(sapi.World, wheelPos) >= itemsBefore + 2,
            "Powered lens grinds must spawn quartz lens items when no player inventory is attached");
        Assert(quartzLensItem.Code.ToString() == ModConstants.QuartzLensCode, "Lens code mismatch");

        // 3. Verify optics crafting recipes loaded cleanly
        bool hasSpyglassRecipe = false;
        foreach (GridRecipe recipe in sapi.World.GridRecipes)
        {
            if (recipe.Output?.Code?.ToString() == ModConstants.BrassSpyglassCode)
            {
                hasSpyglassRecipe = true;
                break;
            }
        }
        Assert(hasSpyglassRecipe, "Brass Spyglass grid recipe must resolve cleanly");
    }

    private static int CountItemsAround(IWorldAccessor world, BlockPos center)
    {
        return world.GetEntitiesAround(center.ToVec3d().Add(0.5, 0.5, 0.5), 4f, 4f, e => e is EntityItem).Length;
    }

    private static Block RequireBlock(IWorldAccessor world, string code)
    {
        Block? block = world.GetBlock(new AssetLocation(code));
        Assert(block != null && block.Id != 0, $"Required block not found: {code}");
        return block!;
    }

    private static Item RequireItem(IWorldAccessor world, string code)
    {
        Item? item = world.GetItem(new AssetLocation(code));
        Assert(item != null && item.Id != 0, $"Required item not found: {code}");
        return item!;
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException("SmokeTest assertion failed: " + message);
        }
    }
}
#endif
