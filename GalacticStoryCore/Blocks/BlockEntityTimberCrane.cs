using System;
using System.Text;
using GalacticStoryCore.Client;
using GalacticStoryCore.Core;
using GalacticStoryCore.Entities;
using GalacticStoryCore.Network;
using GalacticStoryCore.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace GalacticStoryCore.Blocks;

/// <summary>
/// BlockEntity host for the Milestone 1 Tier 1 Pivoting Timber Derrick Crane.
/// Implements ICraneHost, IMountable, and IMountableSeat.
/// </summary>
public class BlockEntityTimberCrane : BlockEntity, ICraneHost, IMountable, IMountableSeat
{
    private static readonly Vec3f LocalEyeOffset = new(0f, 1.5f, 0f);
    private static readonly AssetLocation SoundGroundWood = new("game:sounds/block/wood-tool");
    private static readonly AssetLocation SoundGroundMetal = new("game:sounds/block/heavymetal-hit");
    private static readonly AssetLocation SoundDeepBell = new("game:sounds/effect/deepbell");
    private static readonly AssetLocation SoundWoodCreak = new("game:sounds/block/creak/woodcreak_1");

    private readonly EntityControls controls = new();
    private readonly EntityPos seatPos = new();
    private readonly Vec3d anchorWorldPos = new();

    private long serverTickListenerId;
    private long mountedByEntityId;
    private string? mountedByPlayerUid;
    private bool blockRemoved;
    private bool wasCableDescending;
    private float creakCooldown;
    private CraneRenderer? renderer;

    public CraneState State { get; } = new();
    public CraneInputState ActiveInput { get; } = new();
    public EntityAgent? MountedBy { get; private set; }

    public BlockPos AnchorPos => Pos;
    public Vec3d AnchorWorldPos => anchorWorldPos.Set(Pos.X, Pos.InternalY, Pos.Z);
    public IWorldAccessor? World => Api?.World;
    public Entity? Controller => MountedBy;

    // IMountable & IMountableSeat
    public IMountableSeat[] Seats => new IMountableSeat[] { this };
    public EntityPos Position => SeatPosition;
    public double StepPitch => 0.0;
    public Entity? OnEntity => null;
    public EntityControls? ControllingControls => MountedBy != null ? controls : null;
    public IMountable MountSupplier => this;
    public Entity? Passenger => MountedBy;
    public Entity? Entity => null;
    public bool CanControl => true;
    public EnumMountAngleMode AngleMode => EnumMountAngleMode.Unaffected;
    public AnimationMetaData? SuggestedAnimation => null;
    public bool SkipIdleAnimation => false;
    public float FpHandPitchFollow => 1f;
    public Vec3f LocalEyePos => LocalEyeOffset;
    public Matrixf? RenderTransform => null;
    public EntityControls Controls => controls;
    public string SeatId { get => "crane-winch-0"; set { } }
    public SeatConfig? Config { get => null; set { } }
    public long PassengerEntityIdForInit { get => mountedByEntityId; set => mountedByEntityId = value; }
    public bool DoTeleportOnUnmount { get; set; } = true;

    public EntityPos SeatPosition
    {
        get
        {
            float baseAngle = GetBaseFacingAngleRad();
            float sin = MathF.Sin(baseAngle);
            float cos = MathF.Cos(baseAngle);
            const double lx = -0.9;
            const double lz = -0.9;
            double wx = lx * cos + lz * sin;
            double wz = -lx * sin + lz * cos;

            seatPos.SetPos(Pos);
            seatPos.Add(0.5 + wx, 0.05, 0.5 + wz);
            return seatPos;
        }
    }

    private float GetBaseFacingAngleRad()
    {
        string? dir = Block?.Variant?["horizontalorientation"];
        return dir switch
        {
            "east" => 1.5f * MathF.PI,
            "south" => MathF.PI,
            "west" => 0.5f * MathF.PI,
            _ => 0f
        };
    }

    public override void OnBlockPlaced(ItemStack? byItemStack = null)
    {
        base.OnBlockPlaced(byItemStack);
        State.Yaw = CraneKinematics.NormalizeYaw(GetBaseFacingAngleRad());
    }

