using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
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
        MethodInfo? selBoxesRayMethod = AccessTools.Method(
            typeof(EntityBehaviorSelectionBoxes),
            nameof(EntityBehaviorSelectionBoxes.IntersectsRay),
            new[]
            {
                typeof(Ray),
                typeof(AABBIntersectionTest),
                typeof(double).MakeByRefType(),
                typeof(int).MakeByRefType(),
                typeof(EnumHandling).MakeByRefType()
            });

        if (selBoxesRayMethod != null)
        {
            MethodInfo? selBoxesRayPostfix = AccessTools.Method(typeof(CargoFixHarmonyPatches), nameof(SelectionBoxesIntersectsRayPostfix));
            harmony.Patch(selBoxesRayMethod, postfix: new HarmonyMethod(selBoxesRayPostfix));
        }
        else
        {
            logger.Warning("[CargoFix] Could not locate EntityBehaviorSelectionBoxes.IntersectsRay for Harmony patching.");
        }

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

        MethodInfo? entityNameMethod = AccessTools.Method(
            typeof(Entity),
            nameof(Entity.GetName),
            Type.EmptyTypes);

        if (entityNameMethod != null)
        {
            MethodInfo? namePostfix = AccessTools.Method(typeof(CargoFixHarmonyPatches), nameof(EntityGetNamePostfix));
            harmony.Patch(entityNameMethod, postfix: new HarmonyMethod(namePostfix));
        }
        else
        {
            logger.Warning("[CargoFix] Could not locate Entity.GetName for Harmony patching.");
        }

        MethodInfo? entityInfoMethod = AccessTools.Method(
            typeof(Entity),
            nameof(Entity.GetInfoText),
            Type.EmptyTypes);

        if (entityInfoMethod != null)
        {
            MethodInfo? infoPostfix = AccessTools.Method(typeof(CargoFixHarmonyPatches), nameof(EntityGetInfoTextPostfix));
            harmony.Patch(entityInfoMethod, postfix: new HarmonyMethod(infoPostfix));
        }
        else
        {
            logger.Warning("[CargoFix] Could not locate Entity.GetInfoText for Harmony patching.");
        }

        MethodInfo? boatInfoMethod = AccessTools.Method(
            typeof(EntityBoat),
            nameof(EntityBoat.GetInfoText),
            Type.EmptyTypes);

        if (boatInfoMethod != null)
        {
            MethodInfo? boatInfoPostfix = AccessTools.Method(typeof(CargoFixHarmonyPatches), nameof(EntityBoatGetInfoTextPostfix));
            harmony.Patch(boatInfoMethod, postfix: new HarmonyMethod(boatInfoPostfix));
        }
        else
        {
            logger.Warning("[CargoFix] Could not locate EntityBoat.GetInfoText for Harmony patching.");
        }

        MethodInfo? workspaceInteractMethod = AccessTools.Method(
            typeof(AttachedContainerWorkspace),
            nameof(AttachedContainerWorkspace.OnInteract),
            new[] { typeof(ItemSlot), typeof(int), typeof(Entity), typeof(EntityAgent), typeof(Vec3d) });

        if (workspaceInteractMethod != null)
        {
            MethodInfo? wsPrefix = AccessTools.Method(typeof(CargoFixHarmonyPatches), nameof(WorkspaceOnInteractPrefix));
            MethodInfo? wsPostfix = AccessTools.Method(typeof(CargoFixHarmonyPatches), nameof(WorkspaceOnInteractPostfix));
            MethodInfo? wsFinalizer = AccessTools.Method(typeof(CargoFixHarmonyPatches), nameof(WorkspaceOnInteractFinalizer));
            harmony.Patch(
                workspaceInteractMethod,
                prefix: new HarmonyMethod(wsPrefix),
                postfix: new HarmonyMethod(wsPostfix),
                finalizer: new HarmonyMethod(wsFinalizer));
        }
        else
        {
            logger.Warning("[CargoFix] Could not locate AttachedContainerWorkspace.OnInteract for Harmony patching.");
        }

        MethodInfo? workspaceCloseMethod = AccessTools.Method(
            typeof(AttachedContainerWorkspace),
            nameof(AttachedContainerWorkspace.Close),
            new[] { typeof(IPlayer) });

        if (workspaceCloseMethod != null)
        {
            MethodInfo? wsClosePrefix = AccessTools.Method(typeof(CargoFixHarmonyPatches), nameof(WorkspaceClosePrefix));
            harmony.Patch(workspaceCloseMethod, prefix: new HarmonyMethod(wsClosePrefix));
        }
        else
        {
            logger.Warning("[CargoFix] Could not locate AttachedContainerWorkspace.Close for Harmony patching.");
        }

        MethodInfo? creatureComposeMethod = AccessTools.Method(
            typeof(GuiDialogCreatureContents),
            nameof(GuiDialogCreatureContents.Compose),
            new[] { typeof(string) });

        if (creatureComposeMethod != null)
        {
            MethodInfo? composePrefix = AccessTools.Method(typeof(CargoFixHarmonyPatches), nameof(CreatureContentsComposePrefix));
            harmony.Patch(creatureComposeMethod, prefix: new HarmonyMethod(composePrefix));
        }
        else
        {
            logger.Warning("[CargoFix] Could not locate GuiDialogCreatureContents.Compose for Harmony patching.");
        }

        MethodInfo? dialogDrawOrderGetter = AccessTools.PropertyGetter(
            typeof(GuiDialog),
            nameof(GuiDialog.DrawOrder));

        if (dialogDrawOrderGetter != null)
        {
            MethodInfo? drawOrderPostfix = AccessTools.Method(typeof(CargoFixHarmonyPatches), nameof(GuiDialogDrawOrderPostfix));
            harmony.Patch(dialogDrawOrderGetter, postfix: new HarmonyMethod(drawOrderPostfix));
        }
        else
        {
            logger.Warning("[CargoFix] Could not locate GuiDialog.DrawOrder getter for Harmony patching.");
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

    private static void SelectionBoxesIntersectsRayPostfix(
        EntityBehaviorSelectionBoxes __instance,
        Ray ray,
        AABBIntersectionTest intersectionTester,
        ref double intersectionDistance,
        ref EnumHandling handled,
        bool __result)
    {
        if (!__result) return;
        if (__instance?.entity?.Api == null || !CargoFixRuntime.TryGetActiveElection(__instance.entity.Api, out _))
        {
            return;
        }

        if (ray?.origin != null && intersectionTester?.hitPosition != null)
        {
            intersectionDistance = ray.origin.SquareDistanceTo(intersectionTester.hitPosition);
        }

        handled = EnumHandling.PreventSubsequent;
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
            return;
        }

        if (__result != null && __result.Length > 0 && IsSlotNonDetachable(capi, eba?.entity, slot))
        {
            __result = StowedCrateService.FilterOutDetachInteractions(__result);
        }
    }

    private static bool IsSlotNonDetachable(ICoreAPI api, Entity? entity, ItemSlot slot)
    {
        if (slot.Itemstack == null) return false;

        if (!StowedCrateService.IsCrateStackEmpty(slot.Itemstack))
        {
            return true;
        }

        if (api.ObjectCache.TryGetValue(CargoFixConstants.ObjectCacheNonDetachablePredicatesKey, out object? obj)
            && obj is System.Collections.Generic.List<System.Func<Entity?, ItemSlot, bool>> predicates)
        {
            for (int i = 0; i < predicates.Count; i++)
            {
                if (predicates[i](entity, slot))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static readonly FieldInfo? WorkspaceDlgField =
        AccessTools.Field(typeof(AttachedContainerWorkspace), "dlg");

    private static readonly FieldInfo? CreatureDlgInvField =
        AccessTools.Field(typeof(GuiDialogCreatureContents), "inv");

    private static readonly FieldInfo? CreatureDlgEntityField =
        AccessTools.Field(typeof(GuiDialogCreatureContents), "owningEntity");

    private static readonly FieldInfo? CreatureDlgScreenPosField =
        AccessTools.Field(typeof(GuiDialogCreatureContents), "screenPos");

    private static readonly FieldInfo? CreatureDlgTitleField =
        AccessTools.Field(typeof(GuiDialogCreatureContents), "title");

    private static readonly FieldInfo? GuiDialogCapiField =
        AccessTools.Field(typeof(GuiDialog), "capi");

    private static readonly ConditionalWeakTable<AttachedContainerWorkspace, WorkspaceSoundState> WorkspaceSoundStates = new();

    private static readonly ConditionalWeakTable<GuiDialogCreatureContents, object> GroundParityDialogs = new();

    private static readonly object GroundParityMarker = new();

    private readonly record struct PendingStowedGuiSpec(string DialogTitle, int Columns);

    [ThreadStatic]
    private static PendingStowedGuiSpec? PendingStowedGui;

    private sealed class WorkspaceSoundState
    {
        public Entity? OnEntity;
        public AssetLocation? OpenSound;
        public AssetLocation? CloseSound;
        public bool IsClientOpen;
        public InventoryBase? HookedWrapperInv;
    }

    private struct WorkspaceInteractState
    {
        public bool WasClientOpen;
        public bool WasServerOpen;
        public bool SoundsResolved;
    }

    private static bool IsWorkspaceDialogOpen(AttachedContainerWorkspace workspace)
    {
        return WorkspaceDlgField?.GetValue(workspace) is GuiDialog dlg && dlg.IsOpened();
    }

    private static void WorkspaceOnInteractPrefix(
        AttachedContainerWorkspace __instance,
        ItemSlot bagSlot,
        Entity onEntity,
        EntityAgent byEntity,
        out WorkspaceInteractState __state)
    {
        __state = default;
        if (onEntity?.Api == null || !CargoFixRuntime.TryGetActiveElection(onEntity.Api, out _)) return;

        if (onEntity.World?.Side == EnumAppSide.Client
            && bagSlot?.Itemstack != null
            && StowedContainerInfoService.TryResolveGroundGuiAttributes(
                bagSlot.Itemstack,
                out string? titleLangCode,
                out int cols))
        {
            PendingStowedGui = new PendingStowedGuiSpec(
                StowedContainerInfoService.ResolveGroundGuiTitle(bagSlot.Itemstack, titleLangCode),
                cols);
        }

        if (!StowedContainerInfoService.TryResolveOpenCloseSounds(
                bagSlot?.Itemstack,
                out AssetLocation? openSound,
                out AssetLocation? closeSound))
        {
            return;
        }

        __state.SoundsResolved = true;
        WorkspaceSoundState soundState = WorkspaceSoundStates.GetOrCreateValue(__instance);
        soundState.OnEntity = onEntity;
        soundState.OpenSound = openSound;
        soundState.CloseSound = closeSound;

        if (onEntity.World?.Side == EnumAppSide.Client)
        {
            __state.WasClientOpen = IsWorkspaceDialogOpen(__instance);
        }
        else if (onEntity.World?.Side == EnumAppSide.Server)
        {
            IPlayer? actor = (byEntity as EntityPlayer)?.Player;
            __state.WasServerOpen = actor != null && __instance.WrapperInv?.HasOpened(actor) == true;
        }
    }

    private static void WorkspaceOnInteractFinalizer()
    {
        PendingStowedGui = null;
    }

    private static bool CreatureContentsComposePrefix(GuiDialogCreatureContents __instance, string code)
    {
        if (PendingStowedGui is not PendingStowedGuiSpec spec) return true;
        PendingStowedGui = null;

        if (CreatureDlgInvField?.GetValue(__instance) is not InventoryGeneric inv
            || CreatureDlgEntityField?.GetValue(__instance) is not Entity owningEntity
            || GuiDialogCapiField?.GetValue(__instance) is not ICoreClientAPI capi)
        {
            return true;
        }

        CreatureDlgTitleField?.SetValue(__instance, spec.DialogTitle);

        int cols = Math.Max(1, spec.Columns);
        double elemToDlgPad = GuiStyle.ElementToDialogPadding;
        double pad = GuiElementItemSlotGrid.unscaledSlotPadding;
        int rows = (int)Math.Ceiling(inv.Count / (float)cols);
        int visibleRows = Math.Min(rows, 7);

        ElementBounds slotGridBounds = ElementStdBounds.SlotGrid(EnumDialogArea.None, pad, pad, cols, visibleRows);
        ElementBounds fullGridBounds = ElementStdBounds.SlotGrid(EnumDialogArea.None, 0, 0, cols, rows);
        ElementBounds insetBounds = slotGridBounds.ForkBoundingParent(6, 6, 6, 6);

        GuiDialog.EnumPosFlag screenPos = __instance.GetFreePos("smallblockgui");
        CreatureDlgScreenPosField?.SetValue(__instance, screenPos);

        bool isRight = IsRightScreenPos(screenPos);
        float yMul = YOffsetMulScreenPos(screenPos);
        float xMul = XOffsetMulScreenPos(screenPos);

        void SendPacket(object p) =>
            capi.Network.SendEntityPacketWithOffset(owningEntity.EntityId, __instance.packetIdOffset, p);

        void OnTitleBarClose() => __instance.TryClose();

        if (visibleRows < rows)
        {
            ElementBounds clippingBounds = slotGridBounds.CopyOffsetedSibling();
            clippingBounds.fixedHeight -= 3;

            ElementBounds dialogBounds = insetBounds
                .ForkBoundingParent(elemToDlgPad, elemToDlgPad + 30, elemToDlgPad + 20, elemToDlgPad)
                .WithFixedAlignmentOffset(isRight ? -GuiStyle.DialogToScreenPadding : GuiStyle.DialogToScreenPadding, 0)
                .WithAlignment(isRight ? EnumDialogArea.RightMiddle : EnumDialogArea.LeftMiddle);

            if (!capi.Settings.Bool["immersiveMouseMode"])
            {
                dialogBounds.fixedOffsetY += (dialogBounds.fixedHeight + 10) * yMul;
                dialogBounds.fixedOffsetX += (dialogBounds.fixedWidth + 10) * xMul;
            }

            ElementBounds scrollbarBounds = ElementStdBounds.VerticalScrollbar(insetBounds).WithParent(dialogBounds);

            __instance.SingleComposer = capi.Gui
                .CreateCompo(code + owningEntity.EntityId, dialogBounds)
                .AddShadedDialogBG(ElementBounds.Fill)
                .AddDialogTitleBar(spec.DialogTitle, OnTitleBarClose)
                .AddInset(insetBounds)
                .AddVerticalScrollbar(val =>
                {
                    ElementBounds bounds = __instance.SingleComposer.GetSlotGrid("slots").Bounds;
                    bounds.fixedY = 10 - GuiElementItemSlotGrid.unscaledSlotPadding - val;
                    bounds.CalcWorldBounds();
                }, scrollbarBounds, "scrollbar")
                .BeginClip(clippingBounds)
                .AddItemSlotGrid(inv, SendPacket, cols, fullGridBounds, "slots")
                .EndClip()
                .Compose();

            __instance.SingleComposer.GetScrollbar("scrollbar").SetHeights(
                (float)slotGridBounds.fixedHeight,
                (float)(fullGridBounds.fixedHeight + pad));
        }
        else
        {
            ElementBounds dialogBounds = insetBounds
                .ForkBoundingParent(elemToDlgPad, elemToDlgPad + 20, elemToDlgPad, elemToDlgPad)
                .WithFixedAlignmentOffset(isRight ? -GuiStyle.DialogToScreenPadding : GuiStyle.DialogToScreenPadding, 0)
                .WithAlignment(isRight ? EnumDialogArea.RightMiddle : EnumDialogArea.LeftMiddle);

            if (!capi.Settings.Bool["immersiveMouseMode"])
            {
                dialogBounds.fixedOffsetY += (dialogBounds.fixedHeight + 10) * yMul;
                dialogBounds.fixedOffsetX += (dialogBounds.fixedWidth + 10) * xMul;
            }

            __instance.SingleComposer = capi.Gui
                .CreateCompo(code + owningEntity.EntityId, dialogBounds)
                .AddShadedDialogBG(ElementBounds.Fill)
                .AddDialogTitleBar(spec.DialogTitle, OnTitleBarClose)
                .AddInset(insetBounds)
                .AddItemSlotGrid(inv, SendPacket, cols, slotGridBounds, "slots")
                .Compose();
        }

        __instance.SingleComposer.UnfocusOwnElements();
        GroundParityDialogs.AddOrUpdate(__instance, GroundParityMarker);
        return false;
    }

    private static void GuiDialogDrawOrderPostfix(GuiDialog __instance, ref double __result)
    {
        if (__instance is GuiDialogCreatureContents dlg && GroundParityDialogs.TryGetValue(dlg, out _))
        {
            __result = 0.2;
        }
    }

    private static bool IsRightScreenPos(GuiDialog.EnumPosFlag flag)
    {
        return flag == GuiDialog.EnumPosFlag.RightBot || flag == GuiDialog.EnumPosFlag.RightMid || flag == GuiDialog.EnumPosFlag.RightTop
            || flag == GuiDialog.EnumPosFlag.Right2Top || flag == GuiDialog.EnumPosFlag.Right2Mid || flag == GuiDialog.EnumPosFlag.Right2Bot
            || flag == GuiDialog.EnumPosFlag.Right3Top || flag == GuiDialog.EnumPosFlag.Right3Mid || flag == GuiDialog.EnumPosFlag.Right3Bot;
    }

    private static float YOffsetMulScreenPos(GuiDialog.EnumPosFlag flag)
    {
        if (flag == GuiDialog.EnumPosFlag.RightTop || flag == GuiDialog.EnumPosFlag.LeftTop
            || flag == GuiDialog.EnumPosFlag.Right2Top || flag == GuiDialog.EnumPosFlag.Left2Top
            || flag == GuiDialog.EnumPosFlag.Right3Top || flag == GuiDialog.EnumPosFlag.Left3Top) return -1;
        if (flag == GuiDialog.EnumPosFlag.RightBot || flag == GuiDialog.EnumPosFlag.LeftBot
            || flag == GuiDialog.EnumPosFlag.Right2Bot || flag == GuiDialog.EnumPosFlag.Left2Bot
            || flag == GuiDialog.EnumPosFlag.Right3Bot || flag == GuiDialog.EnumPosFlag.Left3Bot) return 1;
        return 0;
    }

    private static float XOffsetMulScreenPos(GuiDialog.EnumPosFlag flag)
    {
        if (flag == GuiDialog.EnumPosFlag.Right2Top || flag == GuiDialog.EnumPosFlag.Right2Mid || flag == GuiDialog.EnumPosFlag.Right2Bot) return -1;
        if (flag == GuiDialog.EnumPosFlag.Left2Top || flag == GuiDialog.EnumPosFlag.Left2Mid || flag == GuiDialog.EnumPosFlag.Left2Bot) return 1;
        if (flag == GuiDialog.EnumPosFlag.Right3Top || flag == GuiDialog.EnumPosFlag.Right3Mid || flag == GuiDialog.EnumPosFlag.Right3Bot) return -2;
        if (flag == GuiDialog.EnumPosFlag.Left3Top || flag == GuiDialog.EnumPosFlag.Left3Mid || flag == GuiDialog.EnumPosFlag.Left3Bot) return 2;
        return 0;
    }

    private static void WorkspaceOnInteractPostfix(
        AttachedContainerWorkspace __instance,
        Entity onEntity,
        EntityAgent byEntity,
        WorkspaceInteractState __state)
    {
        if (!__state.SoundsResolved || onEntity?.World == null) return;
        if (!WorkspaceSoundStates.TryGetValue(__instance, out WorkspaceSoundState? soundState)) return;

        if (onEntity.World.Side == EnumAppSide.Client)
        {
            bool isClientOpen = IsWorkspaceDialogOpen(__instance);
            if (!__state.WasClientOpen && isClientOpen)
            {
                soundState.IsClientOpen = true;
                if (soundState.OpenSound != null)
                {
                    onEntity.World.PlaySoundAt(soundState.OpenSound, onEntity, null, true, 16f);
                }
            }
            else if (__state.WasClientOpen && !isClientOpen && soundState.IsClientOpen)
            {
                soundState.IsClientOpen = false;
                if (soundState.CloseSound != null)
                {
                    onEntity.World.PlaySoundAt(soundState.CloseSound, onEntity, null, true, 16f);
                }
            }

            return;
        }

        if (onEntity.World.Side == EnumAppSide.Server)
        {
            IPlayer? actor = (byEntity as EntityPlayer)?.Player;
            InventoryBase? wrapperInv = __instance.WrapperInv;

            if (wrapperInv != null && !ReferenceEquals(soundState.HookedWrapperInv, wrapperInv))
            {
                soundState.HookedWrapperInv = wrapperInv;
                wrapperInv.OnInventoryClosed += closedPlayer =>
                {
                    if (soundState.OnEntity?.World?.Side == EnumAppSide.Server
                        && soundState.OnEntity.State != EnumEntityState.Despawned
                        && soundState.CloseSound != null)
                    {
                        soundState.OnEntity.World.PlaySoundAt(soundState.CloseSound, soundState.OnEntity, closedPlayer, true, 16f);
                    }
                };
            }

            bool isServerOpen = actor != null && wrapperInv?.HasOpened(actor) == true;
            if (!__state.WasServerOpen && isServerOpen && soundState.OpenSound != null)
            {
                onEntity.World.PlaySoundAt(soundState.OpenSound, onEntity, actor, true, 16f);
            }
        }
    }

    private static void WorkspaceClosePrefix(AttachedContainerWorkspace __instance)
    {
        if (!WorkspaceSoundStates.TryGetValue(__instance, out WorkspaceSoundState? soundState)) return;

        Entity? onEntity = soundState.OnEntity;
        if (onEntity?.World?.Side != EnumAppSide.Client) return;
        if (!CargoFixRuntime.TryGetActiveElection(onEntity.Api, out _)) return;

        if (soundState.IsClientOpen)
        {
            soundState.IsClientOpen = false;
            if (soundState.CloseSound != null)
            {
                onEntity.World.PlaySoundAt(soundState.CloseSound, onEntity, null, true, 16f);
            }
        }
    }

    private static void EntityGetNamePostfix(Entity __instance, ref string __result)
    {
        if (__instance?.Api is not ICoreClientAPI capi) return;

        EntitySelection? sel = capi.World?.Player?.CurrentEntitySelection;
        if (sel == null || sel.Entity != __instance || sel.SelectionBoxIndex <= 0) return;

        if (!CargoFixRuntime.TryGetActiveElection(capi, out CargoFixElectionResult election)
            || !election.EnableStowedContainerInfoText)
        {
            return;
        }

        if (!AttachableSlotHelper.TryResolveAttachableSlot(__instance, sel.SelectionBoxIndex, out _, out ItemSlot? slot, out _)
            || slot == null
            || slot.Empty)
        {
            return;
        }

        if (StowedContainerInfoService.TryGetStowedContainerTitle(slot, election, out string title))
        {
            __result = title;
        }
    }

    private static void EntityGetInfoTextPostfix(Entity __instance, ref string __result)
    {
        if (__instance is EntityBoat) return;
        ApplyStowedContainerInfoText(__instance, ref __result);
    }

    private static void EntityBoatGetInfoTextPostfix(EntityBoat __instance, ref string __result)
    {
        ApplyStowedContainerInfoText(__instance, ref __result);
    }

    private static void ApplyStowedContainerInfoText(Entity? entity, ref string result)
    {
        if (entity?.Api is not ICoreClientAPI capi) return;

        EntitySelection? sel = capi.World?.Player?.CurrentEntitySelection;
        if (sel == null || sel.Entity != entity || sel.SelectionBoxIndex <= 0) return;

        if (!CargoFixRuntime.TryGetActiveElection(capi, out CargoFixElectionResult election)
            || !election.EnableStowedContainerInfoText)
        {
            return;
        }

        if (!AttachableSlotHelper.TryResolveAttachableSlot(entity, sel.SelectionBoxIndex, out _, out ItemSlot? slot, out _)
            || slot == null
            || slot.Empty)
        {
            return;
        }

        var sb = new StringBuilder();
        if (!StowedContainerInfoService.TryBuildStowedContainerInfo(capi, entity, slot, election, sb))
        {
            return;
        }

        result = sb.ToString().TrimEnd('\r', '\n');
    }
}
