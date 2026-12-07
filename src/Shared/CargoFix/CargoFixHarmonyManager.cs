using System;
using System.Collections.Generic;
using HarmonyLib;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

/// <summary>
/// Process-global reference-counted Harmony manager stored in AppDomain.CurrentDomain
/// using only BCL types so two compiled host assemblies coordinate safely across
/// client+server singleplayer sides and world reloads.
/// </summary>
internal static class CargoFixHarmonyManager
{
    private static object GetOrCreateSharedLock()
    {
        object? existing = AppDomain.CurrentDomain.GetData(CargoFixConstants.AppDomainHarmonyLockKey);
        if (existing != null) return existing;

        var created = new object();
        AppDomain.CurrentDomain.SetData(CargoFixConstants.AppDomainHarmonyLockKey, created);
        return AppDomain.CurrentDomain.GetData(CargoFixConstants.AppDomainHarmonyLockKey) ?? created;
    }

    public static bool Acquire(string harmonyId, int patchVersion, Action<Harmony> applyPatches)
    {
        lock (GetOrCreateSharedLock())
        {
            var state = AppDomain.CurrentDomain.GetData(CargoFixConstants.AppDomainHarmonyStateKey) as Dictionary<string, object>;
            if (state == null)
            {
                state = new Dictionary<string, object>
                {
                    ["harmonyId"] = harmonyId,
                    ["patchVersion"] = 0,
                    ["refCount"] = 0
                };
                AppDomain.CurrentDomain.SetData(CargoFixConstants.AppDomainHarmonyStateKey, state);
            }

            int refCount = state.TryGetValue("refCount", out object? rcObj) && rcObj is int rci ? rci : 0;
            int installedVer = state.TryGetValue("patchVersion", out object? pvObj) && pvObj is int pvi ? pvi : 0;
            string installedId = state.TryGetValue("harmonyId", out object? idObj) && idObj is string ids ? ids : harmonyId;

            if (refCount == 0 || installedVer < patchVersion)
            {
                if (installedVer > 0 && !string.IsNullOrEmpty(installedId))
                {
                    new Harmony(installedId).UnpatchAll(installedId);
                }

                var harmony = new Harmony(harmonyId);
                applyPatches(harmony);

                state["harmonyId"] = harmonyId;
                state["patchVersion"] = patchVersion;
            }

            state["refCount"] = refCount + 1;
            return true;
        }
    }

    public static void Release(string harmonyId)
    {
        lock (GetOrCreateSharedLock())
        {
            if (AppDomain.CurrentDomain.GetData(CargoFixConstants.AppDomainHarmonyStateKey) is not Dictionary<string, object> state)
            {
                return;
            }

            int refCount = state.TryGetValue("refCount", out object? rcObj) && rcObj is int rci ? rci : 0;
            int nextCount = Math.Max(0, refCount - 1);
            state["refCount"] = nextCount;

            if (nextCount == 0)
            {
                string installedId = state.TryGetValue("harmonyId", out object? idObj) && idObj is string ids ? ids : harmonyId;
                if (!string.IsNullOrEmpty(installedId))
                {
                    new Harmony(installedId).UnpatchAll(installedId);
                }
                AppDomain.CurrentDomain.SetData(CargoFixConstants.AppDomainHarmonyStateKey, null);
            }
        }
    }
}
