using System;
using System.Collections.Generic;
using System.Text;
using Mechanica.Cargo;
using Mechanica.Client;
using Mechanica.Core;
using Mechanica.Items;
using Mechanica.Network;
using Mechanica.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace Mechanica.Entities;

/// <summary>
/// Runtime crane host for a completed Stage-2 Sailboat Davit occupying one sailboat storage slot.
/// Implements ICraneHost so Dock Cranes and Sailboat Davits share kinematics, input, and vehicle-slot cargo bridging.
/// </summary>
public sealed class SailboatDavitInstance : ICraneHost
{
    private static readonly AssetLocation SoundGroundWood = new("game:sounds/block/wood-tool");
    private static readonly AssetLocation SoundGroundMetal = new("game:sounds/block/heavymetal-hit");
    private static readonly AssetLocation SoundDeepBell = new("game:sounds/effect/deepbell");
    private static readonly AssetLocation SoundWoodCreak = new("game:sounds/block/creak/woodcreak_1");
    private static readonly AssetLocation SoundLatch = new("game:sounds/effect/latch");

    private readonly EntityBoat boat;
    private readonly EntityBehaviorSailboatDavit ownerBehavior;
    private readonly int slotIndex;
    private readonly string attachmentPointCode;
    private readonly EntityControls fallbackControls = new();
    private readonly Vec3d anchorWorldPos = new();

    private bool wasCableDescending;
    private bool hadController;
    private float creakCooldown;
    private float stateSaveAccum;
    private float perishTickAccum;

    public int SlotIndex => slotIndex;
    public string AttachmentPointCode => attachmentPointCode;
    public EntityBoat Boat => boat;
    public bool IsSailFurled => EntityBehaviorSailboatDavit.IsSailFurled(boat);
    public bool IsExtendedForSailLock => CraneKinematics.IsDavitExtendedForSailLock(State.CableDepth, State.HasAnyPayload, Envelope);
    public CraneHostId HostId => CraneHostId.ForEntitySlot(boat.EntityId, slotIndex);
    public CraneEnvelopeConfig Envelope => CraneEnvelopeConfig.SailboatDavit;
    public BlockPos AnchorPos => boat.Pos.AsBlockPos;
    public IWorldAccessor? World => boat.World;
    public CraneState State { get; } = new();
    public CraneInputState ActiveInput { get; } = new();
    public float BaseWorldYaw => CraneKinematics.NormalizeYaw(boat.Pos.Yaw);

    public Vec3d AnchorWorldPos
    {
        get
        {
            if (CarrierSlotService.TryGetSlotWorldPosition(boat, attachmentPointCode, out _, out Vec3d worldBase))
            {
                anchorWorldPos.Set(worldBase.X, worldBase.Y, worldBase.Z);
            }
            else
            {
                anchorWorldPos.Set(boat.Pos.X, boat.Pos.InternalY + 0.25, boat.Pos.Z);
            }
            return anchorWorldPos;
        }
    }

    public IMountableSeat? Seat => ownerBehavior.FindSeatForSlot(slotIndex);
    public Entity? Controller => Seat?.Passenger;
    public EntityControls Controls => Seat?.Controls ?? fallbackControls;

    public bool IsCounterweighted => ownerBehavior.HasProwAnchor();

    public SailboatDavitInstance(EntityBoat boat, EntityBehaviorSailboatDavit ownerBehavior, int slotIndex, string apCode, ItemStack stack)
    {
        this.boat = boat;
        this.ownerBehavior = ownerBehavior;
        this.slotIndex = slotIndex;
        attachmentPointCode = apCode;

        State.Yaw = MathF.PI;
        State.TrolleyOffset = Envelope.DefaultTrolleyOffset;
        State.CableDepth = Envelope.DefaultCableDepth;
        LoadFromStack(stack);
    }

    public void LoadFromStack(ItemStack stack)
    {
        if (stack?.Attributes?.GetTreeAttribute("davitCraneState") is ITreeAttribute tree)
        {
            State.FromTreeAttributes(tree, Envelope);
        }
    }

    public void SaveToStack()
    {
        EntityBehaviorRideableAccessories? acc = boat.GetBehavior<EntityBehaviorRideableAccessories>();
        if (acc == null || slotIndex < 0 || slotIndex >= acc.Inventory.Count) return;

        ItemSlot slot = acc.Inventory[slotIndex];
        if (slot.Empty || slot.Itemstack == null) return;

        var tree = new TreeAttribute();
        State.ToTreeAttributes(tree);
        slot.Itemstack.Attributes["davitCraneState"] = tree;
        boat.World?.BlockAccessor.GetChunkAtBlockPos(boat.Pos.AsBlockPos)?.MarkModified();
    }

    public bool TryGetHookWorldPos(out double x, out double y, out double z)
    {
        Vec3d pivot = AnchorWorldPos;
        float worldYaw = CraneKinematics.NormalizeYaw(BaseWorldYaw + State.Yaw);
        (x, y, z) = CraneKinematics.ComputeHookWorldPos(
            pivot.X, pivot.Y, pivot.Z,
            worldYaw, State.TrolleyOffset, State.CableDepth,
            Envelope);
        return true;
    }

