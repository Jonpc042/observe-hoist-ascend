#if DEBUG
using System;
using System.Collections.Generic;
using Astronautica.Blocks;
using Astronautica.Core;
using Astronautica.Entities;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Astronautica.Testing;

/// <summary>
/// Tier 2 headless server integration suite for Astronautica:
/// - Verifies Naturalia and Mechanica dependency mods are loaded
/// - Portable Launch Rail & Black-Powder Rocket recipes
/// - A-frame Launch Rail IMountableSeat, 2 selection boxes (rail + aiming lever), +/-45 deg yaw arc clamp
/// - Rocket loading, fuse countdown, exhaust backblast hazard, fast flight, and lithobraking blast damaging both blocks and entities
/// </summary>
public static class AstronauticaSmokeTestSuite
{
    public static void Run(ICoreServerAPI sapi)
    {
        try
        {
            sapi.Logger.Notification("[Astronautica:SmokeTest] Loaded on VS {0}, modid={1}",
                GameVersion.ShortGameVersion,
                ModConstants.ModId);

            RunAllAssertions(sapi);

            sapi.Logger.Notification("[Astronautica:SmokeTest] PASS");
        }
        catch (Exception ex)
        {
            sapi.Logger.Error("[Astronautica:SmokeTest] FAIL: {0}", ex);
        }
        finally
        {
            sapi.Server.ShutDown();
        }
    }

    private static void RunAllAssertions(ICoreServerAPI sapi)
    {
        Assert(sapi.ModLoader.IsModEnabled("naturalia"), "Required dependency mod 'naturalia' must be enabled");
        Assert(sapi.ModLoader.IsModEnabled("mechanica"), "Required dependency mod 'mechanica' must be enabled");

        IBlockAccessor ba = sapi.World.BlockAccessor;
        BlockPos spawn = sapi.World.DefaultSpawnPosition.AsBlockPos;
        int baseX = spawn.X;
        int baseZ = spawn.Z;
        int baseY = Math.Clamp(spawn.InternalY + 20, 40, sapi.WorldManager.MapSizeY - 20);

        Block stoneBlock = RequireBlock(sapi.World, "game:cobblestone-granite");
        Block soilBlock = RequireBlock(sapi.World, "game:soil-medium-none");
        Block railBlock = RequireBlock(sapi.World, ModConstants.LaunchRailBlockCode);
        Item rocketItem = RequireItem(sapi.World, ModConstants.BlackPowderRocketItemCode);

        // Verify crafting recipes loaded cleanly
        bool hasRailRecipe = false;
        bool hasRocketRecipe = false;
        foreach (GridRecipe recipe in sapi.World.GridRecipes)
        {
            string? outCode = recipe.Output?.Code?.ToString();
            if (outCode == ModConstants.LaunchRailBlockCode) hasRailRecipe = true;
            else if (outCode == ModConstants.BlackPowderRocketItemCode) hasRocketRecipe = true;
        }
        Assert(hasRailRecipe, "Portable Launch Rail grid recipe must resolve cleanly");
        Assert(hasRocketRecipe, "Black-Powder Rocket grid recipe must resolve cleanly");

        // Launch Rail A-frame mounting, selection boxes, +/-45 deg yaw arc clamp, loading, exhaust & impact blast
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
        var wallPositions = new List<BlockPos>();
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