    public bool AnyMounted() => MountedBy != null;

    public static IMountableSeat? GetMountable(IWorldAccessor world, TreeAttribute tree)
    {
        var pos = new BlockPos(tree.GetInt("posx"), tree.GetInt("posy"), tree.GetInt("posz"), tree.GetInt("dim", 0));
        return world.BlockAccessor.GetBlockEntity(pos) as BlockEntityTimberCrane;
    }

    public override void Initialize(ICoreAPI api)
    {
        base.Initialize(api);

        controls.OnAction = OnSeatControls;

        if (api.Side == EnumAppSide.Server)
        {
            serverTickListenerId = RegisterGameTickListener(OnServerTick, 50);
        }
        else if (api is ICoreClientAPI capi)
        {
            renderer = new CraneRenderer(capi, this);
        }

        if (MountedBy == null && (mountedByEntityId != 0 || mountedByPlayerUid != null))
        {
            EntityAgent? entity = mountedByPlayerUid != null
                ? api.World.PlayerByUid(mountedByPlayerUid)?.Entity
                : api.World.GetEntityById(mountedByEntityId) as EntityAgent;

            if (entity?.SidedProperties != null)
            {
                entity.TryMount(this);
            }
        }
    }

    private void OnSeatControls(EnumEntityAction action, bool on, ref EnumHandling handled)
    {
        if (action == EnumEntityAction.Sneak && on)
        {
            MountedBy?.TryUnmount();
            controls.StopAllMovement();
            handled = EnumHandling.PassThrough;
        }
    }

    private void OnServerTick(float dt)
    {
        if (MountedBy == null && !State.HasLatchedEntity) return;

        if (StepServerSimulation(dt))
        {
            MarkDirty(false);
            SyncState();
        }
    }

    /// <summary>
    /// Checks whether the currently suspended hook, container, cage, or diving bell is inside liquid.
    /// </summary>
    public bool IsLoadSubmerged()
    {
        if (Api?.World?.BlockAccessor == null) return false;

        var (hx, hy, hz) = CraneKinematics.ComputeHookWorldPos(
            Pos.X, Pos.InternalY, Pos.Z,
            State.Yaw, State.TrolleyOffset, State.CableDepth);

        double probeY = State.HasLatchedEntity
            ? hy - 1.2
            : (State.HasPayload ? CraneKinematics.ComputeCarriedPayloadCenterY(hy) : hy - 0.15);

        var probePos = new BlockPos((int)Math.Floor(hx), (int)Math.Floor(probeY), (int)Math.Floor(hz), Pos.dimension);
        if (!Api.World.BlockAccessor.IsValidPos(probePos)) return false;

        Block block = Api.World.BlockAccessor.GetBlock(probePos, BlockLayersAccess.FluidOrSolid);
        return block != null && block.IsLiquid();
    }

    /// <summary>
    /// Adjusts trolley position from mouse-wheel notches, applying the 25% underwater drag rule if submerged.
    /// </summary>
    public bool ApplyTrolleyScrollDelta(float scrollNotches)
    {
        if (Math.Abs(scrollNotches) <= 1e-4f) return false;

        float scale = IsLoadSubmerged() ? CraneConfig.UnderwaterSpeedMultiplier : 1f;
        float prevTrolley = State.TrolleyOffset;
        State.TrolleyOffset = CraneKinematics.ClampTrolley(
            State.TrolleyOffset + scrollNotches * CraneConfig.TrolleyScrollStepBlocks * scale);

        if (Math.Abs(State.TrolleyOffset - prevTrolley) <= 1e-5f) return false;

        EntityHoistCage? latchedCage = ResolveLatchedCage();
        if (latchedCage != null)
        {
            SyncLatchedEntityServer(latchedCage);
        }

        MarkDirty(false);
        SyncState();
        return true;
    }