    public bool IsLoadSubmerged()
    {
        if (boat.World?.BlockAccessor == null) return false;
        if (!TryGetHookWorldPos(out double hx, out double hy, out double hz)) return false;

        double probeY = State.HasLatchedEntity
            ? hy - 1.2
            : (State.HasPayload ? CraneKinematics.ComputeCarriedPayloadCenterY(hy) : hy - 0.15);

        var probePos = new BlockPos((int)Math.Floor(hx), (int)Math.Floor(probeY), (int)Math.Floor(hz), boat.Pos.Dimension);
        if (!boat.World.BlockAccessor.IsValidPos(probePos)) return false;

        Block block = boat.World.BlockAccessor.GetBlock(probePos, BlockLayersAccess.FluidOrSolid);
        return block != null && block.IsLiquid();
    }

    public bool ApplyTrolleyScrollDelta(float scrollDelta)
    {
        if (Math.Abs(scrollDelta) <= 1e-4f) return false;
        if (!IsSailFurled) return false;

        float scale = IsLoadSubmerged() ? CraneConfig.UnderwaterSpeedMultiplier : 1f;
        float prevTrolley = State.TrolleyOffset;
        State.TrolleyOffset = CraneKinematics.ClampTrolley(
            State.TrolleyOffset + scrollDelta * CraneConfig.TrolleyScrollStepBlocks * scale,
            Envelope);

        if (Math.Abs(State.TrolleyOffset - prevTrolley) <= 1e-5f) return false;

        if (ResolveLatchedCage() is EntityHoistCage cage)
        {
            SyncLatchedEntityServer(cage);
        }

        SaveToStack();
        SyncState();
        return true;
    }

    public bool StepServerSimulation(float dt)
    {
        if (dt <= 0f) return false;

        if (State.HasPayload && boat.World != null)
        {
            perishTickAccum += dt;
            if (perishTickAccum >= CargoPerishService.CoarseAmbientTickSeconds)
            {
                perishTickAccum = 0f;
                if (TryGetHookWorldPos(out double hx, out double hy, out double hz)
                    && CargoPerishService.TickSuspendedPayloadAmbient(
                        boat.World,
                        new Vec3d(hx, CraneKinematics.ComputeCarriedPayloadCenterY(hy), hz),
                        State.Payload))
                {
                    SaveToStack();
                }
            }
        }
        else
        {
            perishTickAccum = 0f;
        }

        if (!IsSailFurled)
        {
            if (ActiveInput.IsActive) ActiveInput.Reset();
            return false;
        }

        bool hasController = Controller != null;
        if (hadController && !hasController && ActiveInput.IsActive)
        {
            ActiveInput.Reset();
        }
        hadController = hasController;

        EntityHoistCage? latchedCage = ResolveLatchedCage();
        bool operatorActive = Controller != null && ActiveInput.IsActive;
        bool soloWinchActive = latchedCage?.MountedBy != null
            && latchedCage.SoloClimbDir != 0
            && IsCounterweighted
            && (Controller == null || ActiveInput.CableDir == 0);

        if (!operatorActive && !soloWinchActive && !ActiveInput.IsActive)
        {
            wasCableDescending = false;
            if (latchedCage != null)
            {
                SyncLatchedEntityServer(latchedCage);
            }
            return false;
        }

        if (creakCooldown > 0f)
        {
            creakCooldown = Math.Max(0f, creakCooldown - dt);
        }

        bool loadSubmerged = IsLoadSubmerged();
        float effectiveDt = loadSubmerged ? dt * CraneConfig.UnderwaterSpeedMultiplier : dt;

        float prevYaw = State.Yaw;
        float prevTrolley = State.TrolleyOffset;
        float prevCable = State.CableDepth;

        if (ActiveInput.IsActive)
        {
            CraneKinematics.Step(State, ActiveInput, effectiveDt, Envelope);
        }

        if (soloWinchActive && latchedCage != null)
        {
            CraneKinematics.StepSoloWinch(State, latchedCage.SoloClimbDir, effectiveDt, IsCounterweighted, Envelope);
        }

        Vec3d pivot = AnchorWorldPos;
        float worldYaw = CraneKinematics.NormalizeYaw(BaseWorldYaw + State.Yaw);
        float proposedCable = State.CableDepth;
        bool clampedByGround = false;

        if (proposedCable > prevCable && boat.World != null)
        {
            var (hx, _, hz) = CraneKinematics.ComputeHookWorldPos(
                pivot.X, pivot.Y, pivot.Z,
                worldYaw, State.TrolleyOffset, proposedCable, Envelope);

            float assemblyOffset = CraneConfig.GetAssemblyBottomOffset(State.HasPayload, State.HasLatchedEntity);
            double sampleExtent = State.HasLatchedEntity
                ? CraneConfig.HoistCageCollisionSampleHalfExtent
                : (State.HasPayload ? 0.25 : 0.0);

            double prevBottomY = CraneKinematics.ComputeAssemblyBottomY(pivot.Y, prevCable, assemblyOffset, Envelope);
            double proposedBottomY = CraneKinematics.ComputeAssemblyBottomY(pivot.Y, proposedCable, assemblyOffset, Envelope);

            double? surfaceTopY = CraneCollisionService.FindDescendingStopSurface(
                boat.World,
                hx,
                hz,
                prevBottomY,
                proposedBottomY,
                sampleExtent,
                boat.Pos.Dimension,
                State.LatchedEntityId);

            if (surfaceTopY.HasValue)
            {
                float clampedDepth = CraneKinematics.ClampCableDepthToSurface(
                    pivot.Y,
                    prevCable,
                    proposedCable,
                    assemblyOffset,
                    surfaceTopY,
                    Envelope);

                if (clampedDepth < proposedCable - 1e-4f)
                {
                    clampedByGround = true;
                }
                State.CableDepth = clampedDepth;
            }
        }

        bool hitMaxDepth = proposedCable > prevCable
            && prevCable < Envelope.MaxCableDepth - 1e-4f
            && State.CableDepth >= Envelope.MaxCableDepth - 1e-4f;

        if ((clampedByGround || hitMaxDepth) && wasCableDescending && boat.World != null)
        {
            TryGetHookWorldPos(out double hx, out double hy, out double hz);
            bool postSubmerged = loadSubmerged || IsLoadSubmerged();

            AssetLocation stopSound = latchedCage?.IsDivingBell == true
                ? (postSubmerged ? SoundDeepBell : SoundGroundMetal)
                : SoundGroundWood;

            boat.World.PlaySoundAt(stopSound, hx, hy, hz, null, true, 18f, 0.75f);
            wasCableDescending = false;
        }
        else if (State.CableDepth > prevCable + 1e-5f)
        {
            wasCableDescending = true;
        }
        else if (proposedCable <= prevCable)
        {
            wasCableDescending = false;
        }

        if (latchedCage != null)
        {
            SyncLatchedEntityServer(latchedCage);
        }

        bool changed = Math.Abs(State.Yaw - prevYaw) > 1e-6f
            || Math.Abs(State.TrolleyOffset - prevTrolley) > 1e-6f
            || Math.Abs(State.CableDepth - prevCable) > 1e-6f;

        if (changed)
        {
            if (State.HasAnyPayload && creakCooldown <= 0f && boat.World != null)
            {
                boat.World.PlaySoundAt(SoundWoodCreak, pivot.X, pivot.Y, pivot.Z, null, true, 12f, 0.4f);
                creakCooldown = 2.2f;
            }

            stateSaveAccum += dt;
            if (stateSaveAccum >= 0.75f)
            {
                stateSaveAccum = 0f;
                SaveToStack();
            }
        }

        return changed;
    }

