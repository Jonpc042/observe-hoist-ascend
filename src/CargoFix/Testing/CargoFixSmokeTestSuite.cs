#if DEBUG
using System;
using CargoFix.Runtime;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace CargoFix.Testing;

/// <summary>
/// Tier 2 headless server verification for standalone Cargo Fix (cargofix):
/// - Confirms pure vanilla fixes enabled, boatable barrels OFF by default
/// - Confirms game:barrel is NOT altered and boat-sailed Cargo Slots do NOT gain "barrel"
/// - Confirms lossless single &amp; bulk put/take on a crate stowed in a vanilla Sailboat
/// </summary>
public static class CargoFixSmokeTestSuite
{
    public static void Run(ICoreServerAPI sapi)
    {
        try
        {
            sapi.Logger.Notification("[CargoFix:SmokeTest] Loaded on VS {0}, modid={1}",
                GameVersion.ShortGameVersion,
                CargoFixConstants.StandaloneModId);

            RunAllAssertions(sapi);

            sapi.Logger.Notification("[CargoFix:SmokeTest] PASS");
        }
        catch (Exception ex)
        {
            sapi.Logger.Error("[CargoFix:SmokeTest] FAIL: {0}", ex);
        }
        finally
        {
            sapi.Server.ShutDown();
        }
    }

