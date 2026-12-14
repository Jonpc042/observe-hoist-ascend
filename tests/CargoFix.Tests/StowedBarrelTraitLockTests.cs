using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using CargoFix.Runtime;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;
using Vintagestory.Server;

namespace CargoFix.Tests;

public class StowedBarrelTraitLockTests
{
    private static IPlayer CreateStubPlayer(EntityPlayer? entity = null)
    {
        var serverPlayer = (ServerPlayer)RuntimeHelpers.GetUninitializedObject(typeof(ServerPlayer));
        if (entity != null)
        {
            var worldData = (ServerWorldPlayerData)RuntimeHelpers.GetUninitializedObject(typeof(ServerWorldPlayerData));
            typeof(ServerWorldPlayerData)
                .GetField("Entityplayer", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
                .SetValue(worldData, entity);
            typeof(ServerPlayer)
                .GetField("worlddata", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!
                .SetValue(serverPlayer, worldData);
        }

        return serverPlayer;
    }

    private static StowedBarrelService.StowedBarrelSession CreateSessionWithItems(
        ItemStack? solidStack = null,
        ItemStack? liquidStack = null,
        bool isSealed = false,
        string? sealedRecipeCode = null)
    {
        var session = new StowedBarrelService.StowedBarrelSession(entityId: 42, slotIndex: 9, api: null!, capacityLitres: 50)
        {
            Sealed = isSealed,
            SealedRecipeCode = sealedRecipeCode
        };

        session.IgnoreSlotChange = true;
        try
        {
            session.Inventory[0].Itemstack = solidStack;
            session.Inventory[1].Itemstack = liquidStack;
        }
        finally
        {
            session.IgnoreSlotChange = false;
        }

        return session;
    }

    private static BarrelRecipe MakeRecipe(string code, double sealHours, string? requiresTrait)
    {
        return new BarrelRecipe
        {
            Code = code,
            SealHours = sealHours,
            RequiresTrait = requiresTrait,
            Ingredients = Array.Empty<BarrelRecipeIngredient>(),
            Output = new BarrelOutputStack()
        };
    }

    [Fact]
    public void EvaluateRecipeList_TraitLockedTimedRecipe_BlocksUnauthorizedAndAllowsAuthorizedPlayer()
    {
        BarrelRecipe lockedRecipe = MakeRecipe("test:clothier-dye", sealHours: 24.0, requiresTrait: "clothier");
        var recipes = new List<BarrelRecipe> { lockedRecipe };

        IPlayer unauthorized = CreateStubPlayer();
        IPlayer authorized = CreateStubPlayer();

        StowedBarrelService.StowedBarrelSession session = CreateSessionWithItems();

        StowedBarrelService.EvaluateRecipeList(
            api: null,
            recipes,
            session,
            allowCraft: false,
            forPlayer: unauthorized,
            recipeMatcher: (recipe, _, player) => (ReferenceEquals(player, authorized), 4));

        Assert.Null(session.CurrentRecipe);
        Assert.False(session.CanSeal);
        Assert.Equal(0, session.CurrentOutSize);

        StowedBarrelService.EvaluateRecipeList(
            api: null,
            recipes,
            session,
            allowCraft: false,
            forPlayer: authorized,
            recipeMatcher: (recipe, _, player) => (ReferenceEquals(player, authorized), 4));

        Assert.Same(lockedRecipe, session.CurrentRecipe);
        Assert.True(session.CanSeal);
        Assert.Equal(4, session.CurrentOutSize);
    }

    [Fact]
    public void EvaluateRecipeList_UnsealedWithNullPlayer_BlocksTraitLockedAndInstantRecipes()
    {
        BarrelRecipe lockedTimed = MakeRecipe("test:locked-timed", sealHours: 12.0, requiresTrait: "clothier");
        BarrelRecipe unlockedInstant = MakeRecipe("test:unlocked-instant", sealHours: 0.0, requiresTrait: null);
        BarrelRecipe unlockedTimed = MakeRecipe("test:unlocked-timed", sealHours: 8.0, requiresTrait: null);

        StowedBarrelService.StowedBarrelSession session = CreateSessionWithItems();

        // Unsealed with null player must ignore trait-locked timed and all instant recipes
        StowedBarrelService.EvaluateRecipeList(
            api: null,
            new List<BarrelRecipe> { lockedTimed, unlockedInstant },
            session,
            allowCraft: true,
            forPlayer: null,
            recipeMatcher: (_, _, _) => (true, 2));

        Assert.Null(session.CurrentRecipe);
        Assert.False(session.CanSeal);

        // Unlocked timed recipe is still visible/matchable without player
        StowedBarrelService.EvaluateRecipeList(
            api: null,
            new List<BarrelRecipe> { lockedTimed, unlockedInstant, unlockedTimed },
            session,
            allowCraft: false,
            forPlayer: null,
            recipeMatcher: (_, _, _) => (true, 3));

        Assert.Same(unlockedTimed, session.CurrentRecipe);
        Assert.True(session.CanSeal);
        Assert.Equal(3, session.CurrentOutSize);
    }

    [Fact]
    public void EvaluateRecipeList_AlreadySealedWithNullPlayer_MatchesSealedTraitLockedRecipeForTicksAndHud()
    {
        BarrelRecipe lockedTimed = MakeRecipe("test:locked-timed", sealHours: 24.0, requiresTrait: "clothier");
        StowedBarrelService.StowedBarrelSession session = CreateSessionWithItems(isSealed: true, sealedRecipeCode: "test:locked-timed");

        StowedBarrelService.EvaluateRecipeList(
            api: null,
            new List<BarrelRecipe> { lockedTimed },
            session,
            allowCraft: false,
            forPlayer: null,
            recipeMatcher: (_, _, _) => (true, 5));

        Assert.Same(lockedTimed, session.CurrentRecipe);
        Assert.Equal(5, session.CurrentOutSize);
    }

    [Fact]
    public void EvaluateRecipeList_SealedOverlappingIngredients_PrefersSealedRecipeCodeOverEarlierLockedRecipe()
    {
        BarrelRecipe earlierLocked = MakeRecipe("mod:locked", sealHours: 24.0, requiresTrait: "alchemist");
        BarrelRecipe laterOpen = MakeRecipe("mod:open", sealHours: 24.0, requiresTrait: null);
        var recipes = new List<BarrelRecipe> { earlierLocked, laterOpen };

        StowedBarrelService.StowedBarrelSession session = CreateSessionWithItems(
            isSealed: true,
            sealedRecipeCode: "mod:open");

        StowedBarrelService.EvaluateRecipeList(
            api: null,
            recipes,
            session,
            allowCraft: false,
            forPlayer: null,
            recipeMatcher: (_, _, _) => (true, 1));

        Assert.Same(laterOpen, session.CurrentRecipe);
        Assert.Equal(1, session.CurrentOutSize);
    }

    [Fact]
    public void SaveToStackAndLoadFromStack_RoundTripsSealedRecipeCodeAndClearsWhenUnsealed()
    {
        var barrelBlock = new BlockBarrel { BlockId = 99, Code = new AssetLocation("game:barrel") };
        var barrelStack = new ItemStack(barrelBlock);

        StowedBarrelService.StowedBarrelSession session = CreateSessionWithItems(
            isSealed: true,
            sealedRecipeCode: "mod:special-leather");
        session.SealedSinceTotalHours = 123.5;

        StowedBarrelService.SaveToStack(barrelStack, session);

        StowedBarrelService.StowedBarrelSession loadedSealed = StowedBarrelService.CreateAndLoadSession(
            api: null!,
            entityId: 10,
            slotIndex: 0,
            barrelStack);

        Assert.True(loadedSealed.Sealed);
        Assert.Equal(123.5, loadedSealed.SealedSinceTotalHours);
        Assert.Equal("mod:special-leather", loadedSealed.SealedRecipeCode);

        loadedSealed.Sealed = false;
        loadedSealed.SealedRecipeCode = null;
        StowedBarrelService.SaveToStack(barrelStack, loadedSealed);

        StowedBarrelService.StowedBarrelSession loadedUnsealed = StowedBarrelService.CreateAndLoadSession(
            api: null!,
            entityId: 10,
            slotIndex: 0,
            barrelStack);

        Assert.False(loadedUnsealed.Sealed);
        Assert.Null(loadedUnsealed.SealedRecipeCode);
    }
}