    public bool TryToggleLatch(IServerPlayer? player, out string? feedbackCode)
    {
        if (!IsSailFurled)
        {
            feedbackCode = "davit-error-furl-sail";
            return false;
        }

        if (!CargoTransferService.TryCraneToggleLatch(this, player, out feedbackCode))
        {
            if (feedbackCode == CranePayloadService.ErrorInvalidPayload && !State.HasLatchedEntity && !State.HasPayload)
            {
                SaveToStack();
                SyncState();
            }
            return false;
        }

        EntityHoistCage? latched = ResolveLatchedCage();
        if (latched != null && latched.IsDivingBell && !IsCounterweighted && player != null)
        {
            player.SendLocalisedMessage(GlobalConstants.GeneralChatGroup, ModConstants.ModId + ":davit-tip-prowanchor");
        }

        SaveToStack();
        SyncState();
        return true;
    }

    public EntityHoistCage? ResolveLatchedCage()
    {
        if (!State.HasLatchedEntity || boat.World == null) return null;
        if (boat.World.GetEntityById(State.LatchedEntityId) is EntityHoistCage cage)
        {
            if (!cage.Alive)
            {
                State.LatchedEntityId = 0;
                return null;
            }
            return cage;
        }
        return null;
    }

    private void SyncLatchedEntityServer(EntityHoistCage cage)
    {
        if (!TryGetHookWorldPos(out double hx, out double hy, out double hz)) return;
        float worldYaw = CraneKinematics.NormalizeYaw(BaseWorldYaw + State.Yaw);
        float cageYaw = CraneKinematics.ComputeRotatedPayloadYaw(
            State.LatchedEntityOriginalYaw,
            State.LatchedEntityPickupJibYaw,
            worldYaw);

        cage.SyncFromCraneServer(hx, hy, hz, cageYaw);
    }

    public void ClearLatchedEntity(long entityId)
    {
        if (State.LatchedEntityId != entityId) return;
        State.LatchedEntityId = 0;
        SaveToStack();
        SyncState();
    }

    public void SyncState()
    {
        if (boat.Api is ICoreServerAPI sapi)
        {
            sapi.ModLoader.GetModSystem<MechanicaModSystem>()?.CraneNetwork.BroadcastState(this);
        }
    }

