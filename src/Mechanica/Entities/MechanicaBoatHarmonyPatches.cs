using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Mechanica.Cargo;
using Mechanica.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Mechanica.Entities;

/// <summary>
/// Process-global ref-counted Harmony patch on EntityBoat.OnInteract enforcing
/// Sailboat Davit &lt;-&gt; Sail furling mutual exclusion:
/// 1. Blocks unfurling the sail (LowerMastAP) while any installed Davit is extended or carrying Cargo.
/// 2. Blocks mounting the Davit winch seat while the sail is unfurled (sailPosition &gt; 0).
/// </summary>
internal static class MechanicaBoatHarmonyPatches
{
    private const string HarmonyId = "oha.mechanica.boat";
    private const string LockKey = "oha.mechanica.boatHarmonyLock";
    private const string CountKey = "oha.mechanica.boatHarmonyCount";
    private const string ActiveCacheKey = "oha.mechanica.boatHarmonyActive";

    private static object GetLock()
    {
        object? existing = AppDomain.CurrentDomain.GetData(LockKey);
        if (existing != null) return existing;
        var created = new object();
        AppDomain.CurrentDomain.SetData(LockKey, created);
        return AppDomain.CurrentDomain.GetData(LockKey) ?? created;
    }

    public static void Acquire(ICoreAPI api)
    {
        api.ObjectCache[ActiveCacheKey] = true;

        lock (GetLock())
        {
            int count = AppDomain.CurrentDomain.GetData(CountKey) is int c ? c : 0;
            if (count == 0)
            {
                var harmony = new Harmony(HarmonyId);
                MethodInfo? boatInteract = AccessTools.Method(
                    typeof(EntityBoat),
                    nameof(EntityBoat.OnInteract),
                    new[] { typeof(EntityAgent), typeof(ItemSlot), typeof(Vec3d), typeof(EnumInteractMode) });

                if (boatInteract != null)
                {
                    MethodInfo? prefix = AccessTools.Method(typeof(MechanicaBoatHarmonyPatches), nameof(BoatOnInteractPrefix));
                    harmony.Patch(boatInteract, prefix: new HarmonyMethod(prefix));
                }
                else
                {
                    api.Logger.Warning("[Mechanica] Could not locate EntityBoat.OnInteract for sail-lock Harmony patch.");
                }
            }

            AppDomain.CurrentDomain.SetData(CountKey, count + 1);
        }
    }

    public static void Release(ICoreAPI? api)
    {
        api?.ObjectCache.Remove(ActiveCacheKey);

        lock (GetLock())
        {
            int count = AppDomain.CurrentDomain.GetData(CountKey) is int c ? c : 0;
            int next = Math.Max(0, count - 1);
            AppDomain.CurrentDomain.SetData(CountKey, next);

            if (next == 0)
            {
                new Harmony(HarmonyId).UnpatchAll(HarmonyId);
                AppDomain.CurrentDomain.SetData(CountKey, null);
            }
        }
    }

    private static bool BoatOnInteractPrefix(
        EntityBoat __instance,
        EntityAgent byEntity,
        ItemSlot itemslot,
        Vec3d hitPosition,
        EnumInteractMode mode)
    {
        if (__instance?.World?.Api == null || mode != EnumInteractMode.Interact) return true;
        if (!__instance.World.Api.ObjectCache.ContainsKey(ActiveCacheKey)) return true;

        EntityBehaviorSailboatDavit? davitBh = __instance.GetBehavior<EntityBehaviorSailboatDavit>();
        if (davitBh == null || davitBh.Hosts.Count == 0) return true;

        EntityPlayer? ep = byEntity as EntityPlayer;
        EntitySelection? sel = ep?.EntitySelection;
        if (sel == null || (sel.SelectionBoxIndex <= 0 && sel.HitPosition == null && hitPosition != null))
        {
            sel = new EntitySelection
            {
                Entity = __instance,
                SelectionBoxIndex = sel?.SelectionBoxIndex ?? 0,
                HitPosition = hitPosition
            };
        }

        int selBoxIdx = sel.SelectionBoxIndex;
        Vec3d? resolvedHit = sel.HitPosition ?? hitPosition;

        string? apCode = ResolveSelectionAttachmentPointCode(__instance, selBoxIdx, resolvedHit);

        // 1. Prevent unfurling the sail via LowerMastAP cleat while any Davit is extended or loaded.
        if (apCode == "LowerMastAP"
            && EntityBehaviorSailboatDavit.IsSailFurled(__instance)
            && davitBh.IsAnyDavitExtended())
        {
            EmitBoatError(__instance, ep?.Player, "davit-retract-to-sail", ModConstants.ModId + ":davit-error-retract-to-sail");
            return false;
        }

        // 2. Prevent mounting a Stage-2 Davit winch seat while the sail is unfurled (unless Ctrl-sawing).
        EntityControls? controls = byEntity?.MountedOn?.Controls ?? byEntity?.Controls;
        if (controls?.CtrlKey != true
            && !EntityBehaviorSailboatDavit.IsSailFurled(__instance)
            && EntityBehaviorSailboatDavit.TryResolveDavitSlot(__instance, sel, out _, out Items.ItemSailboatDavit? davitItem, out _)
            && davitItem != null
            && davitItem.Stage >= 2)
        {
            EmitBoatError(__instance, ep?.Player, "davit-furl-sail", ModConstants.ModId + ":davit-error-furl-sail");
            return false;
        }

        return true;
    }

    private static string? ResolveSelectionAttachmentPointCode(EntityBoat boat, int selectionBoxIndex, Vec3d? hitPosition)
    {
        EntityBehaviorSelectionBoxes? selBoxes = boat.GetBehavior<EntityBehaviorSelectionBoxes>();
        if (selBoxes?.selectionBoxes != null && selectionBoxIndex > 0)
        {
            int idx = selectionBoxIndex - 1;
            if (idx >= 0 && idx < selBoxes.selectionBoxes.Length)
            {
                return selBoxes.selectionBoxes[idx]?.AttachPoint?.Code;
            }
        }

        // VS 1.22.7 ServerSystemInventory leaves SelectionBoxIndex == 0; check HitPosition against LowerMastAP.
        if (hitPosition != null && CarrierSlotService.TryGetSlotWorldPosition(boat, "LowerMastAP", out Vec3d mastCenter, out Vec3d mastBase))
        {
            Vec3d hitWorld = boat.Pos.XYZ.AddCopy(hitPosition);
            if (EntityBehaviorSailboatDavit.IsHitNearSlotBox(hitWorld, mastCenter, mastBase))
            {
                return "LowerMastAP";
            }
        }

        return null;
    }

    private static void EmitBoatError(EntityBoat boat, IPlayer? player, string errCode, string langKey)
    {
        string msg = Lang.Get(langKey);
        if (boat.World?.Api is ICoreClientAPI capi && player == capi.World?.Player)
        {
            capi.TriggerIngameError(boat, errCode, msg);
        }
        else if (player is IServerPlayer splr)
        {
            splr.SendIngameError(errCode, msg);
        }
    }
}