    /// <summary>
    /// Advances crane state for one server step (operator controls or solo hoist cage winch),
    /// applies 25% underwater drag to submerged loads, enforces downward surface collision,
    /// emits impact / deepbell / creak feedback, and keeps any latched cage/bell synchronized.
    /// </summary>
    public bool StepServerSimulation(float dt)
    {
        if (dt <= 0f) return false;

        EntityHoistCage? latchedCage = ResolveLatchedCage();
        bool operatorActive = MountedBy != null && ActiveInput.IsActive;
        bool soloWinchActive = latchedCage?.MountedBy != null
            && latchedCage.SoloClimbDir != 0
            && State.HasCounterweight
            && (MountedBy == null || ActiveInput.CableDir == 0);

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
            CraneKinematics.Step(State, ActiveInput, effectiveDt);
        }

        if (soloWinchActive && latchedCage != null)
        {
            CraneKinematics.StepSoloWinch(State, latchedCage.SoloClimbDir, effectiveDt);
        }

        float proposedCable = State.CableDepth;
        bool clampedByGround = false;

        if (proposedCable > prevCable && Api?.World != null)
        {
            var (hx, _, hz) = CraneKinematics.ComputeHookWorldPos(
                Pos.X, Pos.InternalY, Pos.Z,
                State.Yaw, State.TrolleyOffset, proposedCable);

            float assemblyOffset = CraneConfig.GetAssemblyBottomOffset(State.HasPayload, State.HasLatchedEntity);
            double sampleExtent = State.HasLatchedEntity
                ? CraneConfig.HoistCageCollisionSampleHalfExtent
                : (State.HasPayload ? 0.25 : 0.0);

            double prevBottomY = CraneKinematics.ComputeAssemblyBottomY(Pos.InternalY, prevCable, assemblyOffset);
            double proposedBottomY = CraneKinematics.ComputeAssemblyBottomY(Pos.InternalY, proposedCable, assemblyOffset);

            double? surfaceTopY = CraneCollisionService.FindGroundSurface(
                Api.World,
                hx,
                hz,
                prevBottomY,
                proposedBottomY,
                sampleExtent,
                Pos.dimension);

            if (surfaceTopY.HasValue)
            {
                float clampedDepth = CraneKinematics.ClampCableDepthToSurface(
                    Pos.InternalY,
                    prevCable,
                    proposedCable,
                    assemblyOffset,
                    surfaceTopY);

                if (clampedDepth < proposedCable - 1e-4f)
                {
                    clampedByGround = true;
                }
                State.CableDepth = clampedDepth;
            }
        }

        bool hitMaxDepth = proposedCable > prevCable
            && prevCable < CraneConfig.MaxCableDepth - 1e-4f
            && State.CableDepth >= CraneConfig.MaxCableDepth - 1e-4f;

        bool stoppedDescending = (clampedByGround || hitMaxDepth) && wasCableDescending;
        if (stoppedDescending && Api?.World != null)
        {
            var (hx, hy, hz) = CraneKinematics.ComputeHookWorldPos(
                Pos.X, Pos.InternalY, Pos.Z,
                State.Yaw, State.TrolleyOffset, State.CableDepth);
            bool postSubmerged = loadSubmerged || IsLoadSubmerged();

            AssetLocation stopSound;
            if (latchedCage?.IsDivingBell == true && postSubmerged)
            {
                stopSound = SoundDeepBell;
            }
            else if (latchedCage?.IsDivingBell == true)
            {
                stopSound = SoundGroundMetal;
            }
            else
            {
                stopSound = SoundGroundWood;
            }

            Api.World.PlaySoundAt(stopSound, hx, hy, hz, null, true, 18f, 0.75f);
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

        if (changed && State.HasAnyPayload && creakCooldown <= 0f && Api?.World != null)
        {
            Api.World.PlaySoundAt(SoundWoodCreak, Pos, 0, null, true, 12f, 0.4f);
            creakCooldown = 2.2f;
        }

        return changed;
    }