    public void ApplyServerState(
        float yaw,
        float trolleyOffset,
        float cableDepth,
        CranePayloadData? payload,
        string? counterweightCode,
        long latchedEntityId,
        float latchedEntityOrigYaw,
        float latchedEntityPickupJibYaw)
    {
        State.Yaw = CraneKinematics.NormalizeYaw(yaw);
        State.TrolleyOffset = CraneKinematics.ClampTrolley(trolleyOffset, Envelope);
        State.CableDepth = CraneKinematics.ClampCableDepth(cableDepth, Envelope);
        State.Payload = payload;
        State.CounterweightCode = string.IsNullOrEmpty(counterweightCode) ? null : counterweightCode;
        State.LatchedEntityId = latchedEntityId;
        State.LatchedEntityOriginalYaw = CraneKinematics.NormalizeYaw(latchedEntityOrigYaw);
        State.LatchedEntityPickupJibYaw = CraneKinematics.NormalizeYaw(latchedEntityPickupJibYaw);
    }
}

/// <summary>
/// Attached to vanilla EntityBoat (via patches/boat-sailed.json) to host Stage-2 Sailboat Davit Fixtures,
/// check prow Boat Anchor counterweights, enforce sail-furling locks, and drive client rendering.
/// </summary>
public sealed class EntityBehaviorSailboatDavit : EntityBehavior, ISailboatDavitHostProvider, ISailboatDavitClientReceiver
{
    private readonly Dictionary<int, SailboatDavitInstance> hosts = new();
    private DavitCraneRenderer? clientRenderer;
    private float refreshAccum;

    public IReadOnlyDictionary<int, SailboatDavitInstance> Hosts => hosts;

    public static bool IsSailFurled(EntityBoat? boat)
    {
        return boat == null || boat.WatchedAttributes.GetInt("sailPosition", 0) == 0;
    }

    public bool IsAnyDavitExtended()
    {
        foreach (SailboatDavitInstance inst in hosts.Values)
        {
            if (inst.IsExtendedForSailLock) return true;
        }
        return false;
    }

    public EntityBehaviorSailboatDavit(Entity entity) : base(entity)
    {
    }

    public override string PropertyName() => ModConstants.SailboatDavitBehaviorName;

    public override void AfterInitialized(bool onFirstSpawn)
    {
        base.AfterInitialized(onFirstSpawn);
        entity.WatchedAttributes.RegisterModifiedListener("wearablesInv", RefreshHosts);
        RefreshHosts();

        if (entity.Api is ICoreClientAPI capi && entity is EntityBoat boat)
        {
            clientRenderer ??= new DavitCraneRenderer(capi, boat, this);
        }
    }

    public override void ToBytes(bool forClient)
    {
        foreach (SailboatDavitInstance inst in hosts.Values)
        {
            inst.SaveToStack();
        }
        base.ToBytes(forClient);
    }

    public void RefreshHosts()
    {
        if (entity is not EntityBoat boat || !boat.Alive) return;
        EntityBehaviorRideableAccessories? acc = boat.GetBehavior<EntityBehaviorRideableAccessories>();
        WearableSlotConfig[]? configs = CarrierSlotService.GetWearableSlotConfigs(boat);
        if (acc == null || configs == null) return;

        int count = Math.Min(acc.Inventory.Count, configs.Length);
        var activeSlots = new HashSet<int>();

        for (int i = 0; i < count; i++)
        {
            ItemSlot slot = acc.Inventory[i];
            if (!slot.Empty && slot.Itemstack?.Collectible is ItemSailboatDavit davitItem && davitItem.Stage >= 2)
            {
                activeSlots.Add(i);

                // Ensure the Stage-2 winch seat is registered on EntityBehaviorSeatable on both server & client.
                if (FindSeatForSlot(i) == null)
                {
                    SeatConfig? seatCfg = slot.Itemstack.ItemAttributes?["attachableToEntity"]?["seatConfig"]?.AsObject<SeatConfig>();
                    var ivsm = boat.GetInterface<IVariableSeatsMountable>();
                    if (seatCfg != null && ivsm != null)
                    {
                        seatCfg.SeatId = "attachableseat-" + i;
                        seatCfg.APName = configs[i].AttachmentPointCode;
                        ivsm.RegisterSeat(seatCfg);
                    }
                }

                if (!hosts.ContainsKey(i))
                {
                    hosts[i] = new SailboatDavitInstance(boat, this, i, configs[i].AttachmentPointCode, slot.Itemstack);
                    clientRenderer?.NotifyPayloadChanged();
                }
            }
        }

        var toRemove = new List<int>();
        foreach (int existingSlot in hosts.Keys)
        {
            if (!activeSlots.Contains(existingSlot))
            {
                toRemove.Add(existingSlot);
            }
        }
        foreach (int rem in toRemove)
        {
            CleanupSlotOnDespawn(rem, destructive: true);
            hosts.Remove(rem);
            clientRenderer?.RemoveSlotPose(rem);

            ItemSlot? remSlot = rem >= 0 && rem < acc.Inventory.Count ? acc.Inventory[rem] : null;
            bool hasSeatAttr = remSlot?.Itemstack?.ItemAttributes?["attachableToEntity"]?["seatConfig"]?.Exists == true;
            if (remSlot == null || remSlot.Empty || !hasSeatAttr)
            {
                boat.GetInterface<IVariableSeatsMountable>()?.RemoveSeat("attachableseat-" + rem);
            }
        }
    }

