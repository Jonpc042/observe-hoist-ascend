#if DEBUG
using System;
using GalacticStoryCore.Blocks;
using GalacticStoryCore.Core;
using GalacticStoryCore.Payload;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace GalacticStoryCore.Testing;

/// <summary>
/// Tier 2 headless server integration suite verifying orientable crane placement, multiblock mast,
/// lossless single-block chest &amp; barrel pickup/release, rotation delta preservation,
/// ergonomic ground-hover release, unsupported-air refusal, and trunk/double-chest rejection.
/// </summary>
public static class CraneSmokeTestSuite
{
    public static void Run(ICoreServerAPI sapi)
    {
        try
        {
            sapi.Logger.Notification("[GalacticStoryCore:SmokeTest] Loaded on VS {0}, modid={1}",
                GameVersion.ShortGameVersion,
                ModConstants.ModId);

            RunAllAssertions(sapi);

            sapi.Logger.Notification("[GalacticStoryCore:SmokeTest] PASS");
        }
        catch (Exception ex)
        {
            sapi.Logger.Error("[GalacticStoryCore:SmokeTest] FAIL: {0}", ex);
        }
        finally
        {
            sapi.Server.ShutDown();
        }
    }

    private static void RunAllAssertions(ICoreServerAPI sapi)
    {
        IBlockAccessor ba = sapi.World.BlockAccessor;
        BlockPos spawn = sapi.World.DefaultSpawnPosition.AsBlockPos;
        int baseX = spawn.X;
        int baseZ = spawn.Z;
        int baseY = Math.Clamp(spawn.InternalY + 20, 40, sapi.WorldManager.MapSizeY - 20);

        Block stoneBlock = RequireBlock(sapi.World, "game:cobblestone-granite");
        Block craneBlock = RequireBlock(sapi.World, ModConstants.TimberCraneBlockCode);
        RequireBlock(sapi.World, ModConstants.ModId + ":timbercrane-east");
        Block chestBlock = RequireBlock(sapi.World, "game:chest-east");
        Block barrelBlock = RequireBlock(sapi.World, "game:barrel");
        Block trunkBlock = RequireBlock(sapi.World, "game:trunk-east");

        Item plankItem = RequireItem(sapi.World, "game:plank-oak");
        Item ingotItem = RequireItem(sapi.World, "game:ingot-copper");
        Item waterItem = RequireItem(sapi.World, "game:waterportion");

        // 1. Prepare isolated air arena + solid cobblestone floor, with a 3-block deep air pit at (-2, 0)
        for (int dx = -5; dx <= 5; dx++)
        {
            for (int dz = -5; dz <= 5; dz++)
            {
                for (int dy = -3; dy <= 7; dy++)
                {
                    ba.SetBlock(0, new BlockPos(baseX + dx, baseY + dy, baseZ + dz, 0));
                }

                if (!(dx == -2 && dz == 0))
                {
                    ba.SetBlock(stoneBlock.Id, new BlockPos(baseX + dx, baseY - 1, baseZ + dz, 0));
                }
            }
        }

        // 2. Place crane & verify 1x4x1 multiblock mast
        var cranePos = new BlockPos(baseX, baseY, baseZ, 0);
        ba.SetBlock(craneBlock.Id, cranePos);
        if (ba.GetBlock(cranePos.UpCopy(3)) is not BlockMultiblock)
        {
            craneBlock.OnBlockPlaced(sapi.World, cranePos);
        }

        Assert(ba.GetBlock(cranePos.UpCopy(3)) is BlockMultiblock, "Top mast block (y+3) should be BlockMultiblock");
        var crane = ba.GetBlockEntity(cranePos) as BlockEntityTimberCrane;
        Assert(crane != null, "Crane BlockEntityTimberCrane should be instantiated at anchor position");

        // 3. Empty-hook ground collision test over cobblestone floor (top = baseY)
        crane!.State.Yaw = 0f;
        crane.State.TrolleyOffset = 1.5f;
        crane.State.CableDepth = 1.0f;
        crane.ActiveInput.Reset();
        crane.ActiveInput.CableDir = 1;
        for (int i = 0; i < 60; i++)
        {
            crane.StepServerSimulation(0.05f);
        }

        double emptyBottomY = CraneKinematics.ComputeAssemblyBottomY(baseY, crane.State.CableDepth, false);
        Assert(Math.Abs(emptyBottomY - baseY) < 0.01,
            $"Empty hook should stop at floor top {baseY}, got {emptyBottomY}");

        // Upward retraction still works after floor stop
        float stoppedDepth = crane.State.CableDepth;
        crane.ActiveInput.CableDir = -1;
        Assert(crane.StepServerSimulation(0.05f) && crane.State.CableDepth < stoppedDepth,
            "Retracting cable after floor stop must raise hook freely");
        crane.ActiveInput.Reset();

        // 4. Chest end-to-end test: empty hook stops on chest -> pickup -> air-pit refusal -> carried floor stop -> release (+90 deg)
        var chestSrc = new BlockPos(baseX, baseY, baseZ + 2, 0);
        ba.SetBlock(chestBlock.Id, chestSrc);
        var chestBe = ba.GetBlockEntity(chestSrc) as BlockEntityGenericTypedContainer;
        Assert(chestBe != null, "Source chest BlockEntityGenericTypedContainer should exist");
        chestBe!.MeshAngle = MathF.PI;
        chestBe.Inventory[0].Itemstack = new ItemStack(plankItem, 12);
        chestBe.Inventory[1].Itemstack = new ItemStack(ingotItem, 4);
        chestBe.MarkDirty(true);

        int itemCountBefore = CountItemsAround(sapi.World, cranePos);

        // Lower empty hook from above onto chestSrc via simulation
        crane.State.Yaw = 0f;
        crane.State.TrolleyOffset = 2.0f;
        crane.State.CableDepth = 1.0f;
        crane.ActiveInput.CableDir = 1;
        for (int i = 0; i < 60; i++)
        {
            crane.StepServerSimulation(0.05f);
        }
        crane.ActiveInput.Reset();

        double hookBottomOnChest = CraneKinematics.ComputeAssemblyBottomY(baseY, crane.State.CableDepth, false);
        Assert(hookBottomOnChest > baseY + 0.4,
            $"Empty hook should stop on top of chest above floor {baseY}, got {hookBottomOnChest}");

        Assert(crane.TryToggleLatch(null, out string? err), $"Chest pickup failed: {err}");
        Assert(crane.State.HasPayload, "Crane should hold chest payload after pickup");
        Assert(ba.GetBlock(chestSrc).Id == 0, "Source chest block should be removed cleanly");
        Assert(CountItemsAround(sapi.World, cranePos) == itemCountBefore, "Pickup must not drop items into world");

        // Negative test: refuse release over deep air pit at (baseX - 2, baseY, baseZ)
        crane.State.Yaw = 1.5f * MathF.PI;
        crane.State.TrolleyOffset = 2.0f;
        crane.State.CableDepth = CraneConfig.JibPivotHeight - 1.15f;
        Assert(!crane.TryToggleLatch(null, out err), "Release over air pit must be refused");
        Assert(err == CranePayloadService.ErrorNoSupport, $"Expected {CranePayloadService.ErrorNoSupport}, got {err}");
        Assert(crane.State.HasPayload, "Refused release must keep carried payload intact");

        // Positive rotated placement (+90 deg -> +X): lower carried chest from high up onto solid floor via simulation
        float targetYaw = 0.5f * MathF.PI;
        crane.State.Yaw = targetYaw;
        crane.State.TrolleyOffset = 2.0f;
        crane.State.CableDepth = 1.0f;
        crane.ActiveInput.CableDir = 1;
        for (int i = 0; i < 60; i++)
        {
            crane.StepServerSimulation(0.05f);
        }
        crane.ActiveInput.Reset();

        double loadedBottomY = CraneKinematics.ComputeAssemblyBottomY(baseY, crane.State.CableDepth, true);
        Assert(Math.Abs(loadedBottomY - baseY) < 0.01,
            $"Carried chest bottom should stop cleanly at floor top {baseY}, got {loadedBottomY}");

        Assert(crane.TryToggleLatch(null, out err), $"Chest release failed after floor stop: {err}");
        Assert(!crane.State.HasPayload, "Crane payload should clear after successful placement");

        var chestDst = new BlockPos(baseX + 2, baseY, baseZ, 0);
        var restoredChest = ba.GetBlockEntity(chestDst) as BlockEntityGenericTypedContainer;
        Assert(restoredChest != null, "Restored chest BlockEntity should exist at destination");
        Assert(restoredChest!.Inventory[0].Itemstack?.Collectible?.Code.ToString() == "game:plank-oak"
            && restoredChest.Inventory[0].StackSize == 12,
            $"Restored chest slot 0 expected 12x game:plank-oak, got {restoredChest.Inventory[0].StackSize}x {restoredChest.Inventory[0].Itemstack?.Collectible?.Code}");
        Assert(restoredChest.Inventory[1].Itemstack?.Collectible?.Code.ToString() == "game:ingot-copper"
            && restoredChest.Inventory[1].StackSize == 4,
            $"Restored chest slot 1 expected 4x game:ingot-copper, got {restoredChest.Inventory[1].StackSize}x {restoredChest.Inventory[1].Itemstack?.Collectible?.Code}");

        float expectedAngle = CraneKinematics.ComputePlacedPayloadYaw(MathF.PI, 0f, targetYaw);
        Assert(MathF.Abs(restoredChest.MeshAngle - expectedAngle) < 0.001f,
            $"Restored chest MeshAngle {restoredChest.MeshAngle} should match expected {expectedAngle}");

        // 4. Barrel end-to-end test: solid + liquid + sealed
        var barrelSrc = new BlockPos(baseX, baseY, baseZ - 2, 0);
        ba.SetBlock(barrelBlock.Id, barrelSrc);
        var barrelBe = ba.GetBlockEntity(barrelSrc) as BlockEntityBarrel;
        Assert(barrelBe != null, "Source barrel BlockEntityBarrel should exist");
        barrelBe!.Inventory[0].Itemstack = new ItemStack(plankItem, 5);
        barrelBe.Inventory[1].Itemstack = new ItemStack(waterItem, 500);
        barrelBe.SealBarrel();

        crane.State.Yaw = MathF.PI;
        crane.State.TrolleyOffset = 2.0f;
        crane.State.CableDepth = CraneConfig.JibPivotHeight - 0.5f;
        Assert(crane.TryToggleLatch(null, out err), $"Barrel pickup failed: {err}");
        Assert(crane.State.HasPayload, "Crane should hold barrel payload");
        Assert(ba.GetBlock(barrelSrc).Id == 0, "Source barrel should be removed cleanly");

        crane.State.Yaw = 0f;
        crane.State.TrolleyOffset = 3.0f;
        crane.State.CableDepth = CraneConfig.JibPivotHeight - 1.15f;
        Assert(crane.TryToggleLatch(null, out err), $"Barrel release failed: {err}");

        var barrelDst = new BlockPos(baseX, baseY, baseZ + 3, 0);
        var restoredBarrel = ba.GetBlockEntity(barrelDst) as BlockEntityBarrel;
        Assert(restoredBarrel != null, "Restored barrel BlockEntityBarrel should exist");
        Assert(restoredBarrel!.Sealed, "Restored barrel must preserve Sealed=true");
        Assert(restoredBarrel.Inventory[0].Itemstack?.Collectible?.Code.ToString() == "game:plank-oak"
            && restoredBarrel.Inventory[0].StackSize == 5,
            $"Restored barrel slot 0 expected 5x game:plank-oak, got {restoredBarrel.Inventory[0].StackSize}x {restoredBarrel.Inventory[0].Itemstack?.Collectible?.Code}");
        Assert(restoredBarrel.Inventory[1].Itemstack?.Collectible?.Code.ToString() == "game:waterportion"
            && restoredBarrel.Inventory[1].StackSize == 500,
            $"Restored barrel slot 1 expected 500x game:waterportion, got {restoredBarrel.Inventory[1].StackSize}x {restoredBarrel.Inventory[1].Itemstack?.Collectible?.Code}");

        // 5. Trunk / Double-Chest rejection test
        var trunkPos = new BlockPos(baseX + 3, baseY, baseZ, 0);
        ba.SetBlock(trunkBlock.Id, trunkPos);
        bool trunkPicked = CranePayloadService.TryPickUp(sapi.World, sapi, null, trunkPos, 0f, out CranePayloadData? trunkPayload, out err);
        Assert(!trunkPicked && trunkPayload == null, "Trunk (double chest) pickup must be rejected");
        Assert(err == CranePayloadService.ErrorMultiblock, $"Expected {CranePayloadService.ErrorMultiblock}, got {err}");
        Assert(ba.GetBlock(trunkPos).Id == trunkBlock.Id, "Rejected trunk must remain untouched");
    }

    private static int CountItemsAround(IWorldAccessor world, BlockPos center)
    {
        return world.GetEntitiesAround(center.ToVec3d().Add(0.5, 0.5, 0.5), 10f, 10f, e => e is EntityItem).Length;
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
