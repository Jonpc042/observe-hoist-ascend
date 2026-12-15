using System.Collections.Generic;
using CargoFix.Runtime;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace CargoFix.Tests;

public class CargoFixElectionTests
{
    [Fact]
    public void StandaloneDefaultConfig_EnablesBugfixesAndDisablesTweaks()
    {
        CargoFixConfig standalone = CargoFixConfig.CreateStandaloneDefault();
        Assert.True(standalone.EnableStowedCrateControlFixes);
        Assert.True(standalone.EnableStowedOpenCrateContentsRender);
        Assert.True(standalone.EnableStowedContainerInfoText);
        Assert.True(standalone.EnableStowedContainerAnimations);
        Assert.False(standalone.EnableBoatableBarrels);
        Assert.False(standalone.EnableRotatableStowedCargo);

        CargoFixConfig mechanica = CargoFixConfig.CreateMechanicaDefault();
        Assert.True(mechanica.EnableStowedCrateControlFixes);
        Assert.True(mechanica.EnableStowedOpenCrateContentsRender);
        Assert.True(mechanica.EnableStowedContainerInfoText);
        Assert.True(mechanica.EnableStowedContainerAnimations);
        Assert.True(mechanica.EnableBoatableBarrels);
        Assert.True(mechanica.EnableRotatableStowedCargo);
    }

    [Fact]
    public void ElectWinner_TieFavorsStandaloneAndMergesTweaksViaLogicalOr()
    {
        var candidates = new[]
        {
            new CargoFixCandidate("mechanica", 1, 1, true, true, true),
            new CargoFixCandidate("cargofix", 1, 1, true, true, false)
        };

        CargoFixElectionResult result = CargoFixElection.ElectWinner(candidates);
        Assert.Equal("cargofix", result.WinnerModId);
        Assert.Equal(1, result.WinningPatchVersion);
        Assert.True(result.EnableStowedCrateControlFixes);
        Assert.True(result.EnableStowedOpenCrateContentsRender);
        Assert.True(result.EnableBoatableBarrels);
    }

    [Fact]
    public void ElectWinner_HandlesVersionSkewInBothDirections()
    {
        // Newer standalone + older Mechanica -> standalone wins, boatable barrels still enabled
        CargoFixElectionResult newerStandalone = CargoFixElection.ElectWinner(new[]
        {
            new CargoFixCandidate("mechanica", 1, 1, true, true, true),
            new CargoFixCandidate("cargofix", 3, 2, true, true, false)
        });
        Assert.Equal("cargofix", newerStandalone.WinnerModId);
        Assert.Equal(3, newerStandalone.WinningPatchVersion);
        Assert.True(newerStandalone.EnableBoatableBarrels);

        // Older standalone + newer Mechanica -> Mechanica wins, boatable barrels enabled
        CargoFixElectionResult newerMechanica = CargoFixElection.ElectWinner(new[]
        {
            new CargoFixCandidate("cargofix", 1, 1, true, true, false),
            new CargoFixCandidate("mechanica", 2, 1, true, true, true)
        });
        Assert.Equal("mechanica", newerMechanica.WinnerModId);
        Assert.Equal(2, newerMechanica.WinningPatchVersion);
        Assert.True(newerMechanica.EnableBoatableBarrels);
    }

    [Fact]
    public void BclCandidateRoundTrip_PreservesAllFieldsWithoutCustomTypes()
    {
        var original = new CargoFixCandidate("cargofix", 5, 2, true, false, true, true, false, true);
        Dictionary<string, object> bcl = CargoFixElection.ToBclDictionary(original);
        CargoFixCandidate decoded = CargoFixElection.FromBclDictionary(bcl);
        Assert.Equal(original, decoded);
    }

    [Fact]
    public void FormatSealedDurationLine_UsesHoursBelow24AndDaysAbove()
    {
        string hoursLine = StowedBarrelService.FormatSealedDurationLine(
            5.0,
            24.0,
            24f,
            (fmt, args) => string.Format(fmt, args));
        Assert.Contains("5 hours", hoursLine);
        Assert.Contains("24 hours", hoursLine);

        string daysLine = StowedBarrelService.FormatSealedDurationLine(
            48.0,
            72.0,
            24f,
            (fmt, args) => string.Format(fmt, args));
        Assert.Contains("2 days", daysLine);
        Assert.Contains("3 days", daysLine);
    }