    public SailboatDavitInstance? GetDavitInstance(int slotIndex)
    {
        return hosts.TryGetValue(slotIndex, out SailboatDavitInstance? inst) ? inst : null;
    }

    public ICraneHost? GetDavitHost(int slotIndex) => GetDavitInstance(slotIndex);

    public ICraneHost? GetDavitHostForSeat(IMountableSeat? seat)
    {
        if (seat == null || string.IsNullOrEmpty(seat.SeatId)) return null;
        if (!seat.SeatId.StartsWith("attachableseat-", StringComparison.Ordinal)) return null;
        if (!int.TryParse(seat.SeatId.AsSpan("attachableseat-".Length), out int slotIdx)) return null;

        return GetDavitInstance(slotIdx);
    }

    public IMountableSeat? FindSeatForSlot(int slotIndex)
    {
        EntityBehaviorSeatable? seatable = entity.GetBehavior<EntityBehaviorSeatable>();
        if (seatable?.Seats == null) return null;

        string targetId = "attachableseat-" + slotIndex;
        for (int i = 0; i < seatable.Seats.Length; i++)
        {
            if (seatable.Seats[i].SeatId == targetId)
            {
                return seatable.Seats[i];
            }
        }
        return null;
    }

    public bool HasProwAnchor()
    {
        EntityBehaviorRideableAccessories? acc = entity.GetBehavior<EntityBehaviorRideableAccessories>();
        if (acc == null || acc.Inventory.Count == 0) return false;

        // Slot 0 on boat-sailed.json is "Left Prow Storage" (LProwAP).
        ItemSlot prowSlot = acc.Inventory[0];
        if (!prowSlot.Empty && prowSlot.Itemstack?.Collectible?.Code is AssetLocation code)
        {
            return code.Domain == "game" && code.PathStartsWith("anchor-");
        }
        return false;
    }

    public override void OnGameTick(float deltaTime)
    {
        base.OnGameTick(deltaTime);

        refreshAccum += deltaTime;
        if (refreshAccum >= 0.5f)
        {
            refreshAccum = 0f;
            RefreshHosts();
        }

        if (entity is not EntityBoat boat) return;

        if (entity.World?.Side == EnumAppSide.Server)
        {
            foreach (SailboatDavitInstance inst in hosts.Values)
            {
                if (inst.StepServerSimulation(deltaTime))
                {
                    inst.SyncState();
                }
            }
        }
    }

    public void CleanupSlotOnDespawn(int slotIndex, bool destructive = true)
    {
        if (!hosts.TryGetValue(slotIndex, out SailboatDavitInstance? inst)) return;
        if (!destructive) return;

        if (entity.World?.Side == EnumAppSide.Server)
        {
            inst.ResolveLatchedCage()?.DetachFromCrane();
            inst.State.LatchedEntityId = 0;

            if (inst.State.HasPayload && inst.State.Payload != null)
            {
                CranePayloadService.DropOrSpawnFailedPayload(entity.World, entity.Pos.XYZ, inst.State.Payload);
                inst.State.Payload = null;
            }
        }
    }

    public override void OnEntityDespawn(EntityDespawnData despawn)
    {
        bool destructive = despawn?.Reason != EnumDespawnReason.Unload;
        foreach (int slotIndex in new List<int>(hosts.Keys))
        {
            CleanupSlotOnDespawn(slotIndex, destructive);
        }

        clientRenderer?.Dispose();
        clientRenderer = null;
        base.OnEntityDespawn(despawn!);
    }

    /// <summary>
    /// Checks whether a world-space interaction hit lies within the 1x1x1 slot selection box centered at
    /// <paramref name="slotCenter"/> (with wave-rocking and pose-lag margin).
    /// </summary>
    public static bool IsHitNearSlotBox(Vec3d hitWorld, Vec3d slotCenter, Vec3d slotBase)
    {
        double dx = hitWorld.X - slotCenter.X;
        double dz = hitWorld.Z - slotCenter.Z;
        double horizDistSq = dx * dx + dz * dz;
        return horizDistSq <= 0.95 * 0.95
            && hitWorld.Y >= slotBase.Y - 0.45
            && hitWorld.Y <= slotBase.Y + 1.55;
    }