    private static void RunAllAssertions(ICoreServerAPI sapi)
    {
        Assert(CargoFixRuntime.TryGetActiveElection(sapi, out CargoFixElectionResult election),
            "CargoFix runtime must win election when loaded standalone");
        Assert(election.WinnerModId == CargoFixConstants.StandaloneModId,
            $"Expected winner 'cargofix', got '{election.WinnerModId}'");
        Assert(election.EnableStowedCrateControlFixes && election.EnableStowedOpenCrateContentsRender && election.EnableStowedContainerAnimations,
            "Objective stowed crate fixes, render, and container animations must be enabled by default");
        Assert(!election.EnableBoatableBarrels,
            "Opt-in EnableBoatableBarrels tweak MUST default to false in standalone Cargo Fix");
        Assert(!election.EnableRotatableStowedCargo,
            "Opt-in EnableRotatableStowedCargo tweak MUST default to false in standalone Cargo Fix");

        Block barrelBlock = sapi.World.GetBlock(new AssetLocation("game:barrel"));
        Assert(barrelBlock != null && barrelBlock.Id != 0, "game:barrel must exist");
        Assert(sapi.ClassRegistry.GetCollectibleBehaviorClass(CargoFixConstants.BoatableBarrelBehaviorName) != null,
            "BoatableBarrel collectible behavior class must be registered on ClassRegistry even when tweak is disabled");
        Assert(sapi.ClassRegistry.CreateCollectibleBehavior(barrelBlock!, CargoFixConstants.BoatableBarrelBehaviorName) != null,
            "ClassRegistry must be able to instantiate BoatableBarrel collectible behavior for multiplayer/config sync");
        for (int i = 0; i < barrelBlock!.CollectibleBehaviors.Length; i++)
        {
            Assert(barrelBlock.CollectibleBehaviors[i] is not CollectibleBehaviorBoatableBarrel,
                "game:barrel must NOT receive BoatableBarrel behavior when EnableBoatableBarrels is false");
        }

        BlockPos spawn = sapi.World.DefaultSpawnPosition.AsBlockPos;
        EntityProperties boatProps = sapi.World.GetEntityType(new AssetLocation("game:boat-sailed-oak"));
        Assert(boatProps != null, "Vanilla game:boat-sailed-oak entity type must exist");

        Entity? boat = sapi.World.ClassRegistry.CreateEntity(boatProps!);
        Assert(boat != null, "Failed to instantiate vanilla Sailboat");
        boat!.Pos.SetPos(spawn.X + 0.5, Math.Clamp(spawn.InternalY + 20, 40, sapi.WorldManager.MapSizeY - 20), spawn.Z + 0.5);
        sapi.World.SpawnEntity(boat);

        try
        {
            WearableSlotConfig[]? boatCfgs = AttachableSlotHelper.GetWearableSlotConfigs(boat);
            Assert(boatCfgs != null && boatCfgs.Length > 10, "Sailboat wearable slot configs must resolve");
            Assert(!boatCfgs![9].CanHold("barrel"),
                "Standalone Cargo Fix must NOT add 'barrel' category to Sailboat Cargo Slots when tweak is disabled");

            EntityBehaviorAttachable? att = boat.GetBehavior<EntityBehaviorAttachable>();
            Assert(att != null && att.Inventory.Count > 9, "Sailboat EntityBehaviorAttachable must expose Cargo Slots");

            Block crateBlock = sapi.World.GetBlock(new AssetLocation("game:crate"));
            Item carrotItem = sapi.World.GetItem(new AssetLocation("game:vegetable-carrot"));
            Assert(crateBlock != null && carrotItem != null, "Required vanilla crate and carrot must exist");

            var crateStack = new ItemStack(crateBlock);
            crateStack.Attributes.SetString("type", "wood-oak");
            crateStack.Attributes.SetString("lidState", "closed");
            att!.Inventory[9].Itemstack = crateStack;
            att.Inventory[9].MarkDirty();

            var sourceSlot = new DummySlot(new ItemStack(carrotItem, 12));
            var recvSlot = new DummySlot();

            Assert(StowedCrateService.TryTransferCrateItems(sapi, boat, 9, sourceSlot, null, put: true, bulk: false),
                "Single put into stowed crate on vanilla Sailboat failed");
            Assert(sourceSlot.StackSize == 11, $"Expected 11 carrots left, got {sourceSlot.StackSize}");

            Assert(StowedCrateService.TryTransferCrateItems(sapi, boat, 9, sourceSlot, null, put: true, bulk: true),
                "Bulk put into stowed crate on vanilla Sailboat failed");
            Assert(sourceSlot.Empty, "Expected empty source slot after bulk put");

            Assert(StowedCrateService.TryTransferCrateItems(sapi, boat, 9, null, null, put: false, bulk: false, fallbackReceiveSlot: recvSlot),
                "Single take from stowed crate on vanilla Sailboat failed");
            Assert(recvSlot.StackSize == 1, $"Expected 1 carrot received, got {recvSlot.StackSize}");

            Assert(StowedCrateService.TryTransferCrateItems(sapi, boat, 9, null, null, put: false, bulk: true, fallbackReceiveSlot: recvSlot),
                "Bulk take from stowed crate on vanilla Sailboat failed");
            Assert(recvSlot.StackSize == 12 && StowedCrateService.IsCrateStackEmpty(att.Inventory[9].Itemstack),
                $"Expected 12 carrots and empty stowed crate after bulk take, got {recvSlot.StackSize}");

            float boatSlotStepParentRotY = StowedCargoRotationService.ResolveStepParentRotationYDeg(att, 9);
            Assert(Math.Abs(boatSlotStepParentRotY - 180f) < 0.01f,
                $"Expected Sailboat slot 9 step-parent rotationY == 180, got {boatSlotStepParentRotY}");

            Assert(att.Inventory[9].Itemstack!.Attributes.HasAttribute("backpack"),
                "Expected opened/used stowed crate to have a lingering 'backpack' attribute before detach sanitization");
            Assert(StowedContainerDetachSanitizer.TryStripEmptyBackpack(att.Inventory[9].Itemstack, out ITreeAttribute? strippedBackpack)
                && strippedBackpack != null
                && !att.Inventory[9].Itemstack.Attributes.HasAttribute("backpack"),
                "StowedContainerDetachSanitizer must strip lingering empty 'backpack' attribute cleanly");

            CargoFixRuntime? runtime = CargoFixRuntime.GetActiveRuntime(sapi);
            Assert(runtime != null, "CargoFix active runtime must be registered on server");
            runtime!.Animations.OnServerViewerOpened(boat.EntityId, 5, "smoketest-player");
            runtime.Animations.OnServerViewerClosed(boat.EntityId, 5, "smoketest-player");
            runtime.Animations.OnServerViewerOpened(boat.EntityId, 5, "smoketest-player");
            runtime.Animations.OnServerPlayerDisconnect("smoketest-player");
            runtime.Animations.OnServerEntityDespawn(boat);
        }
        finally
        {
            boat.Die(EnumDespawnReason.Removed);
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException("CargoFix SmokeTest assertion failed: " + message);
        }
    }
}
#endif
