using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

internal readonly record struct LidAnimSnapshot(
    string Code,
    bool Active,
    bool Running,
    float CurrentFrame,
    float EasingFactor,
    int Iterations,
    bool ShouldRewind,
    bool ShouldPlayTillEnd,
    AnimationMetaData? Meta);

/// <summary>
/// Tracks server-side open container viewer counts across entities, slots, and player UIDs.
/// </summary>
internal sealed class StowedLidViewerTracker
{
    private readonly Dictionary<(long EntityId, int SlotIndex), HashSet<string>> openViewers = new();

    public int OpenSlotCount => openViewers.Count;

    public bool TryAddViewer(long entityId, int slotIndex, string playerUid, out int newCount)
    {
        newCount = 0;
        if (slotIndex < 0 || string.IsNullOrEmpty(playerUid)) return false;

        var key = (entityId, slotIndex);
        if (!openViewers.TryGetValue(key, out HashSet<string>? viewers))
        {
            viewers = new HashSet<string>(StringComparer.Ordinal);
            openViewers[key] = viewers;
        }

        bool added = viewers.Add(playerUid);
        newCount = viewers.Count;
        return added;
    }

    public bool TryRemoveViewer(long entityId, int slotIndex, string playerUid, out int newCount)
    {
        newCount = 0;
        if (slotIndex < 0 || string.IsNullOrEmpty(playerUid)) return false;

        var key = (entityId, slotIndex);
        if (!openViewers.TryGetValue(key, out HashSet<string>? viewers))
        {
            return false;
        }

        bool removed = viewers.Remove(playerUid);
        if (viewers.Count == 0)
        {
            openViewers.Remove(key);
            newCount = 0;
        }
        else
        {
            newCount = viewers.Count;
        }

        return removed;
    }

    public List<(long EntityId, int SlotIndex, int NewCount)> RemovePlayer(string playerUid)
    {
        var changes = new List<(long EntityId, int SlotIndex, int NewCount)>();
        if (string.IsNullOrEmpty(playerUid) || openViewers.Count == 0) return changes;

        List<(long EntityId, int SlotIndex)>? emptyKeys = null;
        foreach (KeyValuePair<(long EntityId, int SlotIndex), HashSet<string>> kv in openViewers)
        {
            if (!kv.Value.Remove(playerUid)) continue;

            int newCount = kv.Value.Count;
            changes.Add((kv.Key.EntityId, kv.Key.SlotIndex, newCount));
            if (newCount == 0)
            {
                emptyKeys ??= new List<(long EntityId, int SlotIndex)>();
                emptyKeys.Add(kv.Key);
            }
        }

        if (emptyKeys != null)
        {
            for (int i = 0; i < emptyKeys.Count; i++)
            {
                openViewers.Remove(emptyKeys[i]);
            }
        }

        return changes;
    }

    public List<(int SlotIndex, int NewCount)> RemoveEntity(long entityId)
    {
        var changes = new List<(int SlotIndex, int NewCount)>();
        if (openViewers.Count == 0) return changes;

        List<(long EntityId, int SlotIndex)>? toRemove = null;
        foreach (KeyValuePair<(long EntityId, int SlotIndex), HashSet<string>> kv in openViewers)
        {
            if (kv.Key.EntityId != entityId) continue;

            toRemove ??= new List<(long EntityId, int SlotIndex)>();
            toRemove.Add(kv.Key);
            if (kv.Value.Count > 0)
            {
                changes.Add((kv.Key.SlotIndex, 0));
            }
        }

        if (toRemove != null)
        {
            for (int i = 0; i < toRemove.Count; i++)
            {
                openViewers.Remove(toRemove[i]);
            }
        }

        return changes;
    }

    public List<(long EntityId, int SlotIndex, int ViewerCount)> GetAllOpenSlots()
    {
        var list = new List<(long EntityId, int SlotIndex, int ViewerCount)>(openViewers.Count);
        foreach (KeyValuePair<(long EntityId, int SlotIndex), HashSet<string>> kv in openViewers)
        {
            if (kv.Value.Count > 0)
            {
                list.Add((kv.Key.EntityId, kv.Key.SlotIndex, kv.Value.Count));
            }
        }
        return list;
    }