    public static bool TryResolveDavitSlot(
        EntityBoat boat,
        EntitySelection? entitySel,
        out int slotIndex,
        out ItemSailboatDavit? davitItem,
        out ItemSlot? slot)
    {
        slotIndex = -1;
        davitItem = null;
        slot = null;
        if (boat == null || entitySel == null) return false;

        if (entitySel.SelectionBoxIndex > 0)
        {
            return TryResolveDavitSlot(boat, entitySel.SelectionBoxIndex, out slotIndex, out davitItem, out slot);
        }

        // VS 1.22.7 ServerSystemInventory.HandleHandInteraction leaves EntitySelection.SelectionBoxIndex == 0
        // and only forwards EntitySelection.HitPosition (offset from entity.Pos.XYZ).
        if (boat.World?.Side == EnumAppSide.Server && entitySel.HitPosition != null)
        {
            EntityBehaviorRideableAccessories? acc = boat.GetBehavior<EntityBehaviorRideableAccessories>();
            WearableSlotConfig[]? configs = CarrierSlotService.GetWearableSlotConfigs(boat);
            if (acc == null || configs == null) return false;

            Vec3d hitWorld = boat.Pos.XYZ.AddCopy(entitySel.HitPosition);
            int count = Math.Min(acc.Inventory.Count, configs.Length);
            for (int i = 0; i < count; i++)
            {
                ItemSlot candidate = acc.Inventory[i];
                if (candidate.Empty || candidate.Itemstack?.Collectible is not ItemSailboatDavit item) continue;

                if (CarrierSlotService.TryGetSlotWorldPosition(boat, configs[i].AttachmentPointCode, out Vec3d slotCenter, out Vec3d slotBase)
                    && IsHitNearSlotBox(hitWorld, slotCenter, slotBase))
                {
                    slotIndex = i;
                    davitItem = item;
                    slot = candidate;
                    return true;
                }
            }
        }

        return false;
    }

    public static bool TryResolveDavitSlot(
        EntityBoat boat,
        int selectionBoxIndex,
        out int slotIndex,
        out ItemSailboatDavit? davitItem,
        out ItemSlot? slot)
    {
        slotIndex = -1;
        davitItem = null;
        slot = null;
        if (boat == null || selectionBoxIndex <= 0) return false;

        EntityBehaviorRideableAccessories? acc = boat.GetBehavior<EntityBehaviorRideableAccessories>();
        if (acc == null) return false;

        EntityBehaviorSelectionBoxes? selBoxes = boat.GetBehavior<EntityBehaviorSelectionBoxes>();
        int boxIdx = selectionBoxIndex - 1;
        if (selBoxes?.selectionBoxes != null && boxIdx >= 0 && boxIdx < selBoxes.selectionBoxes.Length)
        {
            slotIndex = acc.GetSlotIndexFromSelectionBoxIndex(boxIdx);
        }
        else if (selBoxes?.selectionBoxes == null || selBoxes.selectionBoxes.Length == 0)
        {
            slotIndex = boxIdx;
        }
        if (slotIndex < 0 || slotIndex >= acc.Inventory.Count) return false;

        slot = acc.Inventory[slotIndex];
        if (slot.Empty || slot.Itemstack?.Collectible is not ItemSailboatDavit item) return false;

        davitItem = item;
        return true;
    }

    private bool TryGetHoveredDavitSlot(
        int selectionBoxIndex,
        out int slotIndex,
        out ItemSailboatDavit? davitItem,
        out ItemSlot? slot)
    {
        if (entity is not EntityBoat boat)
        {
            slotIndex = -1;
            davitItem = null;
            slot = null;
            return false;
        }
        return TryResolveDavitSlot(boat, selectionBoxIndex, out slotIndex, out davitItem, out slot);
    }

