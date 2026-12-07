using System;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

/// <summary>
/// Harmony patches for vanilla stowed-container bugs that cannot be intercepted via standard VS events:
/// 1. CollectibleBehaviorBoatableCrate.OnInteract: fixes the vanilla Sprint-key collision bug when Ctrl is Sprint
///    and prevents non-empty crate Ctrl+RMB from falling through or dropping into food eating.
/// 2. AttachableInteractionHelp.GetOrCreateInteractionHelp: surfaces accurate Crate/Barrel WorldInteraction help
///    on any EntityBehaviorAttachable Carrier (such as vanilla Sailboats).
/// </summary>
internal static class CargoFixHarmonyPatches
{
    public static void Apply(Harmony harmony, ILogger logger)
    {
        MethodInfo? crateInteract = AccessTools.Method(
            typeof(CollectibleBehaviorBoatableCrate),
            nameof(CollectibleBehaviorBoatableCrate.OnInteract),
            new[]
            {
                typeof(ItemSlot),
                typeof(int),
                typeof(Entity),
                typeof(EntityAgent),
                typeof(Vec3d),
                typeof(EnumInteractMode),
                typeof(EnumHandling).MakeByRefType(),
                typeof(Action)
            });

        if (crateInteract != null)
        {
            MethodInfo? prefix = AccessTools.Method(typeof(CargoFixHarmonyPatches), nameof(BoatableCrateOnInteractPrefix));
            harmony.Patch(crateInteract, prefix: new HarmonyMethod(prefix));
        }
        else
        {
            logger.Warning("[CargoFix] Could not locate CollectibleBehaviorBoatableCrate.OnInteract for Harmony patching.");
        }

        MethodInfo? helpMethod = AccessTools.Method(
            typeof(AttachableInteractionHelp),
            nameof(AttachableInteractionHelp.GetOrCreateInteractionHelp),
            new[]
            {
                typeof(ICoreAPI),
                typeof(EntityBehaviorAttachable),
                typeof(WearableSlotConfig[]),
                typeof(int),
                typeof(ItemSlot)
            });

        if (helpMethod != null)
        {
            MethodInfo? postfix = AccessTools.Method(typeof(CargoFixHarmonyPatches), nameof(AttachableInteractionHelpPostfix));
            harmony.Patch(helpMethod, postfix: new HarmonyMethod(postfix));
        }
        else
        {
            logger.Warning("[CargoFix] Could not locate AttachableInteractionHelp.GetOrCreateInteractionHelp for Harmony patching.");
        }
    }

    private static bool BoatableCrateOnInteractPrefix(
        ItemSlot bagSlot,
        int slotIndex,
        Entity onEntity,
        EntityAgent byEntity,
        Vec3d hitPosition,
        EnumInteractMode mode,
        ref EnumHandling handled,
        Action onRequireSave)
    {
        ICoreAPI? api = onEntity?.World?.Api;
        if (api == null || !CargoFixRuntime.TryGetActiveElection(api, out CargoFixElectionResult election))
        {
            return true;
        }

        if (!election.EnableStowedCrateControlFixes || mode != EnumInteractMode.Interact)
        {
            return true;
        }

        EntityControls? controls = byEntity?.MountedOn?.Controls ?? byEntity?.Controls;
        if (controls == null) return true;

        bool put = controls.ShiftKey;
        bool bulk = controls.CtrlKey;
        ItemSlot? hotbarSlot = byEntity?.RightHandItemSlot;
        bool handEmpty = hotbarSlot == null || hotbarSlot.Empty;
        bool crateEmpty = StowedCrateService.IsCrateStackEmpty(bagSlot?.Itemstack);

        // Allow empty-hand Ctrl+RMB to fall through to EntityBehaviorAttachable to detach an EMPTY crate.
        if (!put && bulk && handEmpty && crateEmpty)
        {
            return true;
        }

        handled = EnumHandling.PreventDefault;

        if (api is ICoreServerAPI sapi && byEntity is EntityPlayer ep)
        {
            IPlayer? plr = ep.Player;
            bool allowed = sapi.World.Claims.TryAccess(plr, onEntity!.Pos.AsBlockPos, EnumBlockAccessFlags.Use);
            var ownable = onEntity.GetBehavior<EntityBehaviorOwnable>();
            if (allowed && (ownable == null || ownable.IsOwner(ep)))
            {
                // Resolve actual inventory slot index when selection-box index differs from inventory index.
                EntityBehaviorAttachable? att = onEntity.GetBehavior<EntityBehaviorAttachable>();
                int resolvedIdx = slotIndex;
                if (att != null && slotIndex >= 0)
                {
                    int mapped = att.GetSlotIndexFromSelectionBoxIndex(slotIndex);
                    if (mapped >= 0) resolvedIdx = mapped;
                }

                StowedCrateService.TryTransferCrateItems(sapi, onEntity, resolvedIdx, hotbarSlot, plr, put, bulk);
            }
        }

        return false;
    }

    private static void AttachableInteractionHelpPostfix(
        ICoreAPI api,
        EntityBehaviorAttachable eba,
        WearableSlotConfig[] wearableSlots,
        int slotIndex,
        ItemSlot slot,
        ref WorldInteraction[] __result)
    {
        if (api is not ICoreClientAPI capi || slot == null || slot.Empty) return;
        if (!CargoFixRuntime.TryGetActiveElection(api, out CargoFixElectionResult election)) return;

        if (slot.Itemstack?.Block is BlockCrate && !election.EnableStowedCrateControlFixes) return;
        if (slot.Itemstack?.Block is BlockBarrel && !election.EnableBoatableBarrels) return;

        WorldInteraction[]? stowedWis = StowedCrateService.TryGetStowedInteractionHelp(
            capi.World,
            slot,
            includeDetachWhenEmpty: true,
            includeBarrels: election.EnableBoatableBarrels);

        if (stowedWis != null)
        {
            __result = stowedWis;
        }
    }
}