    public void Clear()
    {
        openViewers.Clear();
    }
}

/// <summary>
/// Injects per-slot container "lidopen" skeletal animations into attachable carrier shapes,
/// preserves playback state across Entity.OnTesselation rebuilds, and coordinates local &amp;
/// multiplayer viewer states.
/// </summary>
internal sealed class StowedContainerAnimationService
{
    private static readonly FieldInfo? ActiveOrRunningField =
        AccessTools.Field(typeof(AnimatorBase), "activeOrRunning");

    private static readonly FieldInfo? JointsByIdField =
        AccessTools.Field(typeof(ClientAnimator), "jointsById");

    private readonly CargoFixRuntime runtime;
    private readonly StowedLidViewerTracker serverTracker = new();
    private readonly HashSet<(long EntityId, int SlotIndex)> localOpenSlots = new();
    private readonly Dictionary<(long EntityId, int SlotIndex), int> remoteViewerCounts = new();
    private ICoreClientAPI? capi;

    public StowedContainerAnimationService(CargoFixRuntime runtime)
    {
        this.runtime = runtime;
    }

    public void InitializeClient(ICoreClientAPI clientApi)
    {
        capi = clientApi;
    }

    public static string GetSlotAnimationCode(int slotIndex)
    {
        return CargoFixConstants.StowedLidAnimPrefix + slotIndex;
    }

    public static string GetSlotElementPrefix(int slotIndex)
    {
        return CargoFixConstants.SlotElementPrefixPrefix + slotIndex + "-";
    }

    public static bool IsLidAnimationCode(string? code)
    {
        return !string.IsNullOrEmpty(code)
            && code.StartsWith(CargoFixConstants.StowedLidAnimPrefix, StringComparison.OrdinalIgnoreCase);
    }

    public static AnimationMetaData CreateLidAnimationMetaData(string animCode, float startFrameOnce = 0f)
    {
        return new AnimationMetaData
        {
            Animation = animCode,
            Code = animCode,
            AnimationSpeed = 1.8f,
            EaseOutSpeed = 6f,
            EaseInSpeed = 15f,
            BlendMode = EnumAnimationBlendMode.Add,
            ClientSide = true,
            StartFrameOnce = startFrameOnce
        }.Init();
    }

    public static bool IsAnimatableStowedContainer(ItemStack? stack)
    {
        if (stack?.Collectible == null) return false;
        if (stack.Block is BlockCrate || stack.Block is BlockBarrel) return false;
        if (stack.Block is BlockGenericTypedContainer) return true;

        IHeldBag? bag = stack.Collectible.GetCollectibleInterface<IHeldBag>();
        return bag != null && bag.GetQuantitySlots(stack) > 0;
    }

    public static int ResolveInventorySlotIndex(Entity? entity, ItemSlot? bagSlot, int fallbackSlotIndex)
    {
        EntityBehaviorAttachable? attachable = entity?.GetBehavior<EntityBehaviorAttachable>();
        if (attachable?.Inventory != null && bagSlot != null)
        {
            for (int i = 0; i < attachable.Inventory.Count; i++)
            {
                if (ReferenceEquals(attachable.Inventory[i], bagSlot))
                {
                    return i;
                }
            }
        }

        if (attachable != null && fallbackSlotIndex >= 0)
        {
            int mapped = attachable.GetSlotIndexFromSelectionBoxIndex(fallbackSlotIndex);
            if (mapped >= 0)
            {
                return mapped;
            }
        }

        return fallbackSlotIndex;
    }

