#if DEBUG
using System;
using GalacticStoryCore.Blocks;
using GalacticStoryCore.Core;
using GalacticStoryCore.Entities;
using GalacticStoryCore.Payload;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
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

        // 6. Crate pickup & lossless release (verifying wood type & contents preservation)
        Block crateBlock = RequireBlock(sapi.World, "game:crate");
        var crateSrc = new BlockPos(baseX - 3, baseY, baseZ, 0);
        ba.SetBlock(crateBlock.Id, crateSrc);
        var crateBe = ba.GetBlockEntity(crateSrc) as BlockEntityCrate;
        Assert(crateBe != null, "Source crate BlockEntityCrate should exist");
        crateBe!.type = "wood-oak";
        crateBe.preferredLidState = "closed";
        crateBe.Inventory[0].Itemstack = new ItemStack(plankItem, 8);
        crateBe.MarkDirty(true);

        crane.State.Yaw = 1.5f * MathF.PI; // -X (crateSrc at baseX - 3)
        crane.State.TrolleyOffset = 3.0f;
        crane.State.CableDepth = CraneConfig.JibPivotHeight - 0.5f;
        Assert(crane.TryToggleLatch(null, out err), $"Crate pickup failed: {err}");
        Assert(crane.State.HasPayload && crane.State.Payload!.BlockCode == "game:crate", "Crane should hold crate payload");

        var capturedCrateTree = TreeAttribute.CreateFromBytes(crane.State.Payload!.AttributesBytes);
        Assert(capturedCrateTree.GetString("type") == "wood-oak", "Captured crate must retain type='wood-oak'");

        crane.State.Yaw = 0f;
        crane.State.TrolleyOffset = 2.0f;
        crane.State.CableDepth = CraneConfig.JibPivotHeight - 1.15f;
        Assert(crane.TryToggleLatch(null, out err), $"Crate release failed: {err}");

        var crateDst = new BlockPos(baseX, baseY, baseZ + 2, 0);
        var restoredCrate = ba.GetBlockEntity(crateDst) as BlockEntityCrate;
        Assert(restoredCrate != null, "Restored crate BlockEntityCrate should exist");
        Assert(restoredCrate!.type == "wood-oak", $"Restored crate type expected 'wood-oak', got '{restoredCrate.type}'");
        Assert(restoredCrate.Inventory[0].Itemstack?.Collectible?.Code.ToString() == "game:plank-oak"
            && restoredCrate.Inventory[0].StackSize == 8,
            $"Restored crate slot 0 expected 8x game:plank-oak, got {restoredCrate.Inventory[0].StackSize}");

        RunMilestone2Assertions(sapi, crane, baseX, baseY, baseZ, stoneBlock);
        Milestone3aSmokeTests.Run(sapi, baseX, baseY, baseZ, stoneBlock);
    }

    private static void RunMilestone2Assertions(
        ICoreServerAPI sapi,
        BlockEntityTimberCrane crane,
        int baseX,
        int baseY,
        int baseZ,
        Block stoneBlock)
    {
        IBlockAccessor ba = sapi.World.BlockAccessor;

        Item anchorItem = RequireItem(sapi.World, "game:anchor-stone");
        Item hotPitchItem = RequireItem(sapi.World, "game:glueportion-pitch-hot");
        Item coldPitchItem = RequireItem(sapi.World, "game:glueportion-pitch-cold");
        Item elevatorItem = RequireItem(sapi.World, ModConstants.ElevatorCageCode);
        Item bellItem = RequireItem(sapi.World, ModConstants.DivingBellCode);
        Assert(elevatorItem != null && bellItem != null, "Hoist cage and diving bell items must be registered");

        Block waterBlock = RequireBlock(sapi.World, "game:water-still-7");

        // Ensure clean floor beneath elevator pick-up and swing targets
        for (int dx = -4; dx <= 4; dx++)
        {
            for (int dz = -4; dz <= 4; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                ba.SetBlock(0, new BlockPos(baseX + dx, baseY, baseZ + dz, 0));
                ba.SetBlock(stoneBlock.Id, new BlockPos(baseX + dx, baseY - 1, baseZ + dz, 0));
            }
        }

        // M2a.1 Spawn Mineshaft Elevator Cage at (baseX + 2, baseY, baseZ) + mount live rider
        EntityHoistCage cage = SpawnHoistEntity(sapi, ModConstants.ElevatorCageCode, baseX + 2.5, baseY, baseZ + 0.5);
        Assert(cage.GetBehavior<EntityBehaviorRepulseAgents>() != null,
            "Hoist cage must attach EntityBehaviorRepulseAgents for horizontal bumping");
        EntityAgent cageRider = SpawnTestAgent(sapi, "game:hare-european-adult-male", baseX + 2.5, baseY, baseZ + 0.5);
        Assert(cageRider.TryMount(cage) && cage.MountedBy == cageRider, "Rider should mount inside elevator cage");

        // Test scroll-wheel trolley delta
        crane.State.TrolleyOffset = 2.0f;
        Assert(crane.ApplyTrolleyScrollDelta(2.0f), "Trolley scroll delta should advance TrolleyOffset");
        Assert(Math.Abs(crane.State.TrolleyOffset - (2.0f + 2.0f * CraneConfig.TrolleyScrollStepBlocks)) < 0.001f,
            $"Expected TrolleyOffset={2.0f + 2.0f * CraneConfig.TrolleyScrollStepBlocks}, got {crane.State.TrolleyOffset}");

        // Position crane hook directly above cage bail and latch
        crane.State.Yaw = 0.5f * MathF.PI;
        crane.State.TrolleyOffset = 2.0f;
        crane.State.CableDepth = CraneConfig.JibPivotHeight - CraneConfig.HoistCageHeightBlocks;
        Assert(crane.TryToggleLatch(null, out string? err), $"Elevator cage latch failed: {err}");
        Assert(crane.State.HasLatchedEntity && crane.State.LatchedEntityId == cage.EntityId, "Crane should record latched cage EntityId");
        Assert(cage.IsAttachedToCrane, "Cage should mark itself attached to crane");
        Assert(cageRider.MountedOn == cage, "Rider must remain mounted when crane latches cage");

        // Raise high enough to test downward solo winch
        crane.State.CableDepth = 0.7f;
        crane.StepServerSimulation(0.05f);

        // M2a.2 Solo-winch must be gated on Boat Anchor counterweight
        cage.SoloClimbDir = -1;
        float depthBeforeNoCw = crane.State.CableDepth;
        Assert(!crane.StepServerSimulation(0.1f), "Solo winch descent without counterweight must be blocked");
        Assert(Math.Abs(crane.State.CableDepth - depthBeforeNoCw) < 1e-5f, "CableDepth must not move without counterweight");

        // Attach game:anchor-stone counterweight and descend to solid stone floor via solo winch
        crane.AttachCounterweight(anchorItem.Code.ToString());
        Assert(crane.State.HasCounterweight, "Crane should hold attached counterweight");

        float depthBeforeCw = crane.State.CableDepth;
        Assert(crane.StepServerSimulation(0.05f) && crane.State.CableDepth > depthBeforeCw,
            "Solo winch descent must engage once Boat Anchor counterweight is attached");
        Assert(Math.Abs((crane.State.CableDepth - depthBeforeCw) - 0.05f * CraneConfig.SoloWinchDescendSpeedBlocksPerSec) < 0.01f,
            $"Solo winch descent speed should be {CraneConfig.SoloWinchDescendSpeedBlocksPerSec} blocks/sec");

        for (int i = 0; i < 40; i++)
        {
            crane.StepServerSimulation(0.05f);
        }

        double stoppedCageY = CraneKinematics.ComputeAssemblyBottomY(
            baseY,
            crane.State.CableDepth,
            CraneConfig.HoistCageAssemblyBottomOffset);
        Assert(Math.Abs(stoppedCageY - baseY) < 0.02,
            $"Solo winch descent should stop cleanly at cobblestone floor {baseY}, got {stoppedCageY}");
        Assert(Math.Abs(cage.Pos.InternalY - baseY) < 0.02,
            $"Cage entity Y {cage.Pos.InternalY} must sync cleanly to floor {baseY}");

        // M2a.3 Occupied swing + set-down without unseating rider
        cage.SoloClimbDir = 1;
        for (int i = 0; i < 6; i++)
        {
            crane.StepServerSimulation(0.05f);
        }
        cage.SoloClimbDir = 0;

        crane.State.Yaw = 0f; // move from +X over to +Z
        crane.StepServerSimulation(0.05f);
        Assert(Math.Abs(cage.Pos.Z - (baseZ + 2.5)) < 0.25,
            $"Occupied cage Z should swing with jib to +Z, got {cage.Pos.Z}");
        Assert(cageRider.MountedOn == cage, "Rider must remain mounted during crane swing");

        Assert(crane.TryToggleLatch(null, out err), $"Occupied cage release onto solid floor failed: {err}");
        Assert(!crane.State.HasLatchedEntity && !cage.IsAttachedToCrane, "Cage should detach cleanly on release");
        Assert(cageRider.MountedOn == cage, "Setting down an occupied cage must NOT forcefully unmount rider");

        // M2.1 Safe look-directed dismount over an open mine shaft
        var shaftPos = new BlockPos(baseX - 2, baseY - 1, baseZ, 0);
        for (int py = baseY - 3; py <= baseY - 1; py++)
        {
            ba.SetBlock(0, new BlockPos(shaftPos.X, py, shaftPos.Z, 0));
        }

        cage.Pos.SetPos(baseX - 1.5, baseY, baseZ + 0.5);
        cageRider.Pos.Pitch = 0f;
        cageRider.Pos.Yaw = -0.5f * MathF.PI; // GetViewVector -> (+1, 0, 0) pointing East toward +X ledge
        Vec3d safeExitEast = cage.FindSafeDismountPosition(cageRider);
        Assert(safeExitEast.X > cage.Pos.X + 0.4 && safeExitEast.Y >= baseY,
            $"Dismount over shaft while looking East should land on East solid ledge >= {baseY}, got {safeExitEast}");

        cageRider.TryUnmount();
        Assert(cageRider.Pos.Y >= baseY && Math.Abs(cageRider.Pos.X - (baseX - 1.5)) > 0.4,
            $"Actual TryUnmount() must teleport rider onto safe ledge instead of pit center, got {cageRider.Pos.XYZ}");

        cageRider.Die(EnumDespawnReason.Removed);
        cage.Die(EnumDespawnReason.Removed);

        Assert(crane.DetachCounterweight() == anchorItem.Code.ToString(), "DetachCounterweight must return attached anchor code");
        Assert(!crane.State.HasCounterweight, "Crane counterweight must clear after detach");

        // M2b Diving Bell: build a 3x3x3 water tank centered at (baseX, y, baseZ - 3)
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -4; dz <= -2; dz++)
            {
                ba.SetBlock(stoneBlock.Id, new BlockPos(baseX + dx, baseY - 4, baseZ + dz, 0));
                for (int wy = baseY - 3; wy <= baseY - 1; wy++)
                {
                    bool wall = dx == -1 || dx == 1 || dz == -4 || dz == -2;
                    ba.SetBlock(wall ? stoneBlock.Id : waterBlock.Id, new BlockPos(baseX + dx, wy, baseZ + dz, 0));
                }
            }
        }

        EntityHoistCage bell = SpawnHoistEntity(sapi, ModConstants.DivingBellCode, baseX + 0.5, baseY - 3.0, baseZ - 2.5);
        EntityAgent diver = SpawnTestAgent(sapi, "game:hare-european-adult-male", baseX + 0.5, baseY - 3.0, baseZ - 2.5);
        Assert(!bell.AirState.IsSealed, "Newly crafted/spawned diving bell must start unsealed");
        Assert(diver.TryMount(bell) && bell.MountedBy == diver, "Diver should mount inside diving bell");

        // Unsealed diving bell leaks underwater and does NOT protect rider
        DivingBellTickResult unsealedRes = bell.StepDivingBellServer(0.5f);
        Assert(!unsealedRes.ProtectsRider && unsealedRes.LeakingUnsealed,
            "Unsealed diving bell must report leaking and refuse underwater protection");

        // Cold pitch glue must be rejected
        var dummySlot = new DummySlot(new ItemStack(coldPitchItem, 1));
        Assert(!bell.ApplyPitchSeal(diver, dummySlot), "Hardened cold pitch glue must NOT seal diving bell");
        Assert(!bell.AirState.IsSealed, "Diving bell must remain unsealed after cold pitch attempt");

        // Hot pitch glue applied 3 times seals the bell to 100%
        for (int s = 0; s < CraneConfig.DivingBellSealsRequired; s++)
        {
            dummySlot.Itemstack = new ItemStack(hotPitchItem, 1);
            Assert(bell.ApplyPitchSeal(diver, dummySlot), $"Hot pitch glue application #{s + 1} failed");
        }
        Assert(bell.AirState.IsSealed, "3 applications of hot pitch glue must seal diving bell to 100%");

        // Sealed diving bell enforces smooth lung-routed conservation of air (10s/s lung refill), warns at 30%, 10%, 0%
        var breathe = diver.GetBehavior<EntityBehaviorBreathe>();
        Assert(breathe != null, "Test diver entity must have EntityBehaviorBreathe");
        breathe!.HasAir = false;
        breathe.Oxygen = 15000f; // 25s oxygen deficit from 40000

        DivingBellTickResult subStep1 = bell.StepDivingBellServer(1.0f);
        Assert(subStep1.ProtectsRider, "Sealed diving bell must protect submerged occupant");
        Assert(Math.Abs(breathe.Oxygen - 25000f) < 0.01f,
            $"After 1s smooth transfer, diver Oxygen should rise from 15000 -> 25000, got {breathe.Oxygen}");
        Assert(Math.Abs(bell.AirState.AirSeconds - 169.0f) < 0.2f,
            $"After 1s (1s living + 10s lung refill), bell should hold ~169s, got {bell.AirState.AirSeconds}");

        DivingBellTickResult subStep2 = bell.StepDivingBellServer(2.0f);
        Assert(subStep2.ProtectsRider && breathe.HasAir && Math.Abs(breathe.Oxygen - breathe.MaxOxygen) < 0.01f,
            "After 2s more, diver lungs should finish refilling to MaxOxygen");
        Assert(Math.Abs(bell.AirState.AirSeconds - 152.0f) < 0.2f,
            $"Total conservation should leave ~152s (180 - 3s - 25s), got {bell.AirState.AirSeconds}");

        DivingBellTickResult warn30 = bell.StepDivingBellServer(103.0f); // 152 - 103 = 49s left (~27.2%)
        Assert(warn30.ProtectsRider && warn30.NewlyCrossedWarning == DivingBellWarningLevel.Low30,
            $"Expected Low30 warning at ~49s remaining, got {warn30.NewlyCrossedWarning}");

        DivingBellTickResult warn10 = bell.StepDivingBellServer(35.0f); // 49 - 35 = 14s left (~7.8%)
        Assert(warn10.ProtectsRider && warn10.NewlyCrossedWarning == DivingBellWarningLevel.Critical10,
            $"Expected Critical10 warning at ~14s remaining, got {warn10.NewlyCrossedWarning}");

        DivingBellTickResult warn0 = bell.StepDivingBellServer(15.0f); // 0s left
        Assert(!warn0.ProtectsRider && warn0.NewlyCrossedWarning == DivingBellWarningLevel.Depleted,
            $"Expected Depleted after air hits 0s, got protects={warn0.ProtectsRider}, warn={warn0.NewlyCrossedWarning}");

        // Surface into open air and verify full refill + warning reset
        bell.Pos.Y = baseY + 0.5;
        DivingBellTickResult surfaced = bell.StepDivingBellServer(5.0f);
        Assert(surfaced.Refilled && bell.AirState.AirSeconds >= CraneConfig.DivingBellMaxAirSeconds - 0.01f,
            $"Surfaced diving bell must refill to 180s, got {bell.AirState.AirSeconds}");
        Assert(bell.AirState.LastTriggeredWarning == DivingBellWarningLevel.None,
            "Surfacing must reset warning level so next dive triggers alerts cleanly");

        // M2.1c Underwater crane drag test (50% speed while submerged)
        for (int wx = -3; wx <= 3; wx++)
        {
            for (int wz = -3; wz <= 3; wz++)
            {
                for (int wy = baseY - 10; wy <= baseY - 4; wy++)
                {
                    ba.SetBlock(waterBlock.Id, new BlockPos(baseX + wx, wy, baseZ - 3 + wz, 0));
                }
            }
        }
        crane.AttachCounterweight(anchorItem.Code.ToString());
        crane.State.Yaw = MathF.PI;
        crane.State.TrolleyOffset = 3.0f;
        crane.State.CableDepth = CraneConfig.JibPivotHeight + 4.0f; // hook at baseY - 4.0, deep inside water column
        bell.Pos.SetPos(baseX + 0.5, baseY - 6.0, baseZ - 2.5);
        crane.State.LatchedEntityId = bell.EntityId;
        bell.AttachToCrane(crane.Pos);
        crane.ActiveInput.Reset();
        bell.SoloClimbDir = -1;
        float depthBeforeUnderwater = crane.State.CableDepth;
        Assert(crane.StepServerSimulation(0.05f), "Submerged solo winch should move");
        float submergedStep = crane.State.CableDepth - depthBeforeUnderwater;
        float expectedSubmergedStep = 0.05f * CraneConfig.SoloWinchDescendSpeedBlocksPerSec * CraneConfig.UnderwaterSpeedMultiplier;
        Assert(Math.Abs(submergedStep - expectedSubmergedStep) < 0.01f,
            $"Submerged solo descent should run at 50% speed ({expectedSubmergedStep}), got {submergedStep}");
        bell.SoloClimbDir = 0;
        bell.DetachFromCrane();
        crane.ClearLatchedEntity(bell.EntityId);
        crane.DetachCounterweight();

        // M2.1c Diving bell mid-water free-dive exit drops diver directly centered below the bell rim
        bell.Pos.SetPos(baseX + 0.5, baseY - 6.0, baseZ - 2.5);
        diver.Pos.Pitch = 0f;
        diver.Pos.Yaw = MathF.PI; // looking South (+Z)
        Vec3d bellExit = bell.FindSafeDismountPosition(diver);
        Assert(Math.Abs(bellExit.X - bell.Pos.X) < 0.05
            && Math.Abs(bellExit.Z - bell.Pos.Z) < 0.05
            && bellExit.Y < bell.Pos.Y - 1.0,
            $"Submerged mid-water diving bell exit must drop directly centered below bell rim, got {bellExit}");

        diver.TryUnmount();
        diver.Die(EnumDespawnReason.Removed);
        bell.Die(EnumDespawnReason.Removed);
    }

    private static EntityHoistCage SpawnHoistEntity(ICoreServerAPI sapi, string code, double x, double y, double z)
    {
        EntityProperties? props = sapi.World.GetEntityType(new AssetLocation(code));
        Assert(props != null, $"Required entity type not found: {code}");
        var entity = sapi.World.ClassRegistry.CreateEntity(props!) as EntityHoistCage;
        Assert(entity != null, $"Created entity '{code}' was not EntityHoistCage");
        entity!.Pos.SetPos(x, y, z);
        sapi.World.SpawnEntity(entity);
        return entity;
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