    public override WorldInteraction[]? GetInteractionHelp(
        IClientWorldAccessor world,
        EntitySelection es,
        IClientPlayer player,
        ref EnumHandling handled)
    {
        if (es == null)
        {
            return base.GetInteractionHelp(world, es!, player, ref handled);
        }

        if (!TryGetHoveredDavitSlot(es.SelectionBoxIndex, out int slotIndex, out ItemSailboatDavit? davitItem, out _)
            || davitItem == null)
        {
            if (es.Entity == entity
                && CarrierSlotService.TryResolveAttachableSlot(entity, es.SelectionBoxIndex, out _, out ItemSlot? cargoSlot, out _)
                && cargoSlot != null
                && !cargoSlot.Empty)
            {
                WorldInteraction[]? stowedWis = CargoFixBridge.TryGetStowedInteractionHelp(
                    world,
                    cargoSlot,
                    includeDetachWhenEmpty: true);
                if (stowedWis != null)
                {
                    handled = EnumHandling.PreventSubsequent;
                    return stowedWis;
                }
            }
            return base.GetInteractionHelp(world, es, player, ref handled);
        }

        handled = EnumHandling.PreventSubsequent;
        var list = new List<WorldInteraction>();
        bool isCreative = player?.WorldData?.CurrentGameMode == EnumGameMode.Creative;

        if (davitItem.Stage == 0)
        {
            ItemStack[] plankStacks = GetCachedDavitPlankStacks(world.Api, 4);
            ItemStack[] plateStacks = GetCachedDavitMetalPlateStacks(world.Api, 1);
            list.Add(new WorldInteraction
            {
                ActionLangCode = ModConstants.ModId + ":entityhelp-davit-build-mast",
                Itemstacks = plankStacks,
                GetMatchingStacks = (wi, bs, esSel) => plankStacks,
                MouseButton = EnumMouseButton.Right
            });
            list.Add(new WorldInteraction
            {
                ActionLangCode = ModConstants.ModId + ":entityhelp-davit-build-mast",
                Itemstacks = plateStacks,
                GetMatchingStacks = (wi, bs, esSel) => plateStacks,
                MouseButton = EnumMouseButton.Right
            });
            list.Add(new WorldInteraction
            {
                ActionLangCode = "attachableentity-detach",
                HotKeyCode = "ctrl",
                RequireFreeHand = true,
                MouseButton = EnumMouseButton.Right
            });
            if (isCreative)
            {
                list.Add(new WorldInteraction
                {
                    ActionLangCode = ModConstants.ModId + ":entityhelp-construction-creative",
                    HotKeyCode = "ctrl",
                    MouseButton = EnumMouseButton.Right
                });
            }
        }
        else if (davitItem.Stage == 1)
        {
            ItemStack[] plankStacks = GetCachedDavitPlankStacks(world.Api, 2);
            ItemStack[] plateStacks = GetCachedDavitMetalPlateStacks(world.Api, 1);
            ItemStack[] ropeStacks = GetCachedDavitRopeStacks(world.Api, 4);
            ItemStack[] sawStacks = GetCachedSawStacks(world.Api);
            list.Add(new WorldInteraction
            {
                ActionLangCode = ModConstants.ModId + ":entityhelp-davit-build-jib",
                Itemstacks = plankStacks,
                GetMatchingStacks = (wi, bs, esSel) => plankStacks,
                MouseButton = EnumMouseButton.Right
            });
            list.Add(new WorldInteraction
            {
                ActionLangCode = ModConstants.ModId + ":entityhelp-davit-build-jib",
                Itemstacks = plateStacks,
                GetMatchingStacks = (wi, bs, esSel) => plateStacks,
                MouseButton = EnumMouseButton.Right
            });
            list.Add(new WorldInteraction
            {
                ActionLangCode = ModConstants.ModId + ":entityhelp-davit-build-jib",
                Itemstacks = ropeStacks,
                GetMatchingStacks = (wi, bs, esSel) => ropeStacks,
                MouseButton = EnumMouseButton.Right
            });
            list.Add(new WorldInteraction
            {
                ActionLangCode = ModConstants.ModId + ":entityhelp-davit-saw",
                Itemstacks = sawStacks,
                GetMatchingStacks = (wi, bs, esSel) => sawStacks,
                MouseButton = EnumMouseButton.Right
            });
            if (isCreative)
            {
                list.Add(new WorldInteraction
                {
                    ActionLangCode = ModConstants.ModId + ":entityhelp-construction-creative",
                    HotKeyCode = "ctrl",
                    MouseButton = EnumMouseButton.Right
                });
            }
        }
        else
        {
            SailboatDavitInstance? host = GetDavitInstance(slotIndex);
            IMountableSeat? seat = FindSeatForSlot(slotIndex);
            if (seat == null || seat.Passenger == null)
            {
                list.Add(new WorldInteraction
                {
                    ActionLangCode = ModConstants.ModId + ":entityhelp-davit-operate",
                    MouseButton = EnumMouseButton.Right
                });

                if (host == null || !host.State.HasAnyPayload)
                {
                    ItemStack[] sawStacks = GetCachedSawStacks(world.Api);
                    list.Add(new WorldInteraction
                    {
                        ActionLangCode = ModConstants.ModId + ":entityhelp-davit-saw",
                        Itemstacks = sawStacks,
                        GetMatchingStacks = (wi, bs, esSel) => sawStacks,
                        MouseButton = EnumMouseButton.Right
                    });
                }
            }
        }

        return list.ToArray();
    }