    public static bool TryInjectSlotLidAnimation(
        Shape? parentShape,
        Shape? childShape,
        int slotIndex,
        out string? injectedAnimCode)
    {
        injectedAnimCode = null;
        if (parentShape == null || childShape == null || slotIndex < 0) return false;
        if (childShape.Animations == null || childShape.Animations.Length == 0) return false;

        int lidAnimIndex = -1;
        Animation? lidAnim = null;
        for (int i = 0; i < childShape.Animations.Length; i++)
        {
            Animation anim = childShape.Animations[i];
            if (anim == null) continue;
            if (string.Equals(anim.Code, "lidopen", StringComparison.OrdinalIgnoreCase)
                || string.Equals(anim.Name, "lidopen", StringComparison.OrdinalIgnoreCase))
            {
                lidAnimIndex = i;
                lidAnim = anim;
                break;
            }
        }

        if (lidAnim == null || lidAnim.KeyFrames == null || lidAnim.KeyFrames.Length == 0)
        {
            return false;
        }

        string slotAnimCode = GetSlotAnimationCode(slotIndex);

        if (parentShape.Animations != null && parentShape.Animations.Length > 0)
        {
            for (int i = 0; i < parentShape.Animations.Length; i++)
            {
                Animation existing = parentShape.Animations[i];
                if (existing == null) continue;
                if (existing.Version != lidAnim.Version)
                {
                    return false;
                }
                if (string.Equals(existing.Code, slotAnimCode, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
        }

        string slotPrefix = GetSlotElementPrefix(slotIndex);
        int estimatedJoints = EstimateJointCount(parentShape.Animations, lidAnim, slotPrefix);
        if (estimatedJoints > GlobalConstants.MaxAnimatedElements - 16)
        {
            return false;
        }

        PrefixChildElements(childShape.Elements, slotPrefix);

        Animation clonedAnim = lidAnim.Clone();
        clonedAnim.Code = slotAnimCode;
        clonedAnim.Name = slotAnimCode;
        clonedAnim.CodeCrc32 = AnimationMetaData.GetCrc32(slotAnimCode);
        clonedAnim.PrevNextKeyFrameByFrame = null;

        if (clonedAnim.KeyFrames != null)
        {
            for (int ki = 0; ki < clonedAnim.KeyFrames.Length; ki++)
            {
                AnimationKeyFrame kf = clonedAnim.KeyFrames[ki];
                if (kf?.Elements == null) continue;

                var prefixedElements = new Dictionary<string, AnimationKeyFrameElement>(kf.Elements.Count);
                foreach (KeyValuePair<string, AnimationKeyFrameElement> kv in kf.Elements)
                {
                    if (kv.Value != null)
                    {
                        kv.Value.ForElement = null;
                    }
                    prefixedElements[slotPrefix + kv.Key] = kv.Value!;
                }

                kf.Elements = prefixedElements;
            }
        }

        if (parentShape.Animations == null || parentShape.Animations.Length == 0)
        {
            parentShape.Animations = new[] { clonedAnim };
        }
        else
        {
            var expanded = new Animation[parentShape.Animations.Length + 1];
            Array.Copy(parentShape.Animations, expanded, parentShape.Animations.Length);
            expanded[parentShape.Animations.Length] = clonedAnim;
            parentShape.Animations = expanded;
        }

        if (childShape.Animations.Length == 1)
        {
            childShape.Animations = null;
        }
        else
        {
            var remaining = new Animation[childShape.Animations.Length - 1];
            int dest = 0;
            for (int i = 0; i < childShape.Animations.Length; i++)
            {
                if (i == lidAnimIndex) continue;
                remaining[dest++] = childShape.Animations[i];
            }
            childShape.Animations = remaining;
        }

        injectedAnimCode = slotAnimCode;
        return true;
    }

    private static int EstimateJointCount(Animation[]? parentAnims, Animation lidAnim, string slotPrefix)
    {
        var animatedElements = new HashSet<string>(StringComparer.Ordinal);
        if (parentAnims != null)
        {
            for (int ai = 0; ai < parentAnims.Length; ai++)
            {
                AnimationKeyFrame[]? kfs = parentAnims[ai]?.KeyFrames;
                if (kfs == null) continue;
                for (int ki = 0; ki < kfs.Length; ki++)
                {
                    if (kfs[ki]?.Elements == null) continue;
                    foreach (string key in kfs[ki].Elements.Keys)
                    {
                        animatedElements.Add(key);
                    }
                }
            }
        }

        if (lidAnim.KeyFrames != null)
        {
            for (int ki = 0; ki < lidAnim.KeyFrames.Length; ki++)
            {
                if (lidAnim.KeyFrames[ki]?.Elements == null) continue;
                foreach (string key in lidAnim.KeyFrames[ki].Elements.Keys)
                {
                    animatedElements.Add(slotPrefix + key);
                }
            }
        }

        return animatedElements.Count;
    }

    private static void PrefixChildElements(ShapeElement[]? elements, string slotPrefix, ShapeElement? parentElement = null)
    {
        if (elements == null) return;

        for (int i = 0; i < elements.Length; i++)
        {
            ShapeElement el = elements[i];
            if (el == null) continue;

            if (parentElement != null)
            {
                el.ParentElement = parentElement;
            }

            if (!string.IsNullOrEmpty(el.Name) && !el.Name.StartsWith(slotPrefix, StringComparison.Ordinal))
            {
                el.Name = slotPrefix + el.Name;
            }
            el.inverseModelTransform = null;

            if (el.Children != null)
            {
                PrefixChildElements(el.Children, slotPrefix, el);
            }
        }
    }

    public static List<LidAnimSnapshot>? SnapshotLidAnimations(Entity? entity)
    {
        RunningAnimation[]? anims = entity?.AnimManager?.Animator?.Animations;
        if (anims == null || anims.Length == 0) return null;

        List<LidAnimSnapshot>? snapshots = null;
        for (int i = 0; i < anims.Length; i++)
        {
            RunningAnimation anim = anims[i];
            string? code = anim?.Animation?.Code;
            if (!IsLidAnimationCode(code) || (!anim!.Active && !anim.Running))
            {
                continue;
            }

            snapshots ??= new List<LidAnimSnapshot>();
            snapshots.Add(new LidAnimSnapshot(
                code!,
                anim.Active,
                anim.Running,
                anim.CurrentFrame,
                anim.EasingFactor,
                anim.Iterations,
                anim.ShouldRewind,
                anim.ShouldPlayTillEnd,
                anim.meta));
        }

        return snapshots;
    }

    public void RestoreLidAnimations(Entity? entity, List<LidAnimSnapshot>? snapshots)
    {
        if (entity?.AnimManager == null) return;

        if (entity.AnimManager.Animator is not AnimatorBase animatorBase)
        {
            PruneStaleLidAnimationsFromMap(entity.AnimManager, null);
            return;
        }

        var activeOrRunning = ActiveOrRunningField?.GetValue(animatorBase) as List<RunningAnimation>;
        var jointsById = animatorBase is ClientAnimator clientAnimator
            ? JointsByIdField?.GetValue(clientAnimator) as Dictionary<int, AnimationJoint>
            : null;

        HashSet<string>? validRestoredCodes = null;
        bool anyRestoredOrStarted = false;

        if (snapshots != null && snapshots.Count > 0)
        {
            validRestoredCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < snapshots.Count; i++)
            {
                LidAnimSnapshot snap = snapshots[i];
                RunningAnimation? newAnim = animatorBase.GetAnimationState(snap.Code);
                if (newAnim == null)
                {
                    entity.AnimManager.ActiveAnimationsByAnimCode?.Remove(snap.Code);
                    continue;
                }

                newAnim.Active = snap.Active;
                newAnim.Running = snap.Running;
                newAnim.CurrentFrame = snap.CurrentFrame;
                newAnim.EasingFactor = snap.EasingFactor;
                newAnim.Iterations = snap.Iterations;
                newAnim.ShouldRewind = snap.ShouldRewind;
                newAnim.ShouldPlayTillEnd = snap.ShouldPlayTillEnd;
                newAnim.meta = snap.Meta ?? CreateLidAnimationMetaData(snap.Code);

                if (newAnim.Animation.PrevNextKeyFrameByFrame == null
                    && jointsById != null
                    && animatorBase.RootElements != null
                    && newAnim.Animation.KeyFrames?.Length > 0)
                {
                    newAnim.Animation.GenerateAllFrames(animatorBase.RootElements, jointsById);
                }

                if (animatorBase.RootElements != null)
                {
                    newAnim.LoadWeights(animatorBase.RootElements);
                }

                if (activeOrRunning != null && !activeOrRunning.Contains(newAnim))
                {
                    activeOrRunning.Add(newAnim);
                }

                if (snap.Active && entity.AnimManager.ActiveAnimationsByAnimCode != null)
                {
                    entity.AnimManager.ActiveAnimationsByAnimCode[snap.Code] = newAnim.meta;
                }

                validRestoredCodes.Add(snap.Code);
                anyRestoredOrStarted = true;
            }
        }

        // Start any locally or remotely open lids that were not yet present before this tesselation
        // (for example, when an entity enters client view range with a container already open).
        if (localOpenSlots.Count > 0)
        {
            foreach ((long entId, int slotIdx) in localOpenSlots)
            {
                if (entId != entity.EntityId) continue;
                string animCode = GetSlotAnimationCode(slotIdx);
                if (validRestoredCodes != null && validRestoredCodes.Contains(animCode)) continue;
                if (StartLidAnimation(entity, slotIdx))
                {
                    validRestoredCodes ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    validRestoredCodes.Add(animCode);
                    anyRestoredOrStarted = true;
                }
            }
        }

        if (remoteViewerCounts.Count > 0)
        {
            foreach (KeyValuePair<(long EntityId, int SlotIndex), int> kv in remoteViewerCounts)
            {
                if (kv.Key.EntityId != entity.EntityId || kv.Value <= 0) continue;
                string animCode = GetSlotAnimationCode(kv.Key.SlotIndex);
                if (validRestoredCodes != null && validRestoredCodes.Contains(animCode)) continue;
                if (StartLidAnimation(entity, kv.Key.SlotIndex))
                {
                    validRestoredCodes ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    validRestoredCodes.Add(animCode);
                    anyRestoredOrStarted = true;
                }
            }
        }

        PruneStaleLidAnimationsFromMap(entity.AnimManager, animatorBase);

        if (anyRestoredOrStarted && entity.AnimManager.ActiveAnimationsByAnimCode != null)
        {
            animatorBase.OnFrame(entity.AnimManager.ActiveAnimationsByAnimCode, 0.0001f);
        }
    }

    private static void PruneStaleLidAnimationsFromMap(IAnimationManager animManager, AnimatorBase? animatorBase)
    {
        Dictionary<string, AnimationMetaData>? map = animManager.ActiveAnimationsByAnimCode;
        if (map == null || map.Count == 0) return;

        List<string>? toRemove = null;
        foreach (string key in map.Keys)
        {
            if (!IsLidAnimationCode(key)) continue;
            if (animatorBase == null || animatorBase.GetAnimationState(key) == null)
            {
                toRemove ??= new List<string>();
                toRemove.Add(key);
            }
        }

        if (toRemove != null)
        {
            for (int i = 0; i < toRemove.Count; i++)
            {
                map.Remove(toRemove[i]);
            }
        }
    }

    public void OnLocalOpen(Entity? entity, int slotIndex)
    {
        if (entity == null || slotIndex < 0) return;

        localOpenSlots.Add((entity.EntityId, slotIndex));
        if (runtime.Election.EnableStowedContainerAnimations)
        {
            StartLidAnimation(entity, slotIndex);
        }
    }

    public void OnLocalClose(Entity? entity, int slotIndex)
    {
        if (entity == null || slotIndex < 0) return;

        var key = (entity.EntityId, slotIndex);
        localOpenSlots.Remove(key);

        if (remoteViewerCounts.TryGetValue(key, out int viewerCount) && viewerCount > 1)
        {
            return;
        }

        StopLidAnimation(entity, slotIndex);
    }

    public void OnServerLidUpdate(long entityId, int slotIndex, int viewerCount)
    {
        if (slotIndex < 0) return;

        var key = (entityId, slotIndex);
        if (viewerCount > 0)
        {
            remoteViewerCounts[key] = viewerCount;
        }
        else
        {
            remoteViewerCounts.Remove(key);
        }

        Entity? entity = capi?.World?.GetEntityById(entityId);
        if (entity == null) return;

        if (!runtime.Election.EnableStowedContainerAnimations) return;

        if (viewerCount > 0)
        {
            StartLidAnimation(entity, slotIndex);
        }
        else if (!localOpenSlots.Contains(key))
        {
            StopLidAnimation(entity, slotIndex);
        }
    }

    private static bool StartLidAnimation(Entity entity, int slotIndex)
    {
        IAnimationManager? animManager = entity.AnimManager;
        if (animManager?.Animator == null) return false;

        string animCode = GetSlotAnimationCode(slotIndex);
        RunningAnimation? existing = animManager.Animator.GetAnimationState(animCode);
        if (existing == null) return false;

        if (animManager.IsAnimationActive(animCode)) return true;

        if (animManager.ActiveAnimationsByAnimCode != null
            && animManager.ActiveAnimationsByAnimCode.Count >= ClientAnimator.MaxConcurrentAnimations - 1)
        {
            return false;
        }

        float startFrame = existing.Running ? existing.CurrentFrame : 0f;
        return animManager.StartAnimation(CreateLidAnimationMetaData(animCode, startFrame));
    }

    private static void StopLidAnimation(Entity entity, int slotIndex)
    {
        entity.AnimManager?.StopAnimation(GetSlotAnimationCode(slotIndex));
    }

    public void OnClientEntityDespawn(Entity? entity)
    {
        if (entity == null) return;
        PruneClientEntity(entity.EntityId);
    }

    private void PruneClientEntity(long entityId)
    {
        if (localOpenSlots.Count > 0)
        {
            List<(long EntityId, int SlotIndex)>? toRemove = null;
            foreach ((long EntityId, int SlotIndex) key in localOpenSlots)
            {
                if (key.EntityId == entityId)
                {
                    toRemove ??= new List<(long EntityId, int SlotIndex)>();
                    toRemove.Add(key);
                }
            }
            if (toRemove != null)
            {
                for (int i = 0; i < toRemove.Count; i++) localOpenSlots.Remove(toRemove[i]);
            }
        }

        if (remoteViewerCounts.Count > 0)
        {
            List<(long EntityId, int SlotIndex)>? toRemove = null;
            foreach ((long EntityId, int SlotIndex) key in remoteViewerCounts.Keys)
            {
                if (key.EntityId == entityId)
                {
                    toRemove ??= new List<(long EntityId, int SlotIndex)>();
                    toRemove.Add(key);
                }
            }
            if (toRemove != null)
            {
                for (int i = 0; i < toRemove.Count; i++) remoteViewerCounts.Remove(toRemove[i]);
            }
        }
    }

    public void OnServerViewerOpened(long entityId, int slotIndex, string? playerUid)
    {
        if (string.IsNullOrEmpty(playerUid)) return;
        if (serverTracker.TryAddViewer(entityId, slotIndex, playerUid!, out int newCount))
        {
            runtime.Network.BroadcastStowedContainerLid(entityId, slotIndex, newCount);
        }
    }

    public void OnServerViewerClosed(long entityId, int slotIndex, string? playerUid)
    {
        if (string.IsNullOrEmpty(playerUid)) return;
        if (serverTracker.TryRemoveViewer(entityId, slotIndex, playerUid!, out int newCount))
        {
            runtime.Network.BroadcastStowedContainerLid(entityId, slotIndex, newCount);
        }
    }

    public void OnServerPlayerDisconnect(string? playerUid)
    {
        if (string.IsNullOrEmpty(playerUid)) return;
        List<(long EntityId, int SlotIndex, int NewCount)> changes = serverTracker.RemovePlayer(playerUid!);
        for (int i = 0; i < changes.Count; i++)
        {
            (long entId, int slotIdx, int newCount) = changes[i];
            runtime.Network.BroadcastStowedContainerLid(entId, slotIdx, newCount);
        }
    }

    public void OnServerEntityDespawn(Entity? entity)
    {
        if (entity == null) return;
        List<(int SlotIndex, int NewCount)> changes = serverTracker.RemoveEntity(entity.EntityId);
        for (int i = 0; i < changes.Count; i++)
        {
            (int slotIdx, int newCount) = changes[i];
            runtime.Network.BroadcastStowedContainerLid(entity.EntityId, slotIdx, newCount);
        }
    }

    public void SendOpenStatesToPlayer(IServerPlayer? player)
    {
        if (player == null) return;
        List<(long EntityId, int SlotIndex, int ViewerCount)> openSlots = serverTracker.GetAllOpenSlots();
        for (int i = 0; i < openSlots.Count; i++)
        {
            (long entId, int slotIdx, int count) = openSlots[i];
            runtime.Network.SendStowedContainerLidToPlayer(player, entId, slotIdx, count);
        }
    }

    public void ClearAll()
    {
        serverTracker.Clear();
        localOpenSlots.Clear();
        remoteViewerCounts.Clear();
        capi = null;
    }
}
