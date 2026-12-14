#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Mechanica.Blocks;
using Mechanica.Cargo;
using Mechanica.Client;
using Mechanica.Core;
using Mechanica.EmbeddedCargoFix;
using Mechanica.Entities;
using Mechanica.Items;
using Mechanica.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Mechanica.Testing;

/// <summary>
/// Tier 2 headless server integration suite verifying orientable crane placement, multiblock mast,
/// lossless single-block chest &amp; barrel pickup/release, rotation delta preservation,
/// ergonomic ground-hover release, unsupported-air refusal, and trunk/double-chest rejection.
/// </summary>
public static class MechanicaSmokeTestSuite
{
    public static void Run(ICoreServerAPI sapi)
    {
        try
        {
            sapi.Logger.Notification("[Mechanica:SmokeTest] Loaded on VS {0}, modid={1}",
                GameVersion.ShortGameVersion,
                ModConstants.ModId);

            RunAllAssertions(sapi);

            sapi.Logger.Notification("[Mechanica:SmokeTest] PASS");
        }
        catch (Exception ex)
        {
            sapi.Logger.Error("[Mechanica:SmokeTest] FAIL: {0}", ex);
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

        // World-coordinate hygiene check: restored BlockEntity must hold destination coords, never stale source coords
        var coordCheckTree = new TreeAttribute();
        restoredChest.ToTreeAttributes(coordCheckTree);
        Assert(restoredChest.Pos.Equals(chestDst)
            && coordCheckTree.GetInt("posx") == chestDst.X
            && coordCheckTree.GetInt("posy") == chestDst.InternalY
            && coordCheckTree.GetInt("posz") == chestDst.Z,
            $"World-coord hygiene failed: restored pos=({restoredChest.Pos.X},{restoredChest.Pos.InternalY},{restoredChest.Pos.Z}), tree=({coordCheckTree.GetInt("posx")},{coordCheckTree.GetInt("posy")},{coordCheckTree.GetInt("posz")})");

        // Atomic obstruction refusal check: lifting and attempting release onto an obstructed target preserves hook payload
        crane.State.Yaw = targetYaw;
        crane.State.TrolleyOffset = 2.0f;
        crane.State.CableDepth = 1.0f;
        crane.ActiveInput.CableDir = 1;
        for (int i = 0; i < 60; i++) crane.StepServerSimulation(0.05f);
        crane.ActiveInput.Reset();
        Assert(crane.TryToggleLatch(null, out err), $"Chest re-hoist for obstruction check failed: {err}");
        ba.SetBlock(stoneBlock.Id, chestDst);
        ba.SetBlock(stoneBlock.Id, chestDst.UpCopy());
        crane.State.CableDepth = CraneConfig.JibPivotHeight - 1.15f;
        Assert(!crane.TryToggleLatch(null, out err) && err == CranePayloadService.ErrorObstructed,
            $"Release onto obstructed target must be refused with ErrorObstructed, got {err}");
        Assert(crane.State.HasPayload && crane.State.Payload != null,
            "Atomic obstruction refusal must keep payload safely suspended on the hook");
        ba.SetBlock(0, chestDst.UpCopy());
        ba.SetBlock(0, chestDst);
        Assert(crane.TryToggleLatch(null, out err) && !crane.State.HasPayload,
            $"Release after clearing obstruction failed: {err}");

        // Dual-load election check when CargoFix is co-installed
        if (sapi.ModLoader.IsModEnabled("cargofix"))
        {
            Assert(CargoFixRuntime.TryGetActiveElection(sapi, out CargoFixElectionResult election)
                && election.WinnerModId == "cargofix"
                && election.EnableBoatableBarrels,
                "When cargofix + mechanica are both loaded, cargofix must win tie-breaker and EnableBoatableBarrels must merge to true");

            int attachableCount = barrelBlock.CollectibleBehaviors.Count(b => b is IAttachableToEntity);
            Assert(attachableCount == 1,
                $"game:barrel must have exactly 1 IAttachableToEntity behavior under dual-load, found {attachableCount}");
        }

        // BlockTypeNet packet serialization safety check for dynamically attached BoatableBarrel behavior
        Assert(sapi.ClassRegistry.CreateCollectibleBehavior(barrelBlock, CargoFixConstants.BoatableBarrelBehaviorName) != null,
            "ClassRegistry must instantiate BoatableBarrel collectible behavior cleanly");
        int validatedAttachables = 0;
        foreach (CollectibleBehavior barrelBh in barrelBlock.CollectibleBehaviors)
        {
            if (barrelBh is not IAttachableToEntity) continue;
            validatedAttachables++;
            string bhCode = sapi.ClassRegistry.GetCollectibleBehaviorClassName(barrelBh.GetType());
            Assert(!string.IsNullOrEmpty(bhCode),
                $"Attached CollectibleBehavior on game:barrel must have a registered ClassRegistry code (missing for {barrelBh.GetType().FullName})");
            Assert(barrelBh.propertiesAtString != null,
                $"CollectibleBehavior '{bhCode}' on game:barrel must have non-null propertiesAtString for BlockTypeNet sync");
        }
        Assert(validatedAttachables == 1,
            $"game:barrel must have 1 serialized IAttachableToEntity CollectibleBehavior in Mechanica, found {validatedAttachables}");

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

        RunMilestone3Assertions(sapi, crane, baseX, baseY, baseZ, stoneBlock);
    }

    private static void RunMilestone3Assertions(
        ICoreServerAPI sapi,
        BlockEntityTimberCrane crane,
        int baseX,
        int baseY,
        int baseZ,
        Block stoneBlock)
    {
        IBlockAccessor ba = sapi.World.BlockAccessor;
        Block waterBlock = RequireBlock(sapi.World, "game:water-still-7");
        Block slabBlock = RequireBlock(sapi.World, "game:cobblestoneslab-granite-down-free");
        Block vesselBlock = RequireBlock(sapi.World, "game:storagevessel-blue-fired");
        Block chestBlock = RequireBlock(sapi.World, "game:chest-east");
        Block crateBlock = RequireBlock(sapi.World, "game:crate");
        Block barrelBlock = RequireBlock(sapi.World, "game:barrel");

        Item plankItem = RequireItem(sapi.World, "game:plank-oak");
        Block logBlock = RequireBlock(sapi.World, "game:log-placed-oak-ud");
        Item metalPlateItem = RequireItem(sapi.World, "game:metalplate-tinbronze");
        Item leadPlateItem = RequireItem(sapi.World, "game:metalplate-lead");
        Item ropeItem = RequireItem(sapi.World, "game:rope");
        Item stickItem = RequireItem(sapi.World, "game:stick");
        Item ingotItem = RequireItem(sapi.World, "game:ingot-copper");
        Item waterItem = RequireItem(sapi.World, "game:waterportion");
        Item anchorItem = RequireItem(sapi.World, "game:anchor-stone");
        Item hotPitchItem = RequireItem(sapi.World, "game:glueportion-pitch-hot");

        // M3.1 Verify starter items & recipes registered + old survival grid recipes removed
        RequireItem(sapi.World, ModConstants.ModId + ":constructionstarter-cranefoundation");
        RequireItem(sapi.World, ModConstants.ModId + ":constructionstarter-bellframe");
        RequireItem(sapi.World, ModConstants.ModId + ":constructionstarter-elevatorframe");
        RequireItem(sapi.World, ModConstants.ModId + ":constructionstarter-handcartaxle");
        RequireItem(sapi.World, ModConstants.SailboatDavitStage0Code);

        // M3.2 In-world construction: Timber Crane site (1x4x1) -> BlockTimberCrane + lossy salvage drops
        var sitePos = new BlockPos(baseX + 8, baseY, baseZ, 0);
        for (int dy = 0; dy <= 4; dy++) ba.SetBlock(0, sitePos.UpCopy(dy));
        ba.SetBlock(stoneBlock.Id, sitePos.DownCopy());

        Block siteBlock = RequireBlock(sapi.World, ModConstants.TimberCraneSiteBlockCode);
        ba.SetBlock(siteBlock.Id, sitePos);
        var siteBe = ba.GetBlockEntity(sitePos) as BlockEntityTimberCraneSite;
        Assert(siteBe != null, "BlockEntityTimberCraneSite should initialize");

        var buildInv = new InventoryGeneric(8, "smoke-build", sapi);
        buildInv[0].Itemstack = new ItemStack(logBlock, 4);
        buildInv[1].Itemstack = new ItemStack(plankItem, 16);
        buildInv[2].Itemstack = new ItemStack(metalPlateItem, 4);
        buildInv[3].Itemstack = new ItemStack(ropeItem, 8);

        Assert(siteBe!.TryAdvanceStageWithInventory(buildInv), "Crane site stage 0->1 failed");
        Assert(siteBe.TryAdvanceStageWithInventory(buildInv), "Crane site stage 1->2 failed");
        Assert(siteBe.TryAdvanceStageWithInventory(buildInv), "Crane site stage 2->3 completion failed");
        Assert(ba.GetBlockEntity(sitePos) is BlockEntityTimberCrane, "Completed crane site must spawn BlockEntityTimberCrane");
        Assert(ba.GetBlock(sitePos.UpCopy(3)) is BlockMultiblock, "Completed crane must erect 1x4x1 multiblock mast");

        Block finishedCraneBlock = ba.GetBlock(sitePos);
        ItemStack[] craneDrops = finishedCraneBlock.GetDrops(sapi.World, sitePos, null, 1f);
        Assert(craneDrops.Length >= 4, "Finished crane salvage must return metal & wood drops");
        for (int i = 0; i < craneDrops.Length; i++)
        {
            Assert(!craneDrops[i].Collectible.Code.Path.StartsWith("timbercrane", StringComparison.Ordinal),
                "Finished Timber Crane must never drop a pocketable crane item");
        }
        ba.SetBlock(0, sitePos);

        // M3.3 In-world construction: Diving Bell, Elevator Cage, and Hand Cart entities
        EntityMechanicaConstruction bellSite = SpawnConstructionEntity(sapi, ModConstants.ConstructionDivingBellCode, baseX + 10.5, baseY, baseZ + 0.5);
        buildInv[0].Itemstack = new ItemStack(plankItem, 16);
        buildInv[1].Itemstack = new ItemStack(metalPlateItem, 4);
        buildInv[2].Itemstack = new ItemStack(ropeItem, 8);
        Assert(bellSite.TryAdvanceStageWithInventory(buildInv), "Bell stage 0->1 failed");
        Assert(bellSite.TryAdvanceStageWithInventory(buildInv), "Bell stage 1->2 failed");
        Assert(bellSite.TryAdvanceStageWithInventory(buildInv), "Bell stage 2->3 failed");
        Entity? builtBellEnt = bellSite.SpawnFinishedEntity();
        Assert(builtBellEnt is EntityHoistCage builtBell && builtBell.IsDivingBell, "Diving bell construction must spawn Diving Bell");
        Assert(builtBellEnt!.Properties.Attributes?["deconstructible"]?.AsBool() == true, "Finished Diving Bell must be Saw-deconstructible");
        builtBellEnt.Die(EnumDespawnReason.Removed);

        EntityMechanicaConstruction elevSite = SpawnConstructionEntity(sapi, ModConstants.ConstructionElevatorCode, baseX + 11.5, baseY, baseZ + 0.5);
        buildInv[0].Itemstack = new ItemStack(plankItem, 8);
        buildInv[1].Itemstack = new ItemStack(metalPlateItem, 2);
        buildInv[2].Itemstack = new ItemStack(ropeItem, 6);
        Assert(elevSite.TryAdvanceStageWithInventory(buildInv), "Elevator stage 0->1 failed");
        Assert(elevSite.TryAdvanceStageWithInventory(buildInv), "Elevator stage 1->2 failed");
        Entity? builtElevEnt = elevSite.SpawnFinishedEntity();
        Assert(builtElevEnt is EntityHoistCage builtElev && !builtElev.IsDivingBell, "Elevator construction must spawn Elevator Cage");
        builtElevEnt!.Die(EnumDespawnReason.Removed);

        EntityMechanicaConstruction cartSite = SpawnConstructionEntity(sapi, ModConstants.ConstructionCartCode, baseX + 12.5, baseY, baseZ + 0.5);
        buildInv[0].Itemstack = new ItemStack(plankItem, 12);
        buildInv[1].Itemstack = new ItemStack(stickItem, 4);
        Assert(cartSite.TryAdvanceStageWithInventory(buildInv), "Hand Cart stage 0->1 failed");
        Assert(cartSite.TryAdvanceStageWithInventory(buildInv), "Hand Cart stage 1->2 failed");
        Entity? builtCartEnt = cartSite.SpawnFinishedEntity();
        Assert(builtCartEnt is EntityHandCart, "Hand Cart construction must spawn EntityHandCart");

        // Regression check: EntityBehaviorAttachable requires selectionBoxes[i] == wearableSlots[i].AttachmentPointCode (1-to-1)
        var builtCart = (EntityHandCart)builtCartEnt!;
        WearableSlotConfig[]? cartWearableSlots = CarrierSlotService.GetWearableSlotConfigs(builtCart);
        string?[]? cartSelBoxes = null;
        if (builtCart.SidedProperties?.BehaviorsAsJsonObj != null)
        {
            foreach (var bjson in builtCart.SidedProperties.BehaviorsAsJsonObj)
            {
                if (bjson["code"].AsString() == "selectionboxes")
                {
                    cartSelBoxes = bjson["selectionBoxes"].AsArray<string?>();
                    break;
                }
            }
        }
        Assert(cartWearableSlots != null && cartSelBoxes != null && cartSelBoxes.Length == cartWearableSlots.Length,
            $"HandCart selectionBoxes count ({cartSelBoxes?.Length ?? -1}) must match wearableSlots count ({cartWearableSlots?.Length ?? -1})");
        Assert(cartSelBoxes!.Length == 2 && cartSelBoxes[0] == "CargoAP" && cartSelBoxes[1] == "HandlesAP",
            "HandCart must expose both CargoAP and HandlesAP selection boxes in 1-to-1 order");
        for (int i = 0; i < cartWearableSlots!.Length; i++)
        {
            Assert(cartSelBoxes![i] == cartWearableSlots[i].AttachmentPointCode,
                $"HandCart selectionBoxes[{i}] ('{cartSelBoxes[i]}') must match wearableSlots[{i}] ('{cartWearableSlots[i].AttachmentPointCode}')");
        }
        Assert(CarrierSlotService.TryGetSlotWorldPosition(builtCart, "CargoAP", out _, out Vec3d cartSlotBase)
            && cartSlotBase.Y >= baseY + 0.55 && cartSlotBase.Y <= baseY + 0.75,
            $"Lowered HandCart CargoAP base should sit ~0.65m above ground, got {cartSlotBase.Y - baseY:F3}");

        // Creative skipCost verification for construction site
        EntityMechanicaConstruction creativeCartSite = SpawnConstructionEntity(sapi, ModConstants.ConstructionCartCode, baseX + 12.5, baseY, baseZ + 1.5);
        Assert(creativeCartSite.TryAdvanceStageWithInventory(null, null, skipCost: true), "Creative Hand Cart stage 0->1 failed");
        Assert(creativeCartSite.TryAdvanceStageWithInventory(null, null, skipCost: true), "Creative Hand Cart stage 1->2 failed");
        Entity? creativeBuiltCart = creativeCartSite.SpawnFinishedEntity();
        Assert(creativeBuiltCart is EntityHandCart, "Creative Hand Cart construction must spawn EntityHandCart");
        creativeBuiltCart!.Die(EnumDespawnReason.Removed);

        // M3.4 Hand Cart pulling, 0.5m slab pass vs 1.0m block climb block, and dolly load/unload
        var cart = (EntityHandCart)builtCartEnt!;
        for (int dx = 10; dx <= 18; dx++)
        {
            for (int dz = -2; dz <= 4; dz++)
            {
                for (int dy = 0; dy <= 3; dy++) ba.SetBlock(0, new BlockPos(baseX + dx, baseY + dy, baseZ + dz, 0));
                ba.SetBlock(stoneBlock.Id, new BlockPos(baseX + dx, baseY - 1, baseZ + dz, 0));
            }
        }
        EntityAgent puller = SpawnTestAgent(sapi, "game:hare-european-adult-male", baseX + 13.5, baseY, baseZ + 1.5);
        Assert(cart.TryAttachPuller(puller, out string? cartErr), $"Attach puller failed: {cartErr}");
        Assert(cart.PullerEntityId == puller.EntityId, "Hand Cart must record puller EntityId");

        var terrainPos14 = new BlockPos(baseX + 14, baseY, baseZ + 1, 0);
        var terrainPos15 = new BlockPos(baseX + 15, baseY, baseZ + 1, 0);
        var terrainPos16 = new BlockPos(baseX + 16, baseY, baseZ + 1, 0);

        // 1. Verify isolated 0.5m slab climb
        ba.SetBlock(slabBlock.Id, terrainPos14);
        cart.Pos.SetPos(baseX + 13.7, baseY, baseZ + 1.5);
        puller.Pos.SetPos(baseX + 15.4, baseY + 0.5, baseZ + 1.5);
        cart.OnGameTick(0.05f);
        Assert(Math.Abs(cart.Pos.InternalY - (baseY + 0.5)) < 0.15, $"Cart must climb 0.5m slab smoothly, got Y={cart.Pos.InternalY}");

        // 2. Verify 0.5m slab -> 1.0m full block stepped climb
        ba.SetBlock(stoneBlock.Id, terrainPos15);
        cart.Pos.SetPos(baseX + 13.2, baseY, baseZ + 1.5);
        for (int t = 0; t < 24; t++)
        {
            double pullerX = baseX + 14.7 + t * 0.1;
            double pullerY = baseY + (t >= 6 ? 1.0 : 0.5);
            puller.Pos.SetPos(pullerX, pullerY, baseZ + 1.5);
            cart.OnGameTick(0.05f);
        }
        Assert(cart.Pos.X >= baseX + 14.5 && Math.Abs(cart.Pos.InternalY - (baseY + 1.0)) < 0.15,
            $"Cart must climb 0.5m slab onto adjacent 1.0m block, got pos=({cart.Pos.X}, {cart.Pos.InternalY})");

        // 3. Verify vanilla stairs climb (tread 0.5 -> back 1.0 -> stone 1.0)
        Block stairBlock = RequireBlock(sapi.World, "game:cobblestonestairs-granite-up-east-free");
        ba.SetBlock(stairBlock.Id, terrainPos14);
        ba.SetBlock(stoneBlock.Id, terrainPos15);
        cart.Pos.SetPos(baseX + 13.2, baseY, baseZ + 1.5);
        for (int t = 0; t < 24; t++)
        {
            double pullerX = baseX + 14.7 + t * 0.1;
            double pullerY = baseY + (t >= 6 ? 1.0 : 0.5);
            puller.Pos.SetPos(pullerX, pullerY, baseZ + 1.5);
            cart.OnGameTick(0.05f);
        }
        Assert(cart.Pos.X >= baseX + 14.5 && Math.Abs(cart.Pos.InternalY - (baseY + 1.0)) < 0.15,
            $"Cart must climb vanilla stairs smoothly onto top block, got pos=({cart.Pos.X}, {cart.Pos.InternalY})");

        // 4. Verify isolated 1.0m full block ledge still blocks climbing
        ba.SetBlock(0, terrainPos14);
        ba.SetBlock(0, terrainPos15);
        ba.SetBlock(stoneBlock.Id, terrainPos16);
        cart.Pos.SetPos(baseX + 15.2, baseY, baseZ + 1.5);
        puller.Pos.SetPos(baseX + 17.2, baseY + 1.0, baseZ + 1.5);
        double xBeforeWall = cart.Pos.X;
        cart.OnGameTick(0.05f);
        Assert(cart.Pos.InternalY < baseY + 0.6 && cart.Pos.X <= xBeforeWall + 0.15,
            $"Cart must NOT climb 1.0m ledge, got pos=({cart.Pos.X}, {cart.Pos.InternalY})");

        cart.DetachPuller(true);
        Assert(cart.PullerEntityId == 0, "DetachPuller must clear pullerEntityId");
        puller.Die(EnumDespawnReason.Removed);

        // Position cart at (baseX + 12.5, baseY, baseZ + 2.5) and test Dolly load/unload of Storage Vessel + Barrel + Sealed Bell
        cart.Pos.SetPos(baseX + 12.5, baseY, baseZ + 2.5);
        var vesselPos = new BlockPos(baseX + 13, baseY, baseZ + 2, 0);
        ba.SetBlock(vesselBlock.Id, vesselPos);
        var vesselBe = ba.GetBlockEntity(vesselPos) as BlockEntityGenericTypedContainer;
        Assert(vesselBe != null, "Storage vessel BE must exist");
        vesselBe!.Inventory[0].Itemstack = new ItemStack(ingotItem, 7);
        vesselBe.MarkDirty(true);

        Assert(cart.TryDollyAction(null, isLoad: true, hasBlockTarget: true, vesselPos, 0, out cartErr), $"Dolly load vessel failed: {cartErr}");
        Assert(ba.GetBlock(vesselPos).Id == 0 && !cart.IsCargoEmpty, "Dolly load must remove world vessel into cart slot");

        // Verify bare-hand detach is rejected for non-empty vessel in cart slot
        ItemSlot cartSlot = cart.GetCargoSlot()!;
        var bagBh = cartSlot.Itemstack?.Collectible?.GetCollectibleBehavior(typeof(CollectibleBehaviorHeldBag), true) as IAttachedInteractions;
        Assert(bagBh != null && !bagBh!.OnTryDetach(cartSlot, 0, cart), "Bare-hand detach of non-empty vessel must be rejected");

        var vesselUnloadPos = new BlockPos(baseX + 13, baseY, baseZ + 3, 0);
        Block tallGrassBlock = RequireBlock(sapi.World, "game:tallgrass-medium-free");
        ba.SetBlock(tallGrassBlock.Id, vesselUnloadPos);
        var grassBs = new BlockSelection { Position = vesselUnloadPos.Copy(), Face = BlockFacing.UP, DidOffset = false };
        BlockPos resolvedGrassPos = EntityHandCart.ResolveUnloadBlockPos(ba, grassBs);
        Assert(resolvedGrassPos == vesselUnloadPos,
            $"ResolveUnloadBlockPos on replaceable tall grass must target {vesselUnloadPos}, got {resolvedGrassPos}");
        Assert(cart.TryDollyAction(null, isLoad: false, hasBlockTarget: true, resolvedGrassPos, 0, out cartErr), $"Dolly unload vessel onto tall grass failed: {cartErr}");
        Assert(cart.IsCargoEmpty, "Cart slot must clear after dolly unload");
        var restoredVessel = ba.GetBlockEntity(vesselUnloadPos) as BlockEntityGenericTypedContainer;
        Assert(restoredVessel != null && restoredVessel.Inventory[0].StackSize == 7, "Dolly-unloaded storage vessel must retain exact contents");

        ba.SetBlock(0, vesselUnloadPos);

        // Verify EntityHandCart chunk-index sync across chunk borders and non-detachable CargoFix predicate
        double savedCartX = cart.Pos.X;
        double savedCartY = cart.Pos.InternalY;
        double savedCartZ = cart.Pos.Z;
        long oldChunkIdx = cart.InChunkIndex3d;
        cart.Pos.SetPos(savedCartX + 32.0, savedCartY, savedCartZ);
        cart.OnGameTick(0.05f);
        long expectedChunkIdx = sapi.World.ChunkProvider.ChunkIndex3D(cart.Pos);
        Assert(cart.InChunkIndex3d == expectedChunkIdx && cart.InChunkIndex3d != oldChunkIdx,
            $"HandCart OnGameTick must sync InChunkIndex3d across chunk borders (expected={expectedChunkIdx}, got={cart.InChunkIndex3d})");
        cart.Pos.SetPos(savedCartX, savedCartY, savedCartZ);
        cart.OnGameTick(0.05f);

        Assert(sapi.ObjectCache.TryGetValue(CargoFixConstants.ObjectCacheNonDetachablePredicatesKey, out object? predObj)
            && predObj is List<System.Func<Entity?, ItemSlot, bool>> predList
            && predList.Count > 0,
            "Mechanica must register CargoFix non-detachable slot predicate in ObjectCache");
        var predicates = (List<System.Func<Entity?, ItemSlot, bool>>)sapi.ObjectCache[CargoFixConstants.ObjectCacheNonDetachablePredicatesKey];

        var emptyCrateStack = new ItemStack(crateBlock);
        var filledCrateStack = new ItemStack(crateBlock);
        filledCrateStack.Attributes.GetOrAddTreeAttribute("backpack").GetOrAddTreeAttribute("slots")["slot-0"] = new ItemstackAttribute(new ItemStack(ingotItem, 1));
        var emptyVesselStack = new ItemStack(vesselBlock);
        var filledVesselStack = new ItemStack(vesselBlock);
        filledVesselStack.Attributes.GetOrAddTreeAttribute("backpack").GetOrAddTreeAttribute("slots")["slot-0"] = new ItemstackAttribute(new ItemStack(ingotItem, 2));
        var emptyBarrelStack = new ItemStack(barrelBlock);
        var sealedBarrelStack = new ItemStack(barrelBlock);
        sealedBarrelStack.Attributes.SetBool("sealed", true);
        Item bellItem = RequireItem(sapi.World, ModConstants.DivingBellCode);
        var cageStack = new ItemStack(bellItem);

        bool EvalNonDetachable(ItemStack s)
        {
            var slot = new DummySlot(s);
            for (int i = 0; i < predicates.Count; i++)
            {
                if (predicates[i](cart, slot)) return true;
            }
            return false;
        }

        Assert(!EvalNonDetachable(emptyCrateStack), "Empty crate must remain detachable");
        Assert(EvalNonDetachable(filledCrateStack), "Filled crate must be marked non-detachable");
        Assert(!EvalNonDetachable(emptyVesselStack), "Empty vessel must remain detachable");
        Assert(EvalNonDetachable(filledVesselStack), "Filled vessel must be marked non-detachable");
        Assert(!EvalNonDetachable(emptyBarrelStack), "Empty barrel must remain detachable");
        Assert(EvalNonDetachable(sealedBarrelStack), "Sealed barrel must be marked non-detachable");
        Assert(EvalNonDetachable(cageStack), "Stowed Diving Bell must be marked non-detachable");

        // Dolly test for sealed Diving Bell (preserving seal & air reserve)
        var pitchSlot = new DummySlot(new ItemStack(hotPitchItem, 3));
        EntityHoistCage sealedBell = SpawnHoistEntity(sapi, ModConstants.DivingBellCode, baseX + 12.5, baseY, baseZ + 1.5);
        EntityAgent caulker = SpawnTestAgent(sapi, "game:hare-european-adult-male", baseX + 12.5, baseY, baseZ + 1.5);
        for (int s = 0; s < CraneConfig.DivingBellSealsRequired; s++)
        {
            pitchSlot.Itemstack = new ItemStack(hotPitchItem, 1);
            Assert(sealedBell.ApplyPitchSeal(caulker, pitchSlot), $"Sealing diving bell step {s + 1} failed");
        }
        sealedBell.AirState.Step(37.5f, isSubmerged: true, hasOccupant: true);
        caulker.Die(EnumDespawnReason.Removed);

        Assert(cart.TryDollyAction(null, isLoad: true, hasBlockTarget: false, null, sealedBell.EntityId, out cartErr), $"Dolly load Diving Bell failed: {cartErr}");
        Assert(!cart.IsCargoEmpty && cartSlot.Itemstack?.Collectible is Items.ItemHoistCage, "Cart must hold stowed Diving Bell");
        var stowedHoistIface = cartSlot.Itemstack!.Collectible as IAttachedInteractions;
        Assert(stowedHoistIface != null && !stowedHoistIface.OnTryDetach(cartSlot, 0, cart), "Bare-hand detach of stowed Diving Bell must be rejected");

        var bellUnloadPos = new BlockPos(baseX + 12, baseY, baseZ + 1, 0);
        Assert(cart.TryDollyAction(null, isLoad: false, hasBlockTarget: true, bellUnloadPos, 0, out cartErr), $"Dolly unload Diving Bell failed: {cartErr}");
        Assert(cart.IsCargoEmpty, "Cart must be empty after unloading Diving Bell");
        Entity[] foundBells = sapi.World.GetEntitiesAround(bellUnloadPos.ToVec3d().Add(0.5, 0.5, 0.5), 2f, 2f, e => e is EntityHoistCage c && c.Alive && c.IsDivingBell);
        Assert(foundBells.Length == 1, $"Unloaded Diving Bell must spawn back into world (found={foundBells.Length})");
        var restoredBell = (EntityHoistCage)foundBells[0];
        Assert(restoredBell.AirState.IsSealed && Math.Abs(restoredBell.AirState.AirSeconds - 142.5f) < 0.1f,
            $"Unloaded Diving Bell must preserve seal & 142.5s air, got sealed={restoredBell.AirState.IsSealed}, air={restoredBell.AirState.AirSeconds}");

        // M3.5 Dock Crane <-> Hand Cart & Sailboat slot transfers (Barrel + Diving Bell + Occupied Reject)
        // Place Hand Cart under Dock Crane at +Z=2.5 (baseX + 0.5, baseY, baseZ + 2.5)
        ba.SetBlock(0, new BlockPos(baseX, baseY, baseZ + 2, 0));
        ba.SetBlock(0, new BlockPos(baseX, baseY, baseZ + 3, 0));
        cart.Pos.SetPos(baseX + 0.5, baseY, baseZ + 2.5);

        // Place sealed liquid Barrel at (baseX + 2, baseY, baseZ) and hoist onto Hand Cart
        var dockBarrelPos = new BlockPos(baseX + 2, baseY, baseZ, 0);
        ba.SetBlock(0, dockBarrelPos);
        ba.SetBlock(barrelBlock.Id, dockBarrelPos);
        var dockBarrel = ba.GetBlockEntity(dockBarrelPos) as BlockEntityBarrel;
        Assert(dockBarrel != null, "Dock barrel must initialize");
        dockBarrel!.Inventory[0].Itemstack = new ItemStack(plankItem, 3);
        dockBarrel.Inventory[1].Itemstack = new ItemStack(waterItem, 400);
        dockBarrel.SealBarrel();

        crane.State.Payload = null;
        crane.State.LatchedEntityId = 0;
        crane.State.Yaw = 0.5f * MathF.PI;
        crane.State.TrolleyOffset = 2.0f;
        crane.State.CableDepth = CraneConfig.JibPivotHeight - 0.5f;
        Assert(crane.TryToggleLatch(null, out string? craneErr), $"Dock crane barrel pickup failed: {craneErr}");

        crane.State.Yaw = 0f;
        crane.State.TrolleyOffset = 2.0f;
        crane.State.CableDepth = CraneConfig.JibPivotHeight - 0.85f;
        Assert(crane.TryToggleLatch(null, out craneErr), $"Dock crane barrel -> Hand Cart slot failed: {craneErr}");
        Assert(!cart.IsCargoEmpty && cart.GetCargoSlot()?.Itemstack?.Block is BlockBarrel, "Hand Cart must hold stowed Barrel");
        var barrelAttachIface = cart.GetCargoSlot()?.Itemstack?.Collectible?.GetCollectibleInterface<IAttachedInteractions>();
        Assert(barrelAttachIface != null && !barrelAttachIface!.OnTryDetach(cart.GetCargoSlot()!, 0, cart),
            "Bare-hand detach of sealed Barrel must be rejected");

        // Lift Barrel back from Hand Cart and place onto ground at (baseX - 2, baseY, baseZ + 2)
        Assert(crane.TryToggleLatch(null, out craneErr), $"Dock crane pickup Barrel from Hand Cart failed: {craneErr}");
        crane.State.Yaw = 1.5f * MathF.PI;
        crane.State.TrolleyOffset = 2.0f;
        crane.State.CableDepth = CraneConfig.JibPivotHeight - 1.15f;
        ba.SetBlock(0, new BlockPos(baseX - 2, baseY, baseZ, 0));
        ba.SetBlock(stoneBlock.Id, new BlockPos(baseX - 2, baseY - 1, baseZ, 0));
        Assert(crane.TryToggleLatch(null, out craneErr), $"Dock crane place Barrel from Hand Cart failed: {craneErr}");
        var finalBarrel = ba.GetBlockEntity(new BlockPos(baseX - 2, baseY, baseZ, 0)) as BlockEntityBarrel;
        Assert(finalBarrel != null && finalBarrel.Sealed && finalBarrel.Inventory[1].StackSize == 400,
            "Barrel round-tripped through Hand Cart must preserve Sealed=true and 400x waterportion");

        // M3.6 Sailboat Davit Crane: water pool, in-boat assembly, prow anchor, sailing drag, Diving Bell deploy/recover
        for (int dx = -8; dx <= -4; dx++)
        {
            for (int dz = -6; dz <= 6; dz++)
            {
                ba.SetBlock(stoneBlock.Id, new BlockPos(baseX + dx, baseY - 5, baseZ + dz, 0));
                for (int wy = baseY - 4; wy <= baseY - 1; wy++)
                {
                    ba.SetBlock(waterBlock.Id, new BlockPos(baseX + dx, wy, baseZ + dz, 0));
                }
                for (int ay = baseY; ay <= baseY + 5; ay++)
                {
                    ba.SetBlock(0, new BlockPos(baseX + dx, ay, baseZ + dz, 0));
                }
            }
        }

        EntityProperties? boatProps = sapi.World.GetEntityType(new AssetLocation("game:boat-sailed-oak"));
        Assert(boatProps != null, "Vanilla game:boat-sailed-oak entity type must exist");
        var boat = sapi.World.ClassRegistry.CreateEntity(boatProps!) as EntityBoat;
        Assert(boat != null, "Spawned boat must be EntityBoat");
        boat!.Pos.SetPos(baseX - 5.5, baseY - 1.0, baseZ + 0.5);
        boat.Pos.Yaw = 0f;
        sapi.World.SpawnEntity(boat);

        EntityBehaviorSailboatDavit? davitBh = boat.GetBehavior<EntityBehaviorSailboatDavit>();
        Assert(davitBh != null, "patches/boat-sailed.json must attach EntityBehaviorSailboatDavit to EntityBoat");

        int davitBhIdx = -1;
        int rideableAccIdx = -1;
        for (int bi = 0; bi < boat.SidedProperties.Behaviors.Count; bi++)
        {
            if (boat.SidedProperties.Behaviors[bi] is EntityBehaviorSailboatDavit) davitBhIdx = bi;
            else if (boat.SidedProperties.Behaviors[bi] is EntityBehaviorRideableAccessories) rideableAccIdx = bi;
        }
        Assert(davitBhIdx >= 0 && rideableAccIdx >= 0 && davitBhIdx < rideableAccIdx,
            $"EntityBehaviorSailboatDavit ({davitBhIdx}) must precede EntityBehaviorRideableAccessories ({rideableAccIdx})");

        // Verify sailboatdavit-stage0/1/2 IsAttachable renders on boat (regression for invisible mast) while OnTryAttach restricts to stage0
        Item stage0Item = RequireItem(sapi.World, ModConstants.SailboatDavitStage0Code);
        Item stage1Item = RequireItem(sapi.World, ModConstants.SailboatDavitStage1Code);
        Item stage2Item = RequireItem(sapi.World, ModConstants.SailboatDavitStage2Code);
        var stage0Stack = new ItemStack(stage0Item);
        var stage1Stack = new ItemStack(stage1Item);
        var stage2Stack = new ItemStack(stage2Item);
        Assert(IAttachableToEntity.FromCollectible(stage0Item)?.IsAttachable(boat, stage0Stack) == true, "Stage 0 davit must be attachable/renderable on boat");
        Assert(IAttachableToEntity.FromCollectible(stage1Item)?.IsAttachable(boat, stage1Stack) == true, "Stage 1 davit must remain IsAttachable=true on boat so mast renders");
        Assert(IAttachableToEntity.FromCollectible(stage2Item)?.IsAttachable(boat, stage2Stack) == true, "Stage 2 davit must remain IsAttachable=true on boat so mast renders");
        Assert(IAttachableToEntity.FromCollectible(stage0Item)?.IsAttachable(cart, stage0Stack) == false, "Sailboat Davit must return IsAttachable=false on Hand Cart");

        var stage0Dummy = new DummySlot(stage0Stack);
        var stage1Dummy = new DummySlot(stage1Stack);
        var stage2Dummy = new DummySlot(stage2Stack);
        var davitAttachIface = stage0Item as IAttachedInteractions;
        Assert(davitAttachIface != null && !davitAttachIface.OnTryAttach(stage0Dummy, 0, cart),
            "Sailboat Davit must be rejected on Hand Cart");
        Assert((stage1Item as IAttachedInteractions)?.OnTryAttach(stage1Dummy, 5, boat) == false,
            "Stage 1 davit must be rejected by OnTryAttach");
        Assert((stage2Item as IAttachedInteractions)?.OnTryAttach(stage2Dummy, 5, boat) == false,
            "Stage 2 davit must be rejected by OnTryAttach");

        // Attach stage0 to Sailboat slot 5 ("Left Storage 1") and build stage0 -> stage1 -> stage2
        EntityBehaviorRideableAccessories? boatAcc = boat.GetBehavior<EntityBehaviorRideableAccessories>();
        Assert(boatAcc != null && boatAcc.Inventory.Count > 9, "Sailboat must have RideableAccessories storage slots");
        boatAcc!.Inventory[5].Itemstack = new ItemStack(stage0Item);
        boatAcc.Inventory[5].MarkDirty();
        boatAcc.storeInv();

        buildInv[0].Itemstack = new ItemStack(plankItem, 10);
        buildInv[1].Itemstack = new ItemStack(metalPlateItem, 4);
        buildInv[2].Itemstack = new ItemStack(ropeItem, 6);
        Assert(Items.ItemSailboatDavit.TryAdvanceInBoatStageWithInventory(boatAcc.Inventory[5], 5, boat, buildInv, null, false, boatAcc.storeInv),
            "Davit stage 0->1 failed");
        var stage1Davit = boatAcc.Inventory[5].Itemstack?.Collectible as Items.ItemSailboatDavit;
        Assert(stage1Davit != null && !stage1Davit!.OnTryDetach(boatAcc.Inventory[5], 5, boat),
            "Davit stage >= 1 must block bare-hand removal");
        Assert(Items.ItemSailboatDavit.TryAdvanceInBoatStageWithInventory(boatAcc.Inventory[5], 5, boat, buildInv, null, false, boatAcc.storeInv),
            "Davit stage 1->2 failed");

        SailboatDavitInstance? davit = davitBh!.GetDavitInstance(5);
        Assert(davit != null, "Completed Stage-2 Davit must register SailboatDavitInstance");
        Assert(Math.Abs(davit!.State.Yaw - MathF.PI) < 0.01f,
            $"Newly completed Stage-2 Davit should initialize stowed aft (PI), got {davit.State.Yaw}");
        Assert(davitAttachIface!.OnTryAttach(stage0Dummy, 6, boat) == false,
            "Sailboat must reject attaching a second Davit Crane when one is already installed");
        IMountableSeat? davitSeat = davitBh.FindSeatForSlot(5);
        Assert(davitSeat != null && davitSeat.Config != null && !davitSeat.Config.Controllable,
            "Completed Stage-2 Davit must register non-steerable winch seat");

        // Prow anchor check for solo winch counterweight
        Assert(!davit!.IsCounterweighted, "Davit must report IsCounterweighted=false before prow Boat Anchor is mounted");
        boatAcc.Inventory[0].Itemstack = new ItemStack(anchorItem);
        boatAcc.Inventory[0].MarkDirty();
        boatAcc.storeInv();
        Assert(davit.IsCounterweighted, "Davit must report IsCounterweighted=true once prow Boat Anchor is mounted");

        // Sail-furling lock state check (retracted empty Davit allows sailing; lowered Davit locks sails)
        davit.State.CableDepth = 0.9f;
        Assert(!davitBh.IsAnyDavitExtended(), "Stowed empty davit cable must allow sail unfurling");
        davit.State.CableDepth = 3.5f;
        Assert(davitBh.IsAnyDavitExtended(), "Lowered davit cable must engage sail-furling lock");
        davit.State.CableDepth = 0.9f;

        // Live boat-sailed jib orientation alignment check (ensures ORIGIN rotationY=180 does not flip hook 180 deg)
        var testSlotMat = new Matrixf();
        var testJibPivotMat = new Matrixf();
        (float BoatYaw, float DavitYaw)[] yawPairs = { (0f, 0f), (0f, MathF.PI * 0.5f), (1.1f, 2.3f) };
        foreach (var (testBoatYaw, testDavitYaw) in yawPairs)
        {
            boat.Pos.Yaw = testBoatYaw;
            davit.State.Yaw = testDavitYaw;
            davit.State.TrolleyOffset = 2.0f;
            davit.State.CableDepth = 1.5f;

            float worldYaw = CraneKinematics.NormalizeYaw(davit.BaseWorldYaw + davit.State.Yaw);
            Assert(CarrierSlotService.TryBuildSlotWorldTransform(boat, "LStore1AP", testSlotMat),
                "TryBuildSlotWorldTransform must resolve LStore1AP on live EntityBoat");
            DavitCraneRenderer.BuildJibPivotMatrix(testSlotMat, davit.Envelope.JibPivotHeight, worldYaw, testJibPivotMat);

            Vec4f trolleyRel = testJibPivotMat.TransformVector(new Vec4f(0f, 0f, davit.State.TrolleyOffset, 1f));
            double renderHookX = boat.Pos.X + trolleyRel.X;
            double renderHookY = boat.Pos.InternalY + trolleyRel.Y - davit.State.CableDepth;
            double renderHookZ = boat.Pos.Z + trolleyRel.Z;

            Assert(davit.TryGetHookWorldPos(out double simHookX, out double simHookY, out double simHookZ),
                "TryGetHookWorldPos must succeed");
            double horizErr = Math.Sqrt((renderHookX - simHookX) * (renderHookX - simHookX)
                + (renderHookZ - simHookZ) * (renderHookZ - simHookZ));
            double vertErr = Math.Abs(renderHookY - simHookY);
            Assert(horizErr < 0.02 && vertErr < 0.02,
                $"Sailboat Davit rendered hook ({renderHookX:F3},{renderHookY:F3},{renderHookZ:F3}) must match simulation ({simHookX:F3},{simHookY:F3},{simHookZ:F3}) for yaw=({testBoatYaw:F2},{testDavitYaw:F2})");
        }
        boat.Pos.Yaw = 0f;

        // Vertical seabed collision checks on Sailboat Davit swung outboard over open water (empty hook & carried container)
        double seabedTopY = baseY - 4.0;
        double boatDeckTopY = boat.Pos.InternalY + CraneCollisionService.SailboatFloorTopOffsetY;

        davit.State.Yaw = 1.5f * MathF.PI;
        davit.State.TrolleyOffset = 2.5f;
        davit.State.CableDepth = 0.9f;
        davit.ActiveInput.Reset();
        davit.ActiveInput.CableDir = 1;
        for (int i = 0; i < 120; i++)
        {
            davit.StepServerSimulation(0.05f);
        }
        davit.ActiveInput.Reset();

        double davitEmptyBottomY = CraneKinematics.ComputeAssemblyBottomY(
            davit.AnchorWorldPos.Y,
            davit.State.CableDepth,
            CraneConfig.GetAssemblyBottomOffset(false),
            davit.Envelope);
        Assert(Math.Abs(davitEmptyBottomY - seabedTopY) < 0.05,
            $"Sailboat Davit outboard empty hook should stop at seabed top {seabedTopY}, got {davitEmptyBottomY}");

        davit.State.Payload = new CranePayloadData { BlockCode = "game:chest-east" };
        davit.State.CableDepth = 0.9f;
        davit.ActiveInput.CableDir = 1;
        for (int i = 0; i < 120; i++)
        {
            davit.StepServerSimulation(0.05f);
        }
        davit.ActiveInput.Reset();

        double davitLoadedBottomY = CraneKinematics.ComputeAssemblyBottomY(
            davit.AnchorWorldPos.Y,
            davit.State.CableDepth,
            CraneConfig.GetAssemblyBottomOffset(true),
            davit.Envelope);
        Assert(Math.Abs(davitLoadedBottomY - seabedTopY) < 0.05,
            $"Sailboat Davit outboard carried chest should stop at seabed top {seabedTopY}, got {davitLoadedBottomY}");

        // Sailboat bottom collision checks: swung aft over midship deck (empty hook & carried chest)
        davit.State.Payload = null;
        davit.State.Yaw = MathF.PI;
        davit.State.TrolleyOffset = 1.5f;
        davit.State.CableDepth = 0.9f;
        davit.ActiveInput.CableDir = 1;
        for (int i = 0; i < 80; i++)
        {
            davit.StepServerSimulation(0.05f);
        }
        davit.ActiveInput.Reset();

        double davitDeckEmptyY = CraneKinematics.ComputeAssemblyBottomY(
            davit.AnchorWorldPos.Y,
            davit.State.CableDepth,
            CraneConfig.GetAssemblyBottomOffset(false),
            davit.Envelope);
        Assert(Math.Abs(davitDeckEmptyY - boatDeckTopY) < 0.05,
            $"Sailboat Davit empty hook over deck must stop at boat bottom {boatDeckTopY}, got {davitDeckEmptyY}");

        davit.State.Payload = new CranePayloadData { BlockCode = "game:chest-east" };
        davit.State.CableDepth = 0.9f;
        davit.ActiveInput.CableDir = 1;
        for (int i = 0; i < 80; i++)
        {
            davit.StepServerSimulation(0.05f);
        }
        davit.ActiveInput.Reset();

        double davitDeckLoadedY = CraneKinematics.ComputeAssemblyBottomY(
            davit.AnchorWorldPos.Y,
            davit.State.CableDepth,
            CraneConfig.GetAssemblyBottomOffset(true),
            davit.Envelope);
        Assert(Math.Abs(davitDeckLoadedY - boatDeckTopY) < 0.05,
            $"Sailboat Davit carried chest over deck must stop at boat bottom {boatDeckTopY}, got {davitDeckLoadedY}");

        // Verify live rotated EntityBoat storage slot coordinates lie within ProbeSailboatBottomSurface
        float prevBoatYaw = boat.Pos.Yaw;
        boat.Pos.Yaw = 1.1f;
        Assert(CarrierSlotService.TryGetSlotWorldPosition(boat, "LStore1AP", out Vec3d rotL1, out _),
            "Rotated LStore1AP must resolve");
        Assert(CarrierSlotService.TryGetSlotWorldPosition(boat, "RStore1AP", out Vec3d rotR1, out _),
            "Rotated RStore1AP must resolve");
        double rotDeckTop = boat.Pos.InternalY + CraneCollisionService.SailboatFloorTopOffsetY;
        Assert(CraneCollisionService.ProbeSailboatBottomSurface(rotL1.X, rotL1.Z, 0.0, rotDeckTop + 0.15, rotDeckTop - 0.15, boat.Pos.X, boat.Pos.InternalY, boat.Pos.Z, boat.Pos.Yaw).HasValue,
            "Rotated live LStore1AP must hit ProbeSailboatBottomSurface");
        Assert(CraneCollisionService.ProbeSailboatBottomSurface(rotR1.X, rotR1.Z, 0.0, rotDeckTop + 0.15, rotDeckTop - 0.15, boat.Pos.X, boat.Pos.InternalY, boat.Pos.Z, boat.Pos.Yaw).HasValue,
            "Rotated live RStore1AP must hit ProbeSailboatBottomSurface");
        boat.Pos.Yaw = prevBoatYaw;

        davit.State.Payload = null;
        davit.State.CableDepth = 0.9f;

        // Stow sealed Diving Bell into Sailboat Right Storage 1 (slot 9), verify occupied refusal first
        EntityAgent bellOccupant = SpawnTestAgent(sapi, "game:hare-european-adult-male", restoredBell.Pos.X, restoredBell.Pos.Y, restoredBell.Pos.Z);
        Assert(bellOccupant.TryMount(restoredBell), "Occupant should mount Diving Bell");
        Assert(CarrierSlotService.TryGetSlotWorldPosition(boat, "RStore1AP", out Vec3d r1Center, out Vec3d r1Base), "RStore1AP world pos should resolve");
        WearableSlotConfig[]? boatSlotCfgs = CarrierSlotService.GetWearableSlotConfigs(boat);
        var r1Target = new CarrierSlotTarget(boat, boatAcc, 9, "Right Storage 1", "RStore1AP", r1Center, r1Base, boatAcc.Inventory[9], boatSlotCfgs![9]);
        Assert(!CargoTransferService.TryStowHoistCageIntoSlot(sapi.World, null, r1Target, restoredBell, out string? stowErr)
            && stowErr == CarrierSlotService.ErrorStowOccupied,
            $"Occupied Diving Bell must be refused from Cargo Slot, got {stowErr}");

        bellOccupant.TryUnmount();
        bellOccupant.Die(EnumDespawnReason.Removed);
        Assert(CargoTransferService.TryStowHoistCageIntoSlot(sapi.World, null, r1Target, restoredBell, out stowErr),
            $"Unoccupied Diving Bell stow into Sailboat slot failed: {stowErr}");
        Assert(!boatAcc.Inventory[9].Empty, "Sailboat Right Storage 1 must hold stowed Diving Bell");

        // Use Sailboat Davit to extract Diving Bell from boat slot, lower into water, and re-stow
        davit.State.Yaw = 0f;
        davit.State.TrolleyOffset = 1.9f;
        davit.State.CableDepth = 2.0f;
        Assert(davit.TryGetHookWorldPos(out double dhx, out double dhy, out double dhz), "Davit hook pos should resolve");
        // Aim davit hook near RStore1AP
        double relDx = r1Center.X - davit.AnchorWorldPos.X;
        double relDz = r1Center.Z - davit.AnchorWorldPos.Z;
        double relDist = Math.Sqrt(relDx * relDx + relDz * relDz);
        davit.State.Yaw = CraneKinematics.NormalizeYaw((float)Math.Atan2(relDx, relDz) - davit.BaseWorldYaw);
        davit.State.TrolleyOffset = CraneKinematics.ClampTrolley((float)relDist, davit.Envelope);
        davit.State.CableDepth = CraneKinematics.ClampCableDepth((float)(davit.AnchorWorldPos.Y + davit.Envelope.JibPivotHeight - (r1Center.Y + 0.3)), davit.Envelope);

        Assert(davit.TryToggleLatch(null, out string? davitErr), $"Sailboat Davit extract Diving Bell from boat slot failed: {davitErr}");
        Assert(davit.State.HasLatchedEntity, "Sailboat Davit must latch extracted Diving Bell");
        Assert(boatAcc.Inventory[9].Empty, "Sailboat slot must empty after Davit extracts Diving Bell");

        // Non-destructive chunk unload must preserve latched entity and payload
        davitBh.CleanupSlotOnDespawn(5, destructive: false);
        Assert(davit.State.HasLatchedEntity && davit.ResolveLatchedCage()?.IsAttachedToCrane == true,
            "Non-destructive unload must preserve latched Diving Bell on Sailboat Davit");

        // Vertical seabed & boat bottom collision checks with latched Diving Bell
        float savedYaw = davit.State.Yaw;
        float savedTrolley = davit.State.TrolleyOffset;
        float savedCable = davit.State.CableDepth;

        davit.State.Yaw = 1.5f * MathF.PI;
        davit.State.TrolleyOffset = 2.5f;
        davit.State.CableDepth = 0.9f;
        davit.ActiveInput.Reset();
        davit.ActiveInput.CableDir = 1;
        for (int i = 0; i < 120; i++)
        {
            davit.StepServerSimulation(0.05f);
        }
        davit.ActiveInput.Reset();

        double davitBellBottomY = CraneKinematics.ComputeAssemblyBottomY(
            davit.AnchorWorldPos.Y,
            davit.State.CableDepth,
            CraneConfig.HoistCageAssemblyBottomOffset,
            davit.Envelope);
        EntityHoistCage? latchedBell = davit.ResolveLatchedCage();
        Assert(latchedBell != null, "Latched Diving Bell must still resolve during lowering check");
        Assert(Math.Abs(davitBellBottomY - seabedTopY) < 0.05 && Math.Abs(latchedBell!.Pos.InternalY - seabedTopY) < 0.05,
            $"Sailboat Davit outboard latched Diving Bell should stop at seabed top {seabedTopY}, got bottom={davitBellBottomY}, entityY={latchedBell?.Pos.InternalY}");

        // Latched Diving Bell over midship deck must stop on sailboat bottom (and not self-collide with own bell)
        davit.State.Yaw = MathF.PI;
        davit.State.TrolleyOffset = 1.5f;
        davit.State.CableDepth = davit.Envelope.MinCableDepth;
        davit.StepServerSimulation(0.05f);
        davit.ActiveInput.Reset();
        davit.ActiveInput.CableDir = 1;
        for (int i = 0; i < 80; i++)
        {
            davit.StepServerSimulation(0.05f);
        }
        davit.ActiveInput.Reset();

        double davitDeckBellY = CraneKinematics.ComputeAssemblyBottomY(
            davit.AnchorWorldPos.Y,
            davit.State.CableDepth,
            CraneConfig.HoistCageAssemblyBottomOffset,
            davit.Envelope);
        Assert(Math.Abs(davitDeckBellY - boatDeckTopY) < 0.05 && Math.Abs(latchedBell!.Pos.InternalY - boatDeckTopY) < 0.05,
            $"Sailboat Davit latched Diving Bell over deck should stop at boat bottom {boatDeckTopY}, got bottom={davitDeckBellY}, entityY={latchedBell?.Pos.InternalY}");

        // Hoist Cage top collision check: dock crane lowering an empty hook over an unlatched cage stops at cage top
        EntityHoistCage topTestCage = SpawnHoistEntity(sapi, ModConstants.DivingBellCode, crane.Pos.X + 0.5, baseY, crane.Pos.Z + 2.5);
        crane.State.Payload = null;
        crane.State.LatchedEntityId = 0;
        crane.State.Yaw = 0f;
        crane.State.TrolleyOffset = 2.0f;
        crane.State.CableDepth = CraneConfig.MinCableDepth;
        crane.ActiveInput.Reset();
        crane.ActiveInput.CableDir = 1;
        for (int i = 0; i < 80; i++)
        {
            crane.StepServerSimulation(0.05f);
        }
        crane.ActiveInput.Reset();

        double dockHookTopY = CraneKinematics.ComputeAssemblyBottomY(
            crane.Pos.InternalY,
            crane.State.CableDepth,
            CraneConfig.GetAssemblyBottomOffset(false));
        double expectedCageTopY = topTestCage.Pos.InternalY + CraneConfig.HoistCageHeightBlocks;
        Assert(Math.Abs(dockHookTopY - expectedCageTopY) < 0.05,
            $"Descending crane hook must stop on top of unlatched Diving Bell {expectedCageTopY}, got {dockHookTopY}");
        topTestCage.Die(EnumDespawnReason.Removed);
        crane.State.CableDepth = CraneConfig.DefaultCableDepth;

        davit.State.Yaw = savedYaw;
        davit.State.TrolleyOffset = savedTrolley;
        davit.State.CableDepth = savedCable;

        // Shoreline Diving Bell placement check: taller Davit must set a bell onto shoreline ground at baseY (not baseY - 1)
        double shoreSideOffset = davit.AnchorWorldPos.X <= boat.Pos.X ? -2.2 : 2.2;
        var shoreBlockPos = new BlockPos(
            (int)Math.Floor(davit.AnchorWorldPos.X + shoreSideOffset),
            baseY - 1,
            (int)Math.Floor(davit.AnchorWorldPos.Z),
            0);
        int prevShoreId = ba.GetBlock(shoreBlockPos).Id;
        ba.SetBlock(stoneBlock.Id, shoreBlockPos);
        for (int sy = 0; sy <= 3; sy++) ba.SetBlock(0, shoreBlockPos.UpCopy(1 + sy));

        double shoreDx = (shoreBlockPos.X + 0.5) - davit.AnchorWorldPos.X;
        double shoreDz = (shoreBlockPos.Z + 0.5) - davit.AnchorWorldPos.Z;
        double shoreDist = Math.Sqrt(shoreDx * shoreDx + shoreDz * shoreDz);
        davit.State.Yaw = CraneKinematics.NormalizeYaw((float)Math.Atan2(shoreDx, shoreDz) - davit.BaseWorldYaw);
        davit.State.TrolleyOffset = CraneKinematics.ClampTrolley((float)shoreDist, davit.Envelope);
        davit.State.CableDepth = davit.Envelope.MinCableDepth;
        davit.StepServerSimulation(0.05f);

        Assert(davit.TryToggleLatch(null, out davitErr), $"Shoreline Diving Bell release failed: {davitErr}");
        Assert(!davit.State.HasLatchedEntity && Math.Abs(latchedBell!.Pos.InternalY - baseY) < 0.05,
            $"Shoreline Diving Bell should land at baseY={baseY}, got {latchedBell?.Pos.InternalY}");

        // Re-latch Diving Bell from shoreline and restore dock state before re-stowing into slot 9
        Assert(davit.TryToggleLatch(null, out davitErr) && davit.State.HasLatchedEntity,
            $"Re-latching shoreline Diving Bell failed: {davitErr}");
        ba.SetBlock(prevShoreId, shoreBlockPos);
        davit.State.Yaw = savedYaw;
        davit.State.TrolleyOffset = savedTrolley;
        davit.State.CableDepth = savedCable;

        // Re-stow back into Right Storage 1 via Davit
        Assert(davit.TryToggleLatch(null, out davitErr), $"Sailboat Davit re-stow Diving Bell failed: {davitErr}");
        Assert(!davit.State.HasLatchedEntity && !boatAcc.Inventory[9].Empty, "Davit must cleanly re-stow Diving Bell into Sailboat slot");

        // Saw disassembly tests:
        // 1. Verify patched Saw behavior runs BEFORE vanilla EntityDeconstructTool so boat is never destroyed.
        Item sawItem = RequireItem(sapi.World, "game:saw-tinbronze");
        Assert(sawItem.CollectibleBehaviors.Length > 0 && sawItem.CollectibleBehaviors[0] is Items.CollectibleBehaviorDavitSaw,
            "game:saw-* must carry CollectibleBehaviorDavitSaw at behavior index 0 ahead of EntityDeconstructTool");

        EntityAgent sawUser = SpawnTestAgent(sapi, "game:hare-european-adult-male", boat.Pos.X, boat.Pos.InternalY + 0.5, boat.Pos.Z);
        var sawDummySlot = new DummySlot(new ItemStack(sawItem));

        // 2. Sawing the boat hull (SelectionBoxIndex=0, HitPosition away from Davit) must be blocked cleanly.
        var hullSel = new EntitySelection { Entity = boat, SelectionBoxIndex = 0, HitPosition = new Vec3d(0, 0.5, -1.8) };
        var hullHandHandling = EnumHandHandling.NotHandled;
        sawItem.OnHeldInteractStart(sawDummySlot, sawUser, null!, hullSel, true, ref hullHandHandling);
        sawItem.OnHeldInteractStop(3.0f, sawDummySlot, sawUser, null!, hullSel);
        Assert(boat.Alive && !boatAcc.Inventory[5].Empty,
            "Sawing sailboat hull while Davit is installed must not dismantle the boat or the Davit");

        // 3. Replicate VS 1.22.7 server HandleHandInteraction (SelectionBoxIndex == 0, HitPosition on LStore1AP).
        Assert(CarrierSlotService.TryGetSlotWorldPosition(boat, "LStore1AP", out Vec3d l1Center, out _),
            "LStore1AP world position must resolve for Saw HitPosition test");
        Vec3d davitHitOffset = l1Center.SubCopy(boat.Pos.X, boat.Pos.InternalY, boat.Pos.Z);
        var davitSel = new EntitySelection { Entity = boat, SelectionBoxIndex = 0, HitPosition = davitHitOffset };

        // Sailboat Davit <-> Sail furling mutual exclusion checks
        Assert(CarrierSlotService.TryGetSlotWorldPosition(boat, "LowerMastAP", out Vec3d mastCenter, out _),
            "LowerMastAP world position must resolve for sail lock test");
        Vec3d mastHitOffset = mastCenter.SubCopy(boat.Pos.X, boat.Pos.InternalY, boat.Pos.Z);
        boat.WatchedAttributes.SetInt("sailPosition", 1);
        Assert(!EntityBehaviorSailboatDavit.IsSailFurled(boat), "sailPosition=1 must report unfurled");
        Assert(!davit.TryToggleLatch(null, out string? sailLockErr) && sailLockErr == "davit-error-furl-sail",
            $"Davit latch must refuse while sail unfurled, got {sailLockErr}");
        boat.OnInteract(sawUser, sawDummySlot, davitHitOffset, EnumInteractMode.Interact);
        Assert(davit.Controller == null, "Davit seat mount must be blocked by Harmony while sail is unfurled");

        boat.WatchedAttributes.SetInt("sailPosition", 0);
        davit.State.CableDepth = davit.Envelope.DefaultCableDepth + 0.6f;
        Assert(davitBh.IsAnyDavitExtended(), "Extended Davit must report IsAnyDavitExtended=true");
        boat.OnInteract(sawUser, sawDummySlot, mastHitOffset, EnumInteractMode.Interact);
        Assert(EntityBehaviorSailboatDavit.IsSailFurled(boat), "Sail unfurl via LowerMastAP must stay blocked while Davit is extended");
        davit.State.CableDepth = davit.Envelope.DefaultCableDepth;

        // Zero-silent-deletion check: destructive despawn on a loaded Davit must clear payload and drop item
        davit.State.Payload = new CranePayloadData { BlockCode = "game:chest-east" };
        davitBh.CleanupSlotOnDespawn(5, destructive: true);
        Assert(!davit.State.HasPayload, "Destructive Davit despawn must eject and clear suspended payload");

        davit.State.Payload = new CranePayloadData { BlockCode = "game:chest-east" };
        var davitBlockedHandling = EnumHandHandling.NotHandled;
        sawItem.OnHeldInteractStart(sawDummySlot, sawUser, null!, davitSel, true, ref davitBlockedHandling);
        Assert(!sawItem.OnHeldInteractStep(0.1f, sawDummySlot, sawUser, null!, davitSel),
            "Sawing a loaded Sailboat Davit must stop immediately in OnHeldInteractStep");
        sawItem.OnHeldInteractStop(3.0f, sawDummySlot, sawUser, null!, davitSel);
        Assert(boat.Alive && !boatAcc.Inventory[5].Empty,
            "Sawing a loaded Davit via Saw behavior must be refused and keep both boat and Davit intact");

        davit.State.Payload = null;
        var davitClearHandling = EnumHandHandling.NotHandled;
        sawItem.OnHeldInteractStart(sawDummySlot, sawUser, null!, davitSel, true, ref davitClearHandling);
        Assert(sawItem.OnHeldInteractStep(1.0f, sawDummySlot, sawUser, null!, davitSel),
            "Sawing an empty unoccupied Sailboat Davit must continue cleanly on server (even with SelectionBoxIndex == 0)");
        sawItem.OnHeldInteractStop(3.0f, sawDummySlot, sawUser, null!, davitSel);
        Assert(boat.Alive, "Sawing Sailboat Davit must leave the sailboat itself alive");
        Assert(boatAcc.Inventory[5].Empty && davitBh.GetDavitInstance(5) == null && davitBh.FindSeatForSlot(5) == null,
            "Stage-2 Saw disassembly must clear slot, remove host instance, and remove winch seat");
        Assert(davitAttachIface.OnTryAttach(stage0Dummy, 6, boat),
            "Sailboat must allow attaching a Davit Crane again once the previous one is dismantled");

        boatAcc.Inventory[6].Itemstack = new ItemStack(stage0Item);
        boatAcc.Inventory[6].MarkDirty();
        boatAcc.storeInv();
        buildInv[0].Itemstack = new ItemStack(plankItem, 4);
        buildInv[1].Itemstack = new ItemStack(metalPlateItem, 1);
        Assert(Items.ItemSailboatDavit.TryAdvanceInBoatStageWithInventory(boatAcc.Inventory[6], 6, boat, buildInv, null, false, boatAcc.storeInv),
            "Davit slot 6 stage 0->1 failed");
        Assert(Items.ItemSailboatDavit.TryLossySawDisassemble(boatAcc.Inventory[6], 6, boat, sawUser, boatAcc.storeInv),
            "Saw disassembly must also succeed on Stage-1 Sailboat Davit");
        Assert(boatAcc.Inventory[6].Empty, "Stage-1 Saw disassembly must clear slot");
        sawUser.Die(EnumDespawnReason.Removed);

        // M3.6 Reverse-stage Hand Cart disassembly (pulled guard -> Stage 1 -> Stage 0 -> despawned)
        Assert(cart.IsCargoEmpty, "Hand Cart must be empty before reverse-stage disassembly test");
        EntityAgent disPuller = SpawnTestAgent(sapi, "game:hare-european-adult-male", cart.Pos.X, cart.Pos.InternalY, cart.Pos.Z + 1.4);
        Assert(cart.TryAttachPuller(disPuller, out _), "Attaching puller for disassembly guard check failed");
        Assert(!cart.TryRevertToConstructionStage(null, out _, out string? disErr) && disErr == "handcart-error-inuse",
            $"Reverse disassembly must reject pulled cart, got {disErr}");
        cart.DetachPuller(true);
        disPuller.Die(EnumDespawnReason.Removed);

        Assert(cart.TryRevertToConstructionStage(null, out EntityMechanicaConstruction? revertedSite, out disErr) && revertedSite != null,
            $"Reverse disassembly Stage 2->1 failed: {disErr}");
        Assert(!cart.Alive && revertedSite!.IsHandCartConstruction && revertedSite.CurrentStage == 1,
            $"Reverted cart site must be Stage 1 construction, got alive={revertedSite?.Alive}, stage={revertedSite?.CurrentStage}");
        Assert(revertedSite!.TryRevertOneStage(null, out disErr) && revertedSite.Alive && revertedSite.CurrentStage == 0,
            $"Reverse disassembly Stage 1->0 failed: {disErr}");
        Assert(revertedSite.TryRevertOneStage(null, out disErr) && !revertedSite.Alive,
            $"Reverse disassembly Stage 0 reclaim failed: {disErr}");

        // M3.7 Stowed Crate & Stowed Barrel interactions + sealed barrel recipe auto-completion
        EntityBehaviorAttachable? boatAttach = boat.GetBehavior<EntityBehaviorAttachable>();
        Assert(boatAttach != null && boatAttach.Inventory.Count >= 11,
            "Sailboat must expose at least 11 attachable cargo slots for stowed container smoke tests");

        // Stowed Crate single & bulk transfers (slot 9)
        Block stowedCrateBlock = RequireBlock(sapi.World, "game:crate");
        var stowedCrateStack = new ItemStack(stowedCrateBlock);
        stowedCrateStack.Attributes.SetString("type", "wood-oak");
        stowedCrateStack.Attributes.SetString("lidState", "closed");
        boatAttach!.Inventory[9].Itemstack = stowedCrateStack;
        boatAttach.Inventory[9].MarkDirty();
        Assert(CargoFixBridge.IsCrateStackEmpty(sapi, boatAttach.Inventory[9].Itemstack),
            "Fresh stowed crate must start empty");

        Item carrotItem = RequireItem(sapi.World, "game:vegetable-carrot");
        var carrotSlot = new DummySlot(new ItemStack(carrotItem, 16));
        var receiveSlot = new DummySlot();

        Assert(CargoFixBridge.TryTransferCrateItems(sapi, boat, 9, carrotSlot, null, put: true, bulk: false),
            "Single put into stowed crate must succeed");
        Assert(carrotSlot.StackSize == 15 && !CargoFixBridge.IsCrateStackEmpty(sapi, boatAttach.Inventory[9].Itemstack),
            $"Expected 15 carrots remaining after single put, got {carrotSlot.StackSize}");

        Assert(CargoFixBridge.TryTransferCrateItems(sapi, boat, 9, carrotSlot, null, put: true, bulk: true),
            "Bulk put into stowed crate must succeed");
        Assert(carrotSlot.Empty, "Bulk put into stowed crate must drain held carrot stack");

        Assert(CargoFixBridge.TryTransferCrateItems(sapi, boat, 9, null, null, put: false, bulk: false, fallbackReceiveSlot: receiveSlot),
            "Single take from stowed crate must succeed");
        Assert(receiveSlot.StackSize == 1 && !CargoFixBridge.IsCrateStackEmpty(sapi, boatAttach.Inventory[9].Itemstack),
            $"Expected 1 carrot received after single take, got {receiveSlot.StackSize}");

        Assert(CargoFixBridge.TryTransferCrateItems(sapi, boat, 9, null, null, put: false, bulk: true, fallbackReceiveSlot: receiveSlot),
            "Bulk take from stowed crate must succeed");
        Assert(receiveSlot.StackSize == 16 && CargoFixBridge.IsCrateStackEmpty(sapi, boatAttach.Inventory[9].Itemstack),
            $"Expected 16 carrots received and empty crate after bulk take, got {receiveSlot.StackSize}");

        boatAttach.Inventory[9].Itemstack = null;
        boatAttach.Inventory[9].MarkDirty();

        // Stowed Barrel liquid pour/scoop + sealed recipe auto-completion (slot 10)
        boatAttach.Inventory[10].Itemstack = new ItemStack(barrelBlock);
        boatAttach.Inventory[10].MarkDirty();
        EntityAgent barrelTester = SpawnTestAgent(sapi, "game:hare-european-adult-male", boat.Pos.X, boat.Pos.InternalY + 0.5, boat.Pos.Z);

        var bucketBlock = (BlockLiquidContainerBase)RequireBlock(sapi.World, "game:woodbucket");
        var bucketStack = new ItemStack(bucketBlock);
        var fillWaterStack = new ItemStack(waterItem, 1000);
        bucketBlock.TryPutLiquid(bucketStack, fillWaterStack, 10f);
        var bucketSlot = new DummySlot(bucketStack);

        Assert(CargoFixBridge.TryHandleBarrelLiquidWithSlot(sapi, boat, 10, bucketSlot, barrelTester, null, shiftKey: false, ctrlKey: false),
            "Pouring water from woodbucket into stowed barrel must succeed");
        Assert(bucketBlock.GetCurrentLitres(bucketSlot.Itemstack) <= 0.01f,
            $"Woodbucket should be empty after pouring into stowed barrel, got {bucketBlock.GetCurrentLitres(bucketSlot.Itemstack)}L");

        var afterPourSession = StowedBarrelService.CreateAndLoadSession(sapi, boat.EntityId, 10, boatAttach.Inventory[10].Itemstack!);
        Assert(afterPourSession.Inventory[1].StackSize == 1000,
            $"Stowed barrel expected 1000x waterportion (10L), got {afterPourSession.Inventory[1].StackSize}");

        Assert(CargoFixBridge.TryHandleBarrelLiquidWithSlot(sapi, boat, 10, bucketSlot, barrelTester, null, shiftKey: false, ctrlKey: false),
            "Scooping water from stowed barrel back into woodbucket must succeed");
        Assert(bucketBlock.GetCurrentLitres(bucketSlot.Itemstack) >= 9.99f,
            $"Woodbucket should hold 10L after scooping from stowed barrel, got {bucketBlock.GetCurrentLitres(bucketSlot.Itemstack)}L");

        var afterScoopSession = StowedBarrelService.CreateAndLoadSession(sapi, boat.EntityId, 10, boatAttach.Inventory[10].Itemstack!);
        Assert(afterScoopSession.Inventory[1].Empty, "Stowed barrel liquid slot must be empty after full scoop");

        Item scrapedHideItem = RequireItem(sapi.World, "game:hide-scraped-small");
        Item weakTanninItem = RequireItem(sapi.World, "game:weaktanninportion");
        var sealSession = StowedBarrelService.CreateAndLoadSession(sapi, boat.EntityId, 10, boatAttach.Inventory[10].Itemstack!);
        sealSession.Inventory[0].Itemstack = new ItemStack(scrapedHideItem, 1);
        sealSession.Inventory[1].Itemstack = new ItemStack(weakTanninItem, 200);
        sealSession.Sealed = true;
        sealSession.SealedSinceTotalHours = sapi.World.Calendar.TotalHours - 73.0;
        StowedBarrelService.SaveToStack(boatAttach.Inventory[10].Itemstack!, sealSession);
        boatAttach.Inventory[10].MarkDirty();

        CargoFixBridge.TickVehicleBarrels(boat);

        Assert(!boatAttach.Inventory[10].Itemstack!.Attributes.GetBool("sealed"),
            "Completed stowed barrel recipe must auto-unseal on tick");
        var completedSession = StowedBarrelService.CreateAndLoadSession(sapi, boat.EntityId, 10, boatAttach.Inventory[10].Itemstack!);
        Assert(completedSession.Inventory[0].Itemstack?.Collectible?.Code.ToString() == "game:hide-prepared-small",
            $"Expected stowed barrel output game:hide-prepared-small, got {completedSession.Inventory[0].Itemstack?.Collectible?.Code}");

        RunStowedBarrelTraitLockAssertions(sapi, boat, boatAttach, barrelBlock, plankItem, waterItem);

        boatAttach.Inventory[10].Itemstack = null;
        boatAttach.Inventory[10].MarkDirty();
        boatAttach.storeInv();
        barrelTester.Die(EnumDespawnReason.Removed);

        boat.Die(EnumDespawnReason.Removed);
    }

    private static EntityMechanicaConstruction SpawnConstructionEntity(ICoreServerAPI sapi, string code, double x, double y, double z)
    {
        EntityProperties? props = sapi.World.GetEntityType(new AssetLocation(code));
        Assert(props != null, $"Required construction entity type not found: {code}");
        var entity = sapi.World.ClassRegistry.CreateEntity(props!) as EntityMechanicaConstruction;
        Assert(entity != null, $"Created entity '{code}' was not EntityMechanicaConstruction");
        entity!.Pos.SetPos(x, y, z);
        sapi.World.SpawnEntity(entity);
        return entity;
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

    private static void RunStowedBarrelTraitLockAssertions(
        ICoreServerAPI sapi,
        Entity boat,
        EntityBehaviorAttachable boatAttach,
        Block barrelBlock,
        Item plankItem,
        Item waterItem)
    {
        Item stickItem = RequireItem(sapi.World, "game:stick");
        Item ingotItem = RequireItem(sapi.World, "game:ingot-copper");

        var timedLockedRecipe = new BarrelRecipe
        {
            Code = "mechanica:smoketest-clothier-timed",
            SealHours = 24.0,
            RequiresTrait = "clothier",
            Ingredients = new[]
            {
                new BarrelRecipeIngredient { Type = EnumItemClass.Item, Code = plankItem.Code, Quantity = 1 },
                new BarrelRecipeIngredient { Type = EnumItemClass.Item, Code = waterItem.Code, Litres = 1f }
            },
            Output = new BarrelOutputStack { Type = EnumItemClass.Item, Code = stickItem.Code, StackSize = 1 }
        };
        var instantLockedRecipe = new BarrelRecipe
        {
            Code = "mechanica:smoketest-clothier-instant",
            SealHours = 0.0,
            RequiresTrait = "clothier",
            Ingredients = new[]
            {
                new BarrelRecipeIngredient { Type = EnumItemClass.Item, Code = ingotItem.Code, Quantity = 1 },
                new BarrelRecipeIngredient { Type = EnumItemClass.Item, Code = waterItem.Code, Litres = 1f }
            },
            Output = new BarrelOutputStack { Type = EnumItemClass.Item, Code = stickItem.Code, StackSize = 1 }
        };

        Assert(timedLockedRecipe.Resolve(sapi.World, "MechanicaSmokeTest timedLockedRecipe"),
            "Failed to resolve synthetic timed trait-locked barrel recipe");
        Assert(instantLockedRecipe.Resolve(sapi.World, "MechanicaSmokeTest instantLockedRecipe"),
            "Failed to resolve synthetic instant trait-locked barrel recipe");

        List<BarrelRecipe> barrelRecipes = sapi.GetBarrelRecipes();
        barrelRecipes.Insert(0, instantLockedRecipe);
        barrelRecipes.Insert(0, timedLockedRecipe);

        try
        {
            IServerPlayer commoner = CreateSmokeTestServerPlayer(sapi, "commoner", "smoketest-commoner");
            IServerPlayer tailor = CreateSmokeTestServerPlayer(sapi, "tailor", "smoketest-tailor");
            var barrelService = new StowedBarrelService(new CargoFixRuntime());

            // 1. Timed trait-locked recipe
            boatAttach.Inventory[10].Itemstack = new ItemStack(barrelBlock);
            var timedInit = StowedBarrelService.CreateAndLoadSession(sapi, boat.EntityId, 10, boatAttach.Inventory[10].Itemstack!);
            timedInit.Inventory[0].Itemstack = new ItemStack(plankItem, 1);
            timedInit.Inventory[1].Itemstack = new ItemStack(waterItem, 100);
            StowedBarrelService.SaveToStack(boatAttach.Inventory[10].Itemstack!, timedInit);
            boatAttach.Inventory[10].MarkDirty();

            var commonerTimed = StowedBarrelService.CreateAndLoadSession(sapi, boat.EntityId, 10, boatAttach.Inventory[10].Itemstack!, commoner);
            Assert(!commonerTimed.CanSeal && commonerTimed.CurrentRecipe == null,
                "Commoner without clothier trait must NOT match clothier-locked timed barrel recipe");
            Assert(!barrelService.TrySealBarrel(sapi, commoner, boat, 10, boatAttach.Inventory[10], boatAttach, null),
                "Commoner must NOT be allowed to seal clothier-locked stowed barrel recipe");
            Assert(!barrelService.TrySealBarrel(sapi, null, boat, 10, boatAttach.Inventory[10], boatAttach, null),
                "Null player must NOT be allowed to seal stowed barrel");

            var tailorTimed = StowedBarrelService.CreateAndLoadSession(sapi, boat.EntityId, 10, boatAttach.Inventory[10].Itemstack!, tailor);
            Assert(tailorTimed.CanSeal && tailorTimed.CurrentRecipe == timedLockedRecipe,
                "Tailor with clothier trait must match clothier-locked timed barrel recipe");
            Assert(barrelService.TrySealBarrel(sapi, tailor, boat, 10, boatAttach.Inventory[10], boatAttach, null),
                "Tailor with clothier trait must be able to seal clothier-locked stowed barrel recipe");
            Assert(boatAttach.Inventory[10].Itemstack!.Attributes.GetBool("sealed"),
                "Stowed barrel stack must be sealed after tailor seals trait-locked recipe");

            var sealedLoaded = StowedBarrelService.CreateAndLoadSession(sapi, boat.EntityId, 10, boatAttach.Inventory[10].Itemstack!);
            Assert(sealedLoaded.SealedRecipeCode == timedLockedRecipe.Code,
                $"Sealed stowed barrel must persist sealedRecipeCode '{timedLockedRecipe.Code}', got '{sealedLoaded.SealedRecipeCode}'");
            sealedLoaded.SealedSinceTotalHours = sapi.World.Calendar.TotalHours - 25.0;
            StowedBarrelService.SaveToStack(boatAttach.Inventory[10].Itemstack!, sealedLoaded);
            boatAttach.Inventory[10].MarkDirty();

            CargoFixBridge.TickVehicleBarrels(boat);

            Assert(!boatAttach.Inventory[10].Itemstack!.Attributes.GetBool("sealed"),
                "Completed trait-locked stowed barrel recipe must auto-unseal on tick");
            var timedResult = StowedBarrelService.CreateAndLoadSession(sapi, boat.EntityId, 10, boatAttach.Inventory[10].Itemstack!);
            Assert(timedResult.Inventory[0].Itemstack?.Collectible?.Code.ToString() == "game:stick",
                $"Expected timed trait-locked output game:stick, got {timedResult.Inventory[0].Itemstack?.Collectible?.Code}");

            // 2. Instant trait-locked recipe
            boatAttach.Inventory[10].Itemstack = new ItemStack(barrelBlock);
            var instantSession = StowedBarrelService.CreateAndLoadSession(sapi, boat.EntityId, 10, boatAttach.Inventory[10].Itemstack!);
            instantSession.Inventory[0].Itemstack = new ItemStack(ingotItem, 1);
            instantSession.Inventory[1].Itemstack = new ItemStack(waterItem, 100);
            StowedBarrelService.SaveToStack(boatAttach.Inventory[10].Itemstack!, instantSession);
            boatAttach.Inventory[10].MarkDirty();

            Assert(!StowedBarrelService.EvaluateRecipes(sapi, instantSession, allowCraft: true, forPlayer: null),
                "Null player must NOT craft instant stowed barrel recipe");
            Assert(!StowedBarrelService.EvaluateRecipes(sapi, instantSession, allowCraft: true, forPlayer: commoner),
                "Commoner without clothier trait must NOT craft instant trait-locked stowed barrel recipe");
            Assert(instantSession.Inventory[0].Itemstack?.Collectible?.Code.ToString() == "game:ingot-copper",
                "Unauthorized instant recipe evaluation must leave input intact");

            Assert(StowedBarrelService.EvaluateRecipes(sapi, instantSession, allowCraft: true, forPlayer: tailor),
                "Tailor with clothier trait must craft instant trait-locked stowed barrel recipe");
            Assert(instantSession.Inventory[0].Itemstack?.Collectible?.Code.ToString() == "game:stick",
                $"Expected instant trait-locked output game:stick, got {instantSession.Inventory[0].Itemstack?.Collectible?.Code}");
        }
        finally
        {
            barrelRecipes.Remove(timedLockedRecipe);
            barrelRecipes.Remove(instantLockedRecipe);
        }
    }

    private static IServerPlayer CreateSmokeTestServerPlayer(ICoreServerAPI sapi, string characterClass, string playerUid)
    {
        var entityPlayer = new EntityPlayer();
        entityPlayer.Api = sapi;
        entityPlayer.WatchedAttributes.SetString("characterClass", characterClass);

        Assembly vsLibAsm = sapi.World.GetType().Assembly;
        Type serverPlayerType = vsLibAsm.GetType("Vintagestory.Server.ServerPlayer")
            ?? throw new InvalidOperationException("Vintagestory.Server.ServerPlayer type not found");
        Type worldDataType = vsLibAsm.GetType("Vintagestory.Server.ServerWorldPlayerData")
            ?? throw new InvalidOperationException("Vintagestory.Server.ServerWorldPlayerData type not found");

        object worldData = RuntimeHelpers.GetUninitializedObject(worldDataType);
        const BindingFlags instFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        worldDataType.GetField("Entityplayer", instFlags)!.SetValue(worldData, entityPlayer);
        worldDataType.GetField("PlayerUID", instFlags)!.SetValue(worldData, playerUid);

        object serverPlayer = RuntimeHelpers.GetUninitializedObject(serverPlayerType);
        serverPlayerType.GetField("server", instFlags)!.SetValue(serverPlayer, sapi.World);
        serverPlayerType.GetField("worlddata", instFlags)!.SetValue(serverPlayer, worldData);

        return (IServerPlayer)serverPlayer;
    }
}
#endif
