using System;
using System.Collections.Generic;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

internal readonly record struct CargoFixCandidate(
    string ModId,
    int PatchVersion,
    int ProtocolVersion,
    bool EnableStowedCrateControlFixes,
    bool EnableStowedOpenCrateContentsRender,
    bool EnableBoatableBarrels);

internal readonly record struct CargoFixElectionResult(
    string WinnerModId,
    int WinningPatchVersion,
    int WinningProtocolVersion,
    bool EnableStowedCrateControlFixes,
    bool EnableStowedOpenCrateContentsRender,
    bool EnableBoatableBarrels);

/// <summary>
/// Pure deterministic election across loaded hosts compiling the shared CargoFix source.
/// Highest PatchVersion wins (tie-breaker: standalone "cargofix"); effective tweaks merge via logical OR.
/// </summary>
internal static class CargoFixElection
{
    public static CargoFixElectionResult ElectWinner(IReadOnlyList<CargoFixCandidate> candidates)
    {
        if (candidates == null || candidates.Count == 0)
        {
            throw new ArgumentException("At least one CargoFix candidate is required.", nameof(candidates));
        }

        CargoFixCandidate winner = candidates[0];
        bool crateFixes = false;
        bool crateRender = false;
        bool boatableBarrels = false;

        for (int i = 0; i < candidates.Count; i++)
        {
            CargoFixCandidate c = candidates[i];
            crateFixes |= c.EnableStowedCrateControlFixes;
            crateRender |= c.EnableStowedOpenCrateContentsRender;
            boatableBarrels |= c.EnableBoatableBarrels;

            if (IsBetterCandidate(c, winner))
            {
                winner = c;
            }
        }

        return new CargoFixElectionResult(
            winner.ModId,
            winner.PatchVersion,
            winner.ProtocolVersion,
            crateFixes,
            crateRender,
            boatableBarrels);
    }

    private static bool IsBetterCandidate(CargoFixCandidate cand, CargoFixCandidate current)
    {
        if (cand.PatchVersion != current.PatchVersion)
        {
            return cand.PatchVersion > current.PatchVersion;
        }

        bool candStandalone = string.Equals(cand.ModId, CargoFixConstants.StandaloneModId, StringComparison.OrdinalIgnoreCase);
        bool curStandalone = string.Equals(current.ModId, CargoFixConstants.StandaloneModId, StringComparison.OrdinalIgnoreCase);
        if (candStandalone != curStandalone)
        {
            return candStandalone;
        }

        return string.Compare(cand.ModId, current.ModId, StringComparison.OrdinalIgnoreCase) < 0;
    }

    public static Dictionary<string, object> ToBclDictionary(CargoFixCandidate candidate)
    {
        return new Dictionary<string, object>
        {
            ["modId"] = candidate.ModId,
            ["patchVersion"] = candidate.PatchVersion,
            ["protocolVersion"] = candidate.ProtocolVersion,
            ["enableStowedCrateControlFixes"] = candidate.EnableStowedCrateControlFixes,
            ["enableStowedOpenCrateContentsRender"] = candidate.EnableStowedOpenCrateContentsRender,
            ["enableBoatableBarrels"] = candidate.EnableBoatableBarrels
        };
    }

    public static CargoFixCandidate FromBclDictionary(Dictionary<string, object> dict)
    {
        string modId = dict.TryGetValue("modId", out object? m) && m is string ms ? ms : string.Empty;
        int patchVer = dict.TryGetValue("patchVersion", out object? pv) && pv is int pvi ? pvi : 0;
        int protoVer = dict.TryGetValue("protocolVersion", out object? pr) && pr is int pri ? pri : 1;
        bool crateFixes = dict.TryGetValue("enableStowedCrateControlFixes", out object? cf) && cf is bool cfb && cfb;
        bool crateRender = dict.TryGetValue("enableStowedOpenCrateContentsRender", out object? cr) && cr is bool crb && crb;
        bool barrels = dict.TryGetValue("enableBoatableBarrels", out object? bb) && bb is bool bbb && bbb;

        return new CargoFixCandidate(modId, patchVer, protoVer, crateFixes, crateRender, barrels);
    }
}