    public void SyncState()
    {
        if (Api is ICoreServerAPI sapi)
        {
            sapi.ModLoader.GetModSystem<GalacticStoryCoreModSystem>()?.CraneNetwork.BroadcastState(this);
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
        State.TrolleyOffset = CraneKinematics.ClampTrolley(trolleyOffset);
        State.CableDepth = CraneKinematics.ClampCableDepth(cableDepth);
        State.Payload = payload;
        State.CounterweightCode = string.IsNullOrEmpty(counterweightCode) ? null : counterweightCode;
        State.LatchedEntityId = latchedEntityId;
        State.LatchedEntityOriginalYaw = CraneKinematics.NormalizeYaw(latchedEntityOrigYaw);
        State.LatchedEntityPickupJibYaw = CraneKinematics.NormalizeYaw(latchedEntityPickupJibYaw);
        renderer?.NotifyPayloadChanged();
        renderer?.NotifyCounterweightChanged();
    }

    public bool TryAttachCounterweight(IPlayer byPlayer, ItemSlot slot)
    {
        if (slot?.Empty != false || slot.Itemstack?.Collectible?.Code == null || !BlockTimberCrane.IsBoatAnchor(slot)) return false;

        if (State.HasCounterweight)
        {
            if (byPlayer is IServerPlayer spDup)
            {
                spDup.SendIngameError("crane-counterweight-present", Lang.Get(ModConstants.ModId + ":crane-error-counterweight-present"));
            }
            return true;
        }

        string code = slot.Itemstack.Collectible.Code.ToString();
        if (Api?.Side == EnumAppSide.Server)
        {
            if (byPlayer.WorldData?.CurrentGameMode != EnumGameMode.Creative)
            {
                slot.TakeOut(1);
                slot.MarkDirty();
            }

            AttachCounterweight(code);
            Api.World.PlaySoundAt(new AssetLocation("game:sounds/effect/ropestretch"), Pos, 0, null, true, 12f, 0.9f);
        }

        return true;
    }

    public bool TryRemoveCounterweight(IPlayer byPlayer)
    {
        if (!State.HasCounterweight || AnyMounted()) return false;

        if (Api?.Side == EnumAppSide.Server)
        {
            string? code = DetachCounterweight();
            if (!string.IsNullOrEmpty(code) && byPlayer.WorldData?.CurrentGameMode != EnumGameMode.Creative)
            {
                Item? item = Api.World.GetItem(new AssetLocation(code));
                if (item != null)
                {
                    var stack = new ItemStack(item);
                    if (byPlayer.InventoryManager == null || !byPlayer.InventoryManager.TryGiveItemstack(stack, true))
                    {
                        Api.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(0.5, 0.5, 0.5));
                    }
                }
            }

            Api.World.PlaySoundAt(new AssetLocation("game:sounds/effect/latch"), Pos, 0, null, true, 12f, 0.9f);
        }

        return true;
    }

    public void AttachCounterweight(string itemCode)
    {
        State.CounterweightCode = itemCode;
        MarkDirty(true);
        SyncState();
        renderer?.NotifyCounterweightChanged();
    }

    public string? DetachCounterweight()
    {
        string? prev = State.CounterweightCode;
        if (string.IsNullOrEmpty(prev)) return null;

        State.CounterweightCode = null;
        MarkDirty(true);
        SyncState();
        renderer?.NotifyCounterweightChanged();
        return prev;
    }

    public void ClearLatchedEntity(long entityId)
    {
        if (State.LatchedEntityId != entityId) return;

        State.LatchedEntityId = 0;
        MarkDirty(true);
        SyncState();
    }