    [Fact]
    public void ApplyServerSync_AdoptsServerGameplayFlagsWhilePreservingClientRenderPreference()
    {
        var local = new CargoFixElectionResult("cargofix", 1, 1,
            EnableStowedCrateControlFixes: true,
            EnableStowedOpenCrateContentsRender: false,
            EnableBoatableBarrels: false,
            EnableStowedContainerInfoText: true,
            EnableStowedContainerAnimations: false,
            EnableRotatableStowedCargo: false);

        CargoFixElectionResult synced = CargoFixElection.ApplyServerSync(
            local,
            serverCrateFixes: false,
            serverBoatableBarrels: true,
            serverRotatableCargo: true);

        Assert.False(synced.EnableStowedCrateControlFixes);
        Assert.False(synced.EnableStowedOpenCrateContentsRender);
        Assert.True(synced.EnableBoatableBarrels);
        Assert.True(synced.EnableStowedContainerInfoText);
        Assert.False(synced.EnableStowedContainerAnimations);
        Assert.True(synced.EnableRotatableStowedCargo);
    }

    [Fact]
    public void StowedContainerInfoService_SummarizesCrateStack()
    {
        var crateStack = new ItemStack();
        StowedContainerInfoService.SummarizeCrateStack(null, crateStack, out int emptyCount, out string? emptyName);
        Assert.Equal(0, emptyCount);
        Assert.Null(emptyName);

        ITreeAttribute slots = crateStack.Attributes.GetOrAddTreeAttribute("backpack").GetOrAddTreeAttribute("slots");
        var plankBlock = new Block { BlockId = 1, Code = new AssetLocation("game:plank-oak") };
        slots["slot-0"] = new ItemstackAttribute(new ItemStack(plankBlock, 16));
        slots["slot-1"] = new ItemstackAttribute(null);
        slots["slot-2"] = new ItemstackAttribute(new ItemStack(plankBlock, 8));

        StowedContainerInfoService.SummarizeCrateStack(null, crateStack, out int totalCount, out _);
        Assert.Equal(24, totalCount);
    }

    [Fact]
    public void StowedContainerInfoService_ResolvesInheritedOpenCloseSounds()
    {
        var typedAttrs = new JsonObject(JObject.Parse("""
            {
              "defaultType": "normal-generic",
              "typedOpenSound": {
                "normal-generic": "game:sounds/block/chestopen",
                "trunk-oak": "game:sounds/block/largechestopen"
              },
              "typedCloseSound": {
                "normal-generic": "game:sounds/block/chestclose",
                "trunk-oak": "game:sounds/block/largechestclose"
              }
            }
            """));
        var chestBlock = new BlockGenericTypedContainer
        {
            BlockId = 2,
            Code = new AssetLocation("game:chest-east"),
            Attributes = typedAttrs
        };

        var defaultChest = new ItemStack(chestBlock);
        Assert.True(StowedContainerInfoService.TryResolveOpenCloseSounds(defaultChest, out AssetLocation? openSound, out AssetLocation? closeSound));
        Assert.Equal("game:sounds/block/chestopen", openSound?.ToString());
        Assert.Equal("game:sounds/block/chestclose", closeSound?.ToString());

        var customChest = new ItemStack(chestBlock);
        customChest.Attributes.SetString("type", "trunk-oak");
        Assert.True(StowedContainerInfoService.TryResolveOpenCloseSounds(customChest, out openSound, out closeSound));
        Assert.Equal("game:sounds/block/largechestopen", openSound?.ToString());
        Assert.Equal("game:sounds/block/largechestclose", closeSound?.ToString());

        var directAttrs = new JsonObject(JObject.Parse("""
            {
              "openSound": "sounds/block/vesselopen",
              "closeSound": "sounds/block/vesselclose"
            }
            """));
        var vesselBlock = new Block
        {
            BlockId = 3,
            Code = new AssetLocation("game:storagevessel-ash"),
            Attributes = directAttrs
        };
        Assert.True(StowedContainerInfoService.TryResolveOpenCloseSounds(new ItemStack(vesselBlock), out openSound, out closeSound));
        Assert.Equal("game:sounds/block/vesselopen", openSound?.ToString());
        Assert.Equal("game:sounds/block/vesselclose", closeSound?.ToString());

        var fallbackChestBlock = new BlockGenericTypedContainer
        {
            BlockId = 4,
            Code = new AssetLocation("game:chest-north"),
            Attributes = new JsonObject(new JObject())
        };
        Assert.True(StowedContainerInfoService.TryResolveOpenCloseSounds(new ItemStack(fallbackChestBlock), out openSound, out closeSound));
        Assert.Equal("game:sounds/block/chestopen", openSound?.ToString());
        Assert.Equal("game:sounds/block/chestclose", closeSound?.ToString());
    }

