using System.Collections.Generic;
using CargoFix.Runtime;

namespace CargoFix.Tests;

public class CargoFixElectionTests
{
    [Fact]
    public void StandaloneDefaultConfig_EnablesBugfixesAndDisablesTweaks()
    {
        CargoFixConfig standalone = CargoFixConfig.CreateStandaloneDefault();
        Assert.True(standalone.EnableStowedCrateControlFixes);
        Assert.True(standalone.EnableStowedOpenCrateContentsRender);
        Assert.False(standalone.EnableBoatableBarrels);

        CargoFixConfig mechanica = CargoFixConfig.CreateMechanicaDefault();
        Assert.True(mechanica.EnableStowedCrateControlFixes);
        Assert.True(mechanica.EnableStowedOpenCrateContentsRender);
        Assert.True(mechanica.EnableBoatableBarrels);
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
        var original = new CargoFixCandidate("cargofix", 4, 2, true, false, true);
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
}