    public override void GetInfoText(StringBuilder infotext)
    {
        base.GetInfoText(infotext);

        if (entity.Api is not ICoreClientAPI capi) return;
        EntitySelection? sel = capi.World?.Player?.CurrentEntitySelection;
        if (sel == null || sel.Entity != entity) return;
        if (!TryGetHoveredDavitSlot(sel.SelectionBoxIndex, out int slotIndex, out ItemSailboatDavit? davitItem, out _)
            || davitItem == null)
        {
            if (CarrierSlotService.TryResolveAttachableSlot(entity, sel.SelectionBoxIndex, out _, out ItemSlot? cargoSlot, out _)
                && cargoSlot != null
                && !cargoSlot.Empty
                && cargoSlot.Itemstack?.Block is BlockBarrel)
            {
                CargoFixBridge.AppendBarrelInfoText(entity.Api, capi.World, cargoSlot.Itemstack, infotext);
            }
            return;
        }

        if (davitItem.Stage == 0)
        {
            infotext.AppendLine(Lang.Get(ModConstants.ModId + ":davit-info-stage", 0, 2));
            infotext.AppendLine(Lang.Get(ModConstants.ModId + ":davit-next-1"));
            return;
        }

        if (davitItem.Stage == 1)
        {
            infotext.AppendLine(Lang.Get(ModConstants.ModId + ":davit-info-stage", 1, 2));
            infotext.AppendLine(Lang.Get(ModConstants.ModId + ":davit-next-2"));
            return;
        }

        infotext.AppendLine(Lang.Get(ModConstants.ModId + ":item-sailboatdavit-stage2"));
        SailboatDavitInstance? inst = GetDavitInstance(slotIndex);
        if (inst != null && capi.World != null)
        {
            if (inst.State.HasPayload && inst.State.Payload != null)
            {
                Block? payloadBlock = capi.World.GetBlock(new AssetLocation(inst.State.Payload.BlockCode));
                string payloadName = payloadBlock?.GetPlacedBlockName(capi.World, entity.Pos.AsBlockPos) ?? inst.State.Payload.BlockCode;
                infotext.AppendLine(Lang.Get(ModConstants.ModId + ":crane-info-carrying", payloadName));
            }
            else if (inst.State.HasLatchedEntity)
            {
                Entity? latched = capi.World.GetEntityById(inst.State.LatchedEntityId);
                string latchedName = latched?.GetName() ?? Lang.Get(ModConstants.ModId + ":item-hoistcage-elevator");
                infotext.AppendLine(Lang.Get(ModConstants.ModId + ":crane-info-carrying", latchedName));
            }
        }

        infotext.AppendLine(Lang.Get(ModConstants.ModId + (HasProwAnchor() ? ":davit-info-anchor-ready" : ":davit-info-anchor-none")));

        if (entity is EntityBoat b && !IsSailFurled(b))
        {
            infotext.AppendLine(Lang.Get(ModConstants.ModId + ":davit-info-sail-unfurled"));
        }
    }

    private static ItemStack[] GetCachedDavitPlankStacks(ICoreAPI api, int qty)
    {
        string key = $"mechanica-interactionhelp-davit-planks-{qty}";
        return ObjectCacheUtil.GetOrCreate(api, key, () =>
        {
            var list = new List<ItemStack>();
            foreach (CollectibleObject obj in api.World.Collectibles)
            {
                AssetLocation? code = obj?.Code;
                if (code == null || code.Domain != "game") continue;

                if (code.Path.StartsWith("plank-", StringComparison.Ordinal))
                {
                    list.Add(new ItemStack(obj, qty));
                    if (list.Count >= 12) break;
                }
            }

            return list.ToArray();
        });
    }

    private static ItemStack[] GetCachedDavitMetalPlateStacks(ICoreAPI api, int qty)
    {
        string key = $"mechanica-interactionhelp-davit-plates-{qty}";
        return ObjectCacheUtil.GetOrCreate(api, key, () =>
        {
            var list = new List<ItemStack>();
            foreach (CollectibleObject obj in api.World.Collectibles)
            {
                AssetLocation? code = obj?.Code;
                if (code == null || code.Domain != "game") continue;

                if (ItemSailboatDavit.IsValidMetalPlate(code))
                {
                    list.Add(new ItemStack(obj, qty));
                }
            }

            return list.ToArray();
        });
    }

    private static ItemStack[] GetCachedDavitRopeStacks(ICoreAPI api, int qty)
    {
        string key = $"mechanica-interactionhelp-davit-rope-{qty}";
        return ObjectCacheUtil.GetOrCreate(api, key, () =>
        {
            Item? rope = api.World.GetItem(new AssetLocation("game:rope"));
            return rope != null ? new[] { new ItemStack(rope, qty) } : Array.Empty<ItemStack>();
        });
    }

    private static ItemStack[] GetCachedSawStacks(ICoreAPI api)
    {
        return ObjectCacheUtil.GetOrCreate(api, "mechanica-interactionhelp-davit-saws", () =>
        {
            var list = new List<ItemStack>();
            foreach (CollectibleObject obj in api.World.Collectibles)
            {
                if (obj?.Code == null) continue;
                if (obj.Tool == EnumTool.Saw || obj.Code.Path.StartsWith("saw-", StringComparison.Ordinal))
                {
                    list.Add(new ItemStack(obj, 1));
                }
            }
            return list.ToArray();
        });
    }

    public void ApplyDavitServerState(
        int slotIndex,
        float yaw,
        float trolleyOffset,
        float cableDepth,
        CranePayloadData? payload,
        string? counterweightCode,
        long latchedEntityId,
        float latchedEntityOrigYaw,
        float latchedEntityPickupJibYaw)
    {
        RefreshHosts();
        if (hosts.TryGetValue(slotIndex, out SailboatDavitInstance? inst))
        {
            inst.ApplyServerState(
                yaw,
                trolleyOffset,
                cableDepth,
                payload,
                counterweightCode,
                latchedEntityId,
                latchedEntityOrigYaw,
                latchedEntityPickupJibYaw);
            clientRenderer?.NotifyPayloadChanged();
        }
    }
}