    public bool TryToggleLatch(IServerPlayer? player, out string? feedbackCode)
    {
        feedbackCode = null;
        if (Api is not ICoreServerAPI sapi) return false;

        var (hx, hy, hz) = CraneKinematics.ComputeHookWorldPos(
            Pos.X, Pos.InternalY, Pos.Z,
            State.Yaw, State.TrolleyOffset, State.CableDepth);

        if (!State.HasAnyPayload)
        {
            EntityHoistCage? targetCage = FindNearbyUnlatchedCage(sapi.World, hx, hy, hz);
            if (targetCage != null)
            {
                if (player != null && !sapi.World.Claims.TryAccess(player, targetCage.Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak))
                {
                    feedbackCode = CranePayloadService.ErrorClaim;
                    return false;
                }

                State.LatchedEntityId = targetCage.EntityId;
                State.LatchedEntityOriginalYaw = CraneKinematics.NormalizeYaw(targetCage.Pos.Yaw);
                State.LatchedEntityPickupJibYaw = State.Yaw;
                targetCage.AttachToCrane(Pos);

                float minClearDepth = CraneKinematics.ClampCableDepth(
                    (float)((Pos.InternalY + CraneConfig.JibPivotHeight)
                    - (targetCage.Pos.InternalY + 0.05 + CraneConfig.HoistCageAssemblyBottomOffset)));
                if (State.CableDepth > minClearDepth)
                {
                    State.CableDepth = minClearDepth;
                }

                SyncLatchedEntityServer(targetCage);
                sapi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/latch"), hx, hy, hz, null, true, 12f, 0.9f);
                MarkDirty(true);
                SyncState();
                return true;
            }

            var (bx, by, bz) = CraneKinematics.WorldToBlockCoords(hx, hy, hz);
            var hookCell = new BlockPos(bx, by, bz, Pos.dimension);

            BlockPos? targetPos = CranePayloadService.FindPickupTarget(sapi.World, hookCell);
            if (targetPos == null)
            {
                feedbackCode = CranePayloadService.ErrorNoTarget;
                return false;
            }

            if (!CranePayloadService.TryPickUp(sapi.World, sapi, player, targetPos, State.Yaw, out CranePayloadData? captured, out feedbackCode))
            {
                return false;
            }

            State.Payload = captured;

            // Lift cable slightly if needed so the newly hooked container clears its resting floor.
            float minClearPayloadDepth = CraneKinematics.ClampCableDepth(
                (float)((Pos.InternalY + CraneConfig.JibPivotHeight)
                - (targetPos.InternalY + 0.05 + CraneConfig.GetAssemblyBottomOffset(true))));
            if (State.CableDepth > minClearPayloadDepth)
            {
                State.CableDepth = minClearPayloadDepth;
            }

            MarkDirty(true);
            SyncState();
            return true;
        }
        else if (State.HasLatchedEntity)
        {
            EntityHoistCage? cage = ResolveLatchedCage();
            if (cage == null)
            {
                State.LatchedEntityId = 0;
                MarkDirty(true);
                SyncState();
                feedbackCode = CranePayloadService.ErrorInvalidPayload;
                return false;
            }

            double cageBottomY = CraneKinematics.ComputeLatchedCageBottomY(hy);
            double? supportTopY = FindCageSupportSurface(sapi.World, hx, cageBottomY, hz, Pos.dimension);
            if (!supportTopY.HasValue)
            {
                feedbackCode = CranePayloadService.ErrorNoSupport;
                return false;
            }

            if (player != null)
            {
                var checkPos = new BlockPos((int)Math.Floor(hx), (int)Math.Floor(supportTopY.Value), (int)Math.Floor(hz), Pos.dimension);
                if (!sapi.World.Claims.TryAccess(player, checkPos, EnumBlockAccessFlags.BuildOrBreak))
                {
                    feedbackCode = CranePayloadService.ErrorClaim;
                    return false;
                }
            }

            float placedYaw = CraneKinematics.ComputeRotatedPayloadYaw(
                State.LatchedEntityOriginalYaw,
                State.LatchedEntityPickupJibYaw,
                State.Yaw);

            cage.Pos.SetPos(hx, supportTopY.Value, hz);
            cage.Pos.Yaw = placedYaw;
            if (cage.MountedBy != null)
            {
                cage.MountedBy.Pos.SetPos(hx, supportTopY.Value + 0.14, hz);
            }

            cage.DetachFromCrane();
            State.LatchedEntityId = 0;
            sapi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/latch"), hx, hy, hz, null, true, 12f, 0.9f);
            MarkDirty(true);
            SyncState();
            return true;
        }
        else
        {
            CranePayloadData payload = State.Payload!;
            Block? payloadBlock = sapi.World.GetBlock(new AssetLocation(payload.BlockCode));
            if (payloadBlock == null || payloadBlock.Id == 0)
            {
                feedbackCode = CranePayloadService.ErrorInvalidPayload;
                return false;
            }

            double payloadCenterY = CraneKinematics.ComputeCarriedPayloadCenterY(hy);
            var (px, py, pz) = CraneKinematics.WorldToBlockCoords(hx, payloadCenterY, hz);
            var payloadCell = new BlockPos(px, py, pz, Pos.dimension);

            BlockPos placePos = CranePayloadService.ResolvePlacementTarget(sapi.World, payloadCell, payloadBlock);
            if (!CranePayloadService.TryPlace(sapi.World, sapi, player, placePos, payload, State.Yaw, out feedbackCode))
            {
                return false;
            }

            State.Payload = null;
            MarkDirty(true);
            SyncState();
            return true;
        }
    }