    [Fact]
    public void StowedContainerInfoService_ResolvesGroundGuiAttributes()
    {
        var typedAttrs = new JsonObject(JObject.Parse("""
            {
              "defaultType": "normal-generic",
              "dialogTitleLangCode": {
                "normal-generic": "chestcontents",
                "trunk-oak": "chestcontents"
              },
              "quantityColumns": {
                "trunk-oak": 6
              }
            }
            """));
        var chestBlock = new BlockGenericTypedContainer
        {
            BlockId = 5,
            Code = new AssetLocation("game:chest-east"),
            Attributes = typedAttrs
        };

        Assert.True(StowedContainerInfoService.TryResolveGroundGuiAttributes(new ItemStack(chestBlock), out string? titleCode, out int cols));
        Assert.Equal("chestcontents", titleCode);
        Assert.Equal(4, cols);

        var trunkStack = new ItemStack(chestBlock);
        trunkStack.Attributes.SetString("type", "trunk-oak");
        Assert.True(StowedContainerInfoService.TryResolveGroundGuiAttributes(trunkStack, out titleCode, out cols));
        Assert.Equal("chestcontents", titleCode);
        Assert.Equal(6, cols);

        var scalarAttrs = new JsonObject(JObject.Parse("""
            {
              "dialogTitleLangCode": "vesselcontents",
              "quantityColumns": 5
            }
            """));
        var scalarBlock = new Block
        {
            BlockId = 6,
            Code = new AssetLocation("game:storagevessel-ash"),
            Attributes = scalarAttrs
        };
        Assert.True(StowedContainerInfoService.TryResolveGroundGuiAttributes(new ItemStack(scalarBlock), out titleCode, out cols));
        Assert.Equal("vesselcontents", titleCode);
        Assert.Equal(5, cols);

        var fallbackTypedBlock = new BlockGenericTypedContainer
        {
            BlockId = 7,
            Code = new AssetLocation("game:reedchest-normal"),
            Attributes = new JsonObject(new JObject())
        };
        Assert.True(StowedContainerInfoService.TryResolveGroundGuiAttributes(new ItemStack(fallbackTypedBlock), out titleCode, out cols));
        Assert.Null(titleCode);
        Assert.Equal(4, cols);
    }

    [Fact]
    public void FilterOutDetachInteractions_StripsOnlyDetachPrompt()
    {
        var openWi = new WorldInteraction { ActionLangCode = "blockhelp-open", MouseButton = EnumMouseButton.Right };
        var detachWi = new WorldInteraction { ActionLangCode = "attachableentity-detach", HotKeyCode = "ctrl", MouseButton = EnumMouseButton.Right };
        var customWi = new WorldInteraction { ActionLangCode = "mechanica:entityhelp-handcart-disassemble", HotKeyCode = "sneak", MouseButton = EnumMouseButton.Right };

        WorldInteraction[] filtered = StowedCrateService.FilterOutDetachInteractions(new[] { openWi, detachWi, customWi });
        Assert.Equal(2, filtered.Length);
        Assert.Equal("blockhelp-open", filtered[0].ActionLangCode);
        Assert.Equal("mechanica:entityhelp-handcart-disassemble", filtered[1].ActionLangCode);

        WorldInteraction[] onlyDetach = StowedCrateService.FilterOutDetachInteractions(new[] { detachWi });
        Assert.Empty(onlyDetach);

        WorldInteraction[] empty = StowedCrateService.FilterOutDetachInteractions(null);
        Assert.Empty(empty);
    }
}
