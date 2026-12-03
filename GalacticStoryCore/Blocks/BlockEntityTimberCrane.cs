using System;
using System.Text;
using GalacticStoryCore.Client;
using GalacticStoryCore.Core;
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

    private readonly EntityControls controls = new();
    private readonly EntityPos seatPos = new();
    private readonly Vec3d anchorWorldPos = new();

    private long serverTickListenerId;
    private long mountedByEntityId;
    private string? mountedByPlayerUid;
    private bool blockRemoved;
    private bool clientJumpQueued;
    private bool prevClientJumpDown;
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
            return;
        }

        if (action == EnumEntityAction.Jump && Api?.Side == EnumAppSide.Client)
        {
            if (on && !prevClientJumpDown)
            {
                clientJumpQueued = true;
            }
            prevClientJumpDown = on;
            // Must PassThrough so EntityControls updates flags[Jump] and fires on=false on key release.
            handled = EnumHandling.PassThrough;
        }
    }

    public bool ConsumeClientJumpPress()
    {
        bool pressed = clientJumpQueued;
        clientJumpQueued = false;
        return pressed;
    }

    private void OnServerTick(float dt)
    {
        if (MountedBy == null || !ActiveInput.IsActive) return;

        if (StepServerSimulation(dt))
        {
            MarkDirty(false);
            SyncState();
        }
    }

    /// <summary>
    /// Advances crane state for one server step and enforces downward surface collision
    /// for both the empty hook and any suspended container.
    /// </summary>
    public bool StepServerSimulation(float dt)
    {
        if (!ActiveInput.IsActive || dt <= 0f) return false;

        float prevYaw = State.Yaw;
        float prevTrolley = State.TrolleyOffset;
        float prevCable = State.CableDepth;

        CraneKinematics.Step(State, ActiveInput, dt);

        if (State.CableDepth > prevCable && Api?.World != null)
        {
            var (hx, _, hz) = CraneKinematics.ComputeHookWorldPos(
                Pos.X, Pos.InternalY, Pos.Z,
                State.Yaw, State.TrolleyOffset, State.CableDepth);

            double prevBottomY = CraneKinematics.ComputeAssemblyBottomY(Pos.InternalY, prevCable, State.HasPayload);
            double proposedBottomY = CraneKinematics.ComputeAssemblyBottomY(Pos.InternalY, State.CableDepth, State.HasPayload);

            double? surfaceTopY = CraneCollisionService.FindGroundSurface(
                Api.World,
                hx,
                hz,
                prevBottomY,
                proposedBottomY,
                State.HasPayload,
                Pos.dimension);

            if (surfaceTopY.HasValue)
            {
                State.CableDepth = CraneKinematics.ClampCableDepthToSurface(
                    Pos.InternalY,
                    prevCable,
                    State.CableDepth,
                    State.HasPayload,
                    surfaceTopY);
            }
        }

        return Math.Abs(State.Yaw - prevYaw) > 1e-6f
            || Math.Abs(State.TrolleyOffset - prevTrolley) > 1e-6f
            || Math.Abs(State.CableDepth - prevCable) > 1e-6f;
    }

    public void SyncState()
    {
        if (Api is ICoreServerAPI sapi)
        {
            sapi.ModLoader.GetModSystem<GalacticStoryCoreModSystem>()?.CraneNetwork.BroadcastState(this);
        }
    }

    public void ApplyServerState(float yaw, float trolleyOffset, float cableDepth, CranePayloadData? payload)
    {
        State.Yaw = CraneKinematics.NormalizeYaw(yaw);
        State.TrolleyOffset = CraneKinematics.ClampTrolley(trolleyOffset);
        State.CableDepth = CraneKinematics.ClampCableDepth(cableDepth);
        State.Payload = payload;
        renderer?.NotifyPayloadChanged();
    }

    public bool TryToggleLatch(IServerPlayer? player, out string? feedbackCode)
    {
        feedbackCode = null;
        if (Api is not ICoreServerAPI sapi) return false;

        var (hx, hy, hz) = CraneKinematics.ComputeHookWorldPos(
            Pos.X, Pos.InternalY, Pos.Z,
            State.Yaw, State.TrolleyOffset, State.CableDepth);

        if (!State.HasPayload)
        {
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
            float minClearDepth = CraneKinematics.ClampCableDepth(
                (float)((Pos.InternalY + CraneConfig.JibPivotHeight)
                - (targetPos.InternalY + 0.05 + CraneConfig.GetAssemblyBottomOffset(true))));
            if (State.CableDepth > minClearDepth)
            {
                State.CableDepth = minClearDepth;
            }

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
        clientJumpQueued = false;
        prevClientJumpDown = false;
        MarkDirty(false);
    }

    public void DidUnmount(EntityAgent entityAgent)
    {
        MountedBy = null;
        mountedByEntityId = 0;
        mountedByPlayerUid = null;
        ActiveInput.Reset();
        clientJumpQueued = false;
        prevClientJumpDown = false;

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

    public override void OnBlockRemoved()
    {
        blockRemoved = true;
        MountedBy?.TryUnmount();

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
    }

    public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
    {
        base.GetBlockInfo(forPlayer, dsc);

        dsc.AppendLine(Lang.Get(ModConstants.ModId + ":crane-info-controls"));
        if (State.HasPayload && Api?.World != null)
        {
            Block? payloadBlock = Api.World.GetBlock(new AssetLocation(State.Payload!.BlockCode));
            string payloadName = payloadBlock?.GetPlacedBlockName(Api.World, Pos) ?? State.Payload.BlockCode;
            dsc.AppendLine(Lang.Get(ModConstants.ModId + ":crane-info-carrying", payloadName));
        }
    }
}