    private EntityHoistCage? ResolveLatchedCage()
    {
        if (!State.HasLatchedEntity || Api?.World == null) return null;

        if (Api.World.GetEntityById(State.LatchedEntityId) is EntityHoistCage cage)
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
        var (hx, hy, hz) = CraneKinematics.ComputeHookWorldPos(
            Pos.X, Pos.InternalY, Pos.Z,
            State.Yaw, State.TrolleyOffset, State.CableDepth);

        float worldYaw = CraneKinematics.ComputeRotatedPayloadYaw(
            State.LatchedEntityOriginalYaw,
            State.LatchedEntityPickupJibYaw,
            State.Yaw);

        cage.SyncFromCraneServer(hx, hy, hz, worldYaw);
    }

    private static EntityHoistCage? FindNearbyUnlatchedCage(IWorldAccessor world, double hx, double hy, double hz)
    {
        var searchCenter = new Vec3d(hx, hy - 1.1, hz);
        Entity[] candidates = world.GetEntitiesAround(
            searchCenter,
            1.4f,
            1.9f,
            e => e is EntityHoistCage c && c.Alive && !c.IsAttachedToCrane);

        EntityHoistCage? best = null;
        double bestDistSq = double.MaxValue;
        for (int i = 0; i < candidates.Length; i++)
        {
            if (candidates[i] is not EntityHoistCage cage) continue;

            double dx = cage.Pos.X - hx;
            double dy = (cage.Pos.InternalY + CraneConfig.HoistCageHeightBlocks) - hy;
            double dz = cage.Pos.Z - hz;
            double distSq = dx * dx + dy * dy + dz * dz;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = cage;
            }
        }

