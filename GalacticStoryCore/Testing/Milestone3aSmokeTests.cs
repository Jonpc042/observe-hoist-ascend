#if DEBUG
using System;
using GalacticStoryCore.Blocks;
using GalacticStoryCore.Core;
using GalacticStoryCore.Entities;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace GalacticStoryCore.Testing;

/// <summary>
/// Tier 2 headless server integration suite for Milestone 3a:
/// - Vanilla Grinding Wheel subclass patch + Clear Quartz / multiple sand variants -> quartzlens (and glass-quartz rejection)
/// - Brass Spyglass tool rack + Shift+RMB (CtrlKey=false) wall leaning + recipes
/// - A-frame Launch Rail IMountableSeat, 2 selection boxes (rail + aiming lever), +/-45 deg yaw arc clamp
/// - Rocket loading, fuse countdown, exhaust backblast hazard, fast flight, and lithobraking blast damaging both blocks and entities
/// </summary>
public static class Milestone3aSmokeTests
{
    public static void Run(ICoreServerAPI sapi, int baseX, int baseY, int baseZ, Block stoneBlock)
    {
        IBlockAccessor ba = sapi.World.BlockAccessor;

        // 1. Verify M3a items, blocks, entities & grinding wheel subclass patch
        Block wheelBlock = RequireBlock(sapi.World, "game:grindingwheel-wood-north");
        Assert(wheelBlock is BlockLensGrindingWheel,
            "Vanilla grindingwheel-wood-north must use BlockLensGrindingWheel class");
        Assert(wheelBlock.PlacedPriorityInteract,
            "BlockLensGrindingWheel must set PlacedPriorityInteract for Shift+RMB lens grinding with glass blocks");

        Block railBlock = RequireBlock(sapi.World, ModConstants.LaunchRailBlockCode);
        Item quartzLensItem = RequireItem(sapi.World, ModConstants.QuartzLensCode);
        Item spyglassItem = RequireItem(sapi.World, ModConstants.BrassSpyglassCode);
        Assert(spyglassItem.Attributes?["rackable"].AsBool() == true,
            "Brass Spyglass must be rackable on tool racks");
        var groundStorable = spyglassItem.GetBehavior<CollectibleBehaviorGroundStorable>();
        Assert(groundStorable != null && groundStorable.StorageProps.CtrlKey,
            "Brass Spyglass must match vanilla tools with CtrlKey=true WallHalves leaning");

        Item rocketItem = RequireItem(sapi.World, ModConstants.BlackPowderRocketItemCode);
        Item clearQuartz = RequireItem(sapi.World, "game:clearquartz");
        Block quartzGlass = RequireBlock(sapi.World, "game:glass-quartz");
        Block graniteSand = RequireBlock(sapi.World, "game:sand-granite");
        Block sandstoneSand = RequireBlock(sapi.World, "game:sand-sandstone");
        Block soilBlock = RequireBlock(sapi.World, "game:soil-medium-none");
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

        // 3. Verify M3a crafting recipes loaded cleanly
        bool hasSpyglassRecipe = false;
        bool hasRailRecipe = false;
        bool hasRocketRecipe = false;
        foreach (GridRecipe recipe in sapi.World.GridRecipes)
        {
            string? outCode = recipe.Output?.Code?.ToString();
            if (outCode == ModConstants.BrassSpyglassCode) hasSpyglassRecipe = true;
            else if (outCode == ModConstants.LaunchRailBlockCode) hasRailRecipe = true;
            else if (outCode == ModConstants.BlackPowderRocketItemCode) hasRocketRecipe = true;
        }
        Assert(hasSpyglassRecipe, "Brass Spyglass grid recipe must resolve cleanly");
        Assert(hasRailRecipe, "Portable Launch Rail grid recipe must resolve cleanly");
        Assert(hasRocketRecipe, "Black-Powder Rocket grid recipe must resolve cleanly");

        // 4. Launch Rail A-frame mounting, selection boxes, +/-45 deg yaw arc clamp, loading, exhaust & impact blast
        var railPos = new BlockPos(baseX + 1, baseY, baseZ + 4, 0);
        ba.SetBlock(stoneBlock.Id, railPos.DownCopy());
        ba.SetBlock(railBlock.Id, railPos);

        var beRail = ba.GetBlockEntity(railPos) as BlockEntityLaunchRail;
        Assert(beRail != null, "Placed Launch Rail must create BlockEntityLaunchRail");
        Assert(beRail is IMountableSeat, "BlockEntityLaunchRail must implement IMountableSeat for mouse aiming");

        Cuboidf[] boxes = railBlock.GetSelectionBoxes(ba, railPos);
        Assert(boxes != null && boxes.Length == 2, "Launch Rail must expose 2 selection boxes (main rail + aiming lever)");

        beRail!.BaseYawDegrees = 90f; // facing +X
        beRail.ApplyAimFromOperator(160f, 55f, true); // exceeds +45 deg limit -> clamps to 135
        Assert(Math.Abs(beRail.YawDegrees - 135f) < 0.01f, $"Expected yaw clamped to 135 deg, got {beRail.YawDegrees}");
        beRail.ApplyAimFromOperator(90f, 55f, true);
        Assert(Math.Abs(beRail.YawDegrees - 90f) < 0.01f && Math.Abs(beRail.PitchDegrees - 55f) < 0.01f,
            $"Expected aim (90, 55), got ({beRail.YawDegrees}, {beRail.PitchDegrees})");

        var rocketSlot = new DummySlot(new ItemStack(rocketItem, 1));
        Assert(beRail.TryLoadRocket(null, rocketSlot), "Launch Rail must load Black-Powder Rocket");
        Assert(beRail.HasRocket && rocketSlot.Empty, "Loaded rocket must consume 1 item and set HasRocket");

        // Build downrange target wall out of soil blocks + place target hare next to wall to verify real blast damage
        Vec3d railOrigin = beRail.GetRailOrigin();
        Vec3d launchDir = RocketBallistics.ComputeLaunchDirection(beRail.YawDegrees, beRail.PitchDegrees);
        Vec3d targetCenter = railOrigin + launchDir * 5.0;
        int tx = (int)Math.Floor(targetCenter.X);
        int ty = Math.Max(baseY, (int)Math.Floor(targetCenter.Y));
        int tz = (int)Math.Floor(targetCenter.Z);
        var wallPositions = new System.Collections.Generic.List<BlockPos>();
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                var wp = new BlockPos(tx, ty + dy, tz + dz, 0);
                ba.SetBlock(soilBlock.Id, wp);
                wallPositions.Add(wp);
            }
        }

        // Target hare positioned right beside impact side of wall (in open air adjacent to explosion center)
        EntityAgent impactVictim = SpawnTestAgent(sapi, "game:hare-european-adult-male", tx - 1.2, ty, tz + 0.5);
        var impactHealthBh = impactVictim.GetBehavior<EntityBehaviorHealth>();
        Assert(impactHealthBh != null, "Impact victim hare must have EntityBehaviorHealth");
        float initialImpactVictimHealth = impactHealthBh!.Health;

        // Exhaust victim hare behind rail
        Vec3d exhaustVictimPos = railOrigin - launchDir * 1.4;
        EntityAgent exhaustVictim = SpawnTestAgent(sapi, "game:hare-european-adult-male", exhaustVictimPos.X, exhaustVictimPos.Y - 0.15, exhaustVictimPos.Z);
        var victimHealthBh = exhaustVictim.GetBehavior<EntityBehaviorHealth>();
        Assert(victimHealthBh != null, "Exhaust test hare must have EntityBehaviorHealth");
        float initialVictimHealth = victimHealthBh!.Health;

        Assert(beRail.TryIgnite(null) && beRail.IsFuseLit, "Igniting loaded launch rail must light fuse");
        EntityBlackPowderRocket? rocket = beRail.LaunchRocketServer();
        Assert(rocket != null, "LaunchRocketServer must spawn EntityBlackPowderRocket");
        Assert(!beRail.HasRocket && !beRail.IsFuseLit, "Rail must clear HasRocket & IsFuseLit after launch");
        Assert(victimHealthBh.Health < initialVictimHealth,
            $"Entity standing in rear launch exhaust cone must take fire damage (before={initialVictimHealth}, after={victimHealthBh.Health})");
        exhaustVictim.Die(EnumDespawnReason.Removed);

        // Step rocket past rail clearance, confirm faster thrust velocity, then impact wall and verify block + entity blast damage
        Assert(rocket!.StepFlightServer(0.1f) && rocket.Alive, "Rocket should remain alive after initial rail climb");
        Assert(rocket.FlightVelocity.Length() > 3.5 && rocket.FlightVelocity.X > 1.0 && rocket.FlightVelocity.Y > 1.0,
            $"Rocket should accelerate quickly along +X/+Y launch vector, got vel={rocket.FlightVelocity}");

        bool detonated = false;
        for (int i = 0; i < 60; i++)
        {
            if (!rocket.StepFlightServer(0.05f) || !rocket.Alive)
            {
                detonated = true;
                break;
            }
        }
        Assert(detonated && !rocket.Alive, "Rocket must impact downrange target wall, detonate, and despawn cleanly");

        int brokenBlocks = 0;
        foreach (BlockPos wp in wallPositions)
        {
            if (ba.GetBlock(wp).Id == 0) brokenBlocks++;
        }
        Assert(brokenBlocks > 0,
            $"Rocket lithobraking blast must destroy downrange soil blocks (broken={brokenBlocks})");
        Assert(!impactVictim.Alive || impactHealthBh.Health < initialImpactVictimHealth,
            $"Rocket lithobraking blast must damage nearby creatures (alive={impactVictim.Alive}, before={initialImpactVictimHealth}, after={impactHealthBh.Health})");

        if (impactVictim.Alive) impactVictim.Die(EnumDespawnReason.Removed);
        foreach (BlockPos wp in wallPositions) ba.SetBlock(0, wp);
        ba.SetBlock(0, railPos);
    }

    private static EntityAgent SpawnTestAgent(ICoreServerAPI sapi, string code, double x, double y, double z)
    {
        EntityProperties? props = sapi.World.GetEntityType(new AssetLocation(code));
        Assert(props != null, $"Required entity type not found: {code}");
        var agent = sapi.World.ClassRegistry.CreateEntity(props!) as EntityAgent;
        Assert(agent != null, $"Created entity '{code}' was not EntityAgent");
        agent!.Pos.SetPos(x, y, z);
        sapi.World.SpawnEntity(agent);
        return agent;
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