        return best;
    }

    private static double? FindCageSupportSurface(IWorldAccessor world, double worldX, double cageBottomY, double worldZ, int dimension)
    {
        return CraneCollisionService.FindGroundSurface(
            world,
            worldX,
            worldZ,
            cageBottomY + 0.15,
            cageBottomY - 1.1,
            0.35,
            dimension);
    }

    public void MountableToTreeAttributes(TreeAttribute tree)
    {
        tree.SetString("className", ModConstants.CraneMountableClass);
        tree.SetInt("posx", Pos.X);
        tree.SetInt("posy", Pos.InternalY);
        tree.SetInt("posz", Pos.Z);
        tree.SetInt("dim", Pos.dimension);
    }

    public bool CanMount(EntityAgent entityAgent) => !AnyMounted();

    public bool CanUnmount(EntityAgent entityAgent) => true;

    public void DidMount(EntityAgent entityAgent)
    {
        if (MountedBy != null && MountedBy != entityAgent)
        {
            entityAgent.TryUnmount();
            return;
        }

        if (MountedBy == entityAgent) return;

        MountedBy = entityAgent;
        mountedByEntityId = entityAgent.EntityId;
        mountedByPlayerUid = (entityAgent as EntityPlayer)?.PlayerUID;
        ActiveInput.Reset();
        MarkDirty(false);
    }

    public void DidUnmount(EntityAgent entityAgent)
    {
        MountedBy = null;
        mountedByEntityId = 0;
        mountedByPlayerUid = null;
        ActiveInput.Reset();

        if (!blockRemoved && DoTeleportOnUnmount && Api?.World != null)
        {
            TeleportToAdjacentSafeSpot(entityAgent);
        }

        MarkDirty(false);
    }

    private void TeleportToAdjacentSafeSpot(EntityAgent entityAgent)
    {
        IWorldAccessor world = Api.World;
        IBlockAccessor ba = world.BlockAccessor;

        foreach (BlockFacing facing in BlockFacing.HORIZONTALS)
        {
            Vec3d candidate = Pos.ToVec3d().AddCopy(facing).Add(0.5, 0.05, 0.5);
            Block below = ba.GetBlock(new BlockPos((int)candidate.X, Pos.InternalY - 1, (int)candidate.Z, Pos.dimension));
            if (below.SideSolid[BlockFacing.UP.Index]
                && !world.CollisionTester.IsColliding(ba, entityAgent.SelectionBox, candidate, false))
            {
                entityAgent.TeleportTo(candidate);
                return;
            }
        }
    }

    public override void OnBlockBroken(IPlayer? byPlayer = null)
    {
        if (Api?.Side == EnumAppSide.Server)
        {
            if (State.HasCounterweight && !string.IsNullOrEmpty(State.CounterweightCode)
                && byPlayer?.WorldData?.CurrentGameMode != EnumGameMode.Creative)
            {
                Item? item = Api.World.GetItem(new AssetLocation(State.CounterweightCode));
                if (item != null)
                {
                    Api.World.SpawnItemEntity(new ItemStack(item), Pos.ToVec3d().Add(0.5, 0.5, 0.5));
                }
            }

            State.CounterweightCode = null;
            ResolveLatchedCage()?.DetachFromCrane();
            State.LatchedEntityId = 0;
        }

        base.OnBlockBroken(byPlayer);
    }

    public override void OnBlockRemoved()
    {
        blockRemoved = true;
        MountedBy?.TryUnmount();

        if (Api?.Side == EnumAppSide.Server)
        {
            ResolveLatchedCage()?.DetachFromCrane();
        }

        if (serverTickListenerId != 0)
        {
            UnregisterGameTickListener(serverTickListenerId);
            serverTickListenerId = 0;
        }

        renderer?.Dispose();
        renderer = null;

        base.OnBlockRemoved();
    }

    public override void OnBlockUnloaded()
    {
        if (serverTickListenerId != 0)
        {
            UnregisterGameTickListener(serverTickListenerId);
            serverTickListenerId = 0;
        }

        renderer?.Dispose();
        renderer = null;

        base.OnBlockUnloaded();
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        State.ToTreeAttributes(tree);
        tree.SetLong("mountedByEntityId", mountedByEntityId);
        if (mountedByPlayerUid != null) tree.SetString("mountedByPlayerUid", mountedByPlayerUid);
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
    {
        base.FromTreeAttributes(tree, worldForResolving);
        State.FromTreeAttributes(tree);
        mountedByEntityId = tree.GetLong("mountedByEntityId");
        mountedByPlayerUid = tree.GetString("mountedByPlayerUid");
        renderer?.NotifyPayloadChanged();
        renderer?.NotifyCounterweightChanged();
    }

    public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
    {
        base.GetBlockInfo(forPlayer, dsc);

        dsc.AppendLine(Lang.Get(ModConstants.ModId + ":crane-info-controls"));
        if (State.HasCounterweight && Api?.World != null)
        {
            Item? cwItem = Api.World.GetItem(new AssetLocation(State.CounterweightCode!));
            string cwName = cwItem?.GetHeldItemName(new ItemStack(cwItem)) ?? State.CounterweightCode!;
            dsc.AppendLine(Lang.Get(ModConstants.ModId + ":crane-info-counterweight", cwName));
        }
        else
        {
            dsc.AppendLine(Lang.Get(ModConstants.ModId + ":crane-info-nocounterweight"));
        }

        if (State.HasPayload && Api?.World != null)
        {
            Block? payloadBlock = Api.World.GetBlock(new AssetLocation(State.Payload!.BlockCode));
            string payloadName = payloadBlock?.GetPlacedBlockName(Api.World, Pos) ?? State.Payload.BlockCode;
            dsc.AppendLine(Lang.Get(ModConstants.ModId + ":crane-info-carrying", payloadName));
        }
        else if (State.HasLatchedEntity && Api?.World != null)
        {
            Entity? latched = Api.World.GetEntityById(State.LatchedEntityId);
            string latchedName = latched?.GetName() ?? Lang.Get(ModConstants.ModId + ":item-hoistcage-elevator");
            dsc.AppendLine(Lang.Get(ModConstants.ModId + ":crane-info-carrying", latchedName));
        }
    }
}
