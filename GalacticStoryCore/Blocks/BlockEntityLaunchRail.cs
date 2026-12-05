using System;
using System.Collections.Generic;
using GalacticStoryCore.Client;
using GalacticStoryCore.Core;
using GalacticStoryCore.Entities;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace GalacticStoryCore.Blocks;

/// <summary>
/// BlockEntity for the Portable Timber Launch Rail (A-Frame + thin open V-trough).
/// Implements IMountable / IMountableSeat so the operator can aim smoothly within BaseYaw +/- 45 deg
/// and Pitch 20..85 deg using mouse movement, lock aim on Shift dismount, or ignite remotely.
/// </summary>
public sealed class BlockEntityLaunchRail : BlockEntity, IMountable, IMountableSeat
{
    private static readonly Vec3f LocalEyeOffset = new(0f, 1.35f, 0f);
    private static readonly Cuboidf LocalMainBox = new(0.24f, 0.0f, 0.14f, 0.88f, 1.15f, 0.86f);
    private static readonly Cuboidf LocalLeverBox = new(0.02f, 0.28f, 0.26f, 0.28f, 0.96f, 0.74f);

    public float BaseYawDegrees { get; set; }
    public float YawDegrees { get; set; }
    public float PitchDegrees { get; set; } = RocketConfig.DefaultPitchDegrees;
    public bool HasRocket { get; set; }
    public bool IsFuseLit { get; set; }
    public float FuseRemainingSec { get; set; }
    public string? IgnitedByPlayerUid { get; set; }

    private readonly EntityControls controls = new();
    private readonly EntityPos seatPos = new();
    private long mountedByEntityId;
    private string? mountedByPlayerUid;
    private bool blockRemoved;

    private LaunchRailRenderer? renderer;
    private ILoadedSound? fuseSound;

    public EntityAgent? MountedBy { get; private set; }

    // IMountable & IMountableSeat
    public IMountableSeat[] Seats => new IMountableSeat[] { this };
    public EntityPos Position => SeatPosition;
    public Entity? Controller => MountedBy;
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
    public string SeatId { get => "launchrail-aim-0"; set { } }
    public SeatConfig? Config { get => null; set { } }
    public long PassengerEntityIdForInit { get => mountedByEntityId; set => mountedByEntityId = value; }
    public bool DoTeleportOnUnmount { get; set; } = false;

    public EntityPos SeatPosition
    {
        get
        {
            float baseRad = RocketBallistics.NormalizeYawDegrees(BaseYawDegrees) * GameMath.DEG2RAD;
            double backX = -Math.Sin(baseRad) * 0.95;
            double backZ = -Math.Cos(baseRad) * 0.95;
            seatPos.SetPos(Pos);
            seatPos.Add(0.5 + backX, 0.05, 0.5 + backZ);
            return seatPos;
        }
    }

    private static readonly SimpleParticleProperties FuseSparks = new(
        1, 2,
        ColorUtil.ToRgba(255, 255, 210, 40),
        new Vec3d(), new Vec3d(),
        new Vec3f(-1.5f, 1.5f, -1.5f),
        new Vec3f(1.5f, 4.0f, 1.5f),
        0.04f,
        0.8f,
        0.06f, 0.14f,
        EnumParticleModel.Quad
    );

    public bool AnyMounted() => MountedBy != null;

    public static IMountableSeat? GetMountable(IWorldAccessor world, TreeAttribute tree)
    {
        var pos = new BlockPos(tree.GetInt("posx"), tree.GetInt("posy"), tree.GetInt("posz"), tree.GetInt("dim", 0));
        return world.BlockAccessor.GetBlockEntity(pos) as BlockEntityLaunchRail;
    }

    public override void Initialize(ICoreAPI api)
    {
        base.Initialize(api);

        controls.OnAction = OnSeatControls;
        RegisterGameTickListener(OnGameTick, 50);

        if (api is ICoreClientAPI capi)
        {
            renderer = new LaunchRailRenderer(capi, this);
            fuseSound = capi.World.LoadSound(new SoundParams
            {
                Location = new AssetLocation("sounds/effect/fuse"),
                ShouldLoop = true,
                Position = Pos.ToVec3f().Add(0.5f, 0.45f, 0.5f),
                DisposeOnFinish = false,
                Volume = 0.25f,
                Range = 18
            });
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
            if (Api?.Side == EnumAppSide.Server)
            {
                Api.World.PlaySoundAt(new AssetLocation("sounds/effect/woodswitch"), Pos, 0.15, null, true, 12f, 0.55f);
                MarkDirty(true);
            }
            handled = EnumHandling.PassThrough;
        }
    }

    public Cuboidf[] GetSelectionBoxes()
    {
        return new[]
        {
            RotateCuboidAroundBlockCenterY(LocalMainBox, BaseYawDegrees),
            RotateCuboidAroundBlockCenterY(LocalLeverBox, BaseYawDegrees)
        };
    }

    private static Cuboidf RotateCuboidAroundBlockCenterY(Cuboidf src, float degY)
    {
        float rad = RocketBallistics.NormalizeYawDegrees(degY) * GameMath.DEG2RAD;
        float cos = MathF.Cos(rad);
        float sin = MathF.Sin(rad);

        float[] xs = { src.X1 - 0.5f, src.X2 - 0.5f };
        float[] zs = { src.Z1 - 0.5f, src.Z2 - 0.5f };

        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float minZ = float.MaxValue;
        float maxZ = float.MinValue;

        for (int ix = 0; ix < 2; ix++)
        {
            for (int iz = 0; iz < 2; iz++)
            {
                float lx = xs[ix];
                float lz = zs[iz];
                float rx = 0.5f + (lx * cos + lz * sin);
                float rz = 0.5f + (-lx * sin + lz * cos);
                if (rx < minX) minX = rx;
                if (rx > maxX) maxX = rx;
                if (rz < minZ) minZ = rz;
                if (rz > maxZ) maxZ = rz;
            }
        }

        return new Cuboidf(minX, src.Y1, minZ, maxX, src.Y2, maxZ);
    }

    public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tesselator)
    {
        // Stand, pivoting V-trough, aiming lever, and loaded rocket are drawn cleanly by LaunchRailRenderer
        // so the 12-way BaseYawDegrees orientation and live aim angles match 1:1.
        return true;
    }

    private void OnGameTick(float dt)
    {
        if (!IsFuseLit)
        {
            if (Api.Side == EnumAppSide.Client && fuseSound is { IsPlaying: true })
            {
                fuseSound.Stop();
            }
            return;
        }

        FuseRemainingSec -= dt;

        if (Api.Side == EnumAppSide.Client)
        {
            if (fuseSound is { IsPlaying: false })
            {
                fuseSound.Start();
            }

            Vec3d railOrigin = GetRailOrigin();
            Vec3d dir = RocketBallistics.ComputeLaunchDirection(YawDegrees, PitchDegrees);
            Vec3d tailPos = railOrigin + dir * 0.05;
            FuseSparks.MinPos.Set(tailPos.X - 0.05, tailPos.Y - 0.05, tailPos.Z - 0.05);
            FuseSparks.AddPos.Set(0.1, 0.1, 0.1);
            Api.World.SpawnParticles(FuseSparks);
            return;
        }

        if (Api.Side == EnumAppSide.Server && FuseRemainingSec <= 0f)
        {
            LaunchRocketServer();
        }
    }

    public Vec3d GetRailOrigin() => Pos.ToVec3d().Add(0.5, 0.62, 0.5);

    public bool TryLoadRocket(IPlayer? byPlayer, ItemSlot? sourceSlot)
    {
        if (HasRocket || IsFuseLit) return false;

        if (sourceSlot != null)
        {
            if (sourceSlot.Empty || sourceSlot.StackSize < 1) return false;
            sourceSlot.TakeOut(1);
            sourceSlot.MarkDirty();
        }

        HasRocket = true;
        Api.World.PlaySoundAt(new AssetLocation("sounds/effect/latch"), Pos, 0.2, byPlayer, true, 14f, 0.6f);
        MarkDirty(true);
        return true;
    }

    public bool TryUnloadRocket(IPlayer? byPlayer)
    {
        if (!HasRocket || IsFuseLit) return false;

        Item? rocketItem = Api.World.GetItem(new AssetLocation(ModConstants.BlackPowderRocketItemCode));
        if (rocketItem != null)
        {
            var stack = new ItemStack(rocketItem, 1);
            if (byPlayer?.InventoryManager == null || !byPlayer.InventoryManager.TryGiveItemstack(stack, true))
            {
                Api.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(0.5, 0.7, 0.5));
            }
        }

        HasRocket = false;
        Api.World.PlaySoundAt(new AssetLocation("sounds/effect/latch"), Pos, -0.2, byPlayer, true, 14f, 0.5f);
        MarkDirty(true);
        return true;
    }

    public void ApplyAimFromOperator(float desiredYawDeg, float desiredPitchDeg, bool persistAndSync)
    {
        if (IsFuseLit) return;

        RocketBallistics.ClampAimToAFrame(desiredYawDeg, desiredPitchDeg, BaseYawDegrees, out float cy, out float cp);
        YawDegrees = cy;
        PitchDegrees = cp;
        MarkDirty(persistAndSync);
    }

    public void AdjustPitch(int deltaSteps)
    {
        if (IsFuseLit) return;
        PitchDegrees = RocketBallistics.StepPitchDegrees(PitchDegrees, deltaSteps);
        Api.World.PlaySoundAt(new AssetLocation("sounds/effect/woodswitch"), Pos, 0.1, null, true, 12f, 0.5f);
        MarkDirty(true);
    }

    public void AdjustYaw(int deltaSteps)
    {
        if (IsFuseLit) return;
        YawDegrees = RocketBallistics.ClampYawAroundBase(
            YawDegrees + deltaSteps * RocketConfig.YawStepDegrees,
            BaseYawDegrees);
        Api.World.PlaySoundAt(new AssetLocation("sounds/effect/woodswitch"), Pos, -0.1, null, true, 12f, 0.5f);
        MarkDirty(true);
    }

    public bool TryIgnite(IPlayer? byPlayer)
    {
        if (!HasRocket || IsFuseLit) return false;

        MountedBy?.TryUnmount();

        IsFuseLit = true;
        FuseRemainingSec = RocketConfig.FuseDurationSeconds;
        IgnitedByPlayerUid = byPlayer?.PlayerUID;
        Api.World.PlaySoundAt(new AssetLocation("sounds/effect/fuse"), Pos, 0.0, byPlayer, true, 16f, 0.6f);
        MarkDirty(true);
        return true;
    }

    /// <summary>
    /// Fires the mounted rocket on the server, applies rear exhaust cone hazard, spawns particles/sound,
    /// and clears the launch rail for reloading. Returns the launched entity if spawned.
    /// </summary>
    public EntityBlackPowderRocket? LaunchRocketServer()
    {
        if (Api.Side != EnumAppSide.Server || !HasRocket) return null;

        Vec3d railOrigin = GetRailOrigin();
        Vec3d launchDir = RocketBallistics.ComputeLaunchDirection(YawDegrees, PitchDegrees);

        ApplyExhaustHazard(railOrigin, launchDir);
        SpawnExhaustPlume(railOrigin, launchDir);

        Api.World.PlaySoundAt(new AssetLocation("sounds/environment/fire"), railOrigin.X, railOrigin.Y, railOrigin.Z, null, false, 36f, 1.0f);
        Api.World.PlaySoundAt(new AssetLocation("sounds/block/wood-tool"), railOrigin.X, railOrigin.Y, railOrigin.Z, null, false, 20f, 0.7f);

        EntityBlackPowderRocket? rocket = null;
        EntityProperties? props = Api.World.GetEntityType(new AssetLocation(ModConstants.BlackPowderRocketEntityCode));
        if (props != null)
        {
            rocket = Api.World.ClassRegistry.CreateEntity(props) as EntityBlackPowderRocket;
            if (rocket != null)
            {
                Vec3d spawnPos = railOrigin + launchDir * 0.45;
                rocket.ConfigureLaunch(spawnPos, railOrigin, launchDir, Pos, Api.World.Rand.Next(), IgnitedByPlayerUid);
                Api.World.SpawnEntity(rocket);
            }
        }

        HasRocket = false;
        IsFuseLit = false;
        FuseRemainingSec = 0f;
        IgnitedByPlayerUid = null;
        MarkDirty(true);
        return rocket;
    }

    private void ApplyExhaustHazard(Vec3d railOrigin, Vec3d launchDir)
    {
        Entity[] nearby = Api.World.GetEntitiesAround(railOrigin, RocketConfig.ExhaustConeLengthBlocks + 1.5f, 3.5f);
        for (int i = 0; i < nearby.Length; i++)
        {
            if (nearby[i] is not EntityAgent agent || !agent.Alive) continue;

            Vec3d targetCenter = agent.Pos.XYZ.AddCopy(0, Math.Max(0.25, agent.CollisionBox.Y2 * 0.5), 0);
            if (!RocketBallistics.IsPointInExhaustCone(railOrigin, launchDir, targetCenter, out float proximity))
            {
                continue;
            }

            float dmg = RocketConfig.ExhaustMaxDamage * proximity;
            if (dmg > 0.05f)
            {
                agent.ReceiveDamage(
                    new DamageSource
                    {
                        Source = EnumDamageSource.Explosion,
                        Type = EnumDamageType.Fire,
                        SourcePos = railOrigin.Clone(),
                        KnockbackStrength = 0.25f
                    },
                    dmg);
            }

            Vec3d backDir = new Vec3d(-launchDir.X, Math.Max(0.15, -launchDir.Y + 0.25), -launchDir.Z).Normalize();
            float push = RocketConfig.ExhaustKnockbackSpeed * proximity;
            agent.Pos.Motion.Add(backDir.X * push, backDir.Y * push * 0.6, backDir.Z * push);
        }
    }

    private void SpawnExhaustPlume(Vec3d railOrigin, Vec3d launchDir)
    {
        Vec3d back = new Vec3d(-launchDir.X, -launchDir.Y, -launchDir.Z).Normalize();

        var plume = new SimpleParticleProperties(
            18, 28,
            ColorUtil.ToRgba(210, 215, 205, 190),
            railOrigin - back * 0.1,
            railOrigin + back * 0.3,
            new Vec3f((float)back.X * 6f - 1.2f, (float)back.Y * 6f - 0.6f, (float)back.Z * 6f - 1.2f),
            new Vec3f((float)back.X * 10f + 1.2f, (float)back.Y * 10f + 1.2f, (float)back.Z * 10f + 1.2f),
            1.1f,
            -0.05f,
            0.35f, 0.85f,
            EnumParticleModel.Quad
        );
        Api.World.SpawnParticles(plume);

        var flame = new SimpleParticleProperties(
            12, 18,
            ColorUtil.ToRgba(255, 255, 170, 35),
            railOrigin,
            railOrigin + back * 0.15,
            new Vec3f((float)back.X * 8f - 1f, (float)back.Y * 8f - 1f, (float)back.Z * 8f - 1f),
            new Vec3f((float)back.X * 12f + 1f, (float)back.Y * 12f + 1f, (float)back.Z * 12f + 1f),
            0.3f,
            0.2f,
            0.15f, 0.35f,
            EnumParticleModel.Quad
        )
        {
            VertexFlags = 255
        };
        Api.World.SpawnParticles(flame);
    }

    public void MountableToTreeAttributes(TreeAttribute tree)
    {
        tree.SetString("className", ModConstants.LaunchRailMountableClass);
        tree.SetInt("posx", Pos.X);
        tree.SetInt("posy", Pos.InternalY);
        tree.SetInt("posz", Pos.Z);
        tree.SetInt("dim", Pos.dimension);
    }

    public bool CanMount(EntityAgent entityAgent) => !AnyMounted() && !IsFuseLit;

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
        MarkDirty(false);
    }

    public void DidUnmount(EntityAgent entityAgent)
    {
        MountedBy = null;
        mountedByEntityId = 0;
        mountedByPlayerUid = null;
        controls.StopAllMovement();
        MarkDirty(false);
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
    {
        base.FromTreeAttributes(tree, worldForResolving);

        float parsedYaw = RocketBallistics.NormalizeYawDegrees(tree.GetFloat("yawDeg", 0f));
        BaseYawDegrees = tree.HasAttribute("baseYawDeg")
            ? RocketBallistics.NormalizeYawDegrees(tree.GetFloat("baseYawDeg", parsedYaw))
            : parsedYaw;

        bool localOperatorMounted = Api is ICoreClientAPI capi
            && capi.World?.Player?.Entity?.MountedOn is BlockEntityLaunchRail mounted
            && mounted == this;

        if (!localOperatorMounted)
        {
            YawDegrees = RocketBallistics.ClampYawAroundBase(parsedYaw, BaseYawDegrees);
            PitchDegrees = RocketBallistics.ClampPitchDegrees(tree.GetFloat("pitchDeg", RocketConfig.DefaultPitchDegrees));
        }

        HasRocket = tree.GetBool("hasRocket");
        IsFuseLit = tree.GetBool("isFuseLit");
        FuseRemainingSec = tree.GetFloat("fuseRemaining", 0f);
        IgnitedByPlayerUid = tree.GetString("ignitedByUid");
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        tree.SetFloat("baseYawDeg", BaseYawDegrees);
        tree.SetFloat("yawDeg", YawDegrees);
        tree.SetFloat("pitchDeg", PitchDegrees);
        tree.SetBool("hasRocket", HasRocket);
        tree.SetBool("isFuseLit", IsFuseLit);
        tree.SetFloat("fuseRemaining", FuseRemainingSec);
        if (!string.IsNullOrEmpty(IgnitedByPlayerUid))
        {
            tree.SetString("ignitedByUid", IgnitedByPlayerUid);
        }
    }

    public override void OnBlockRemoved()
    {
        blockRemoved = true;
        MountedBy?.TryUnmount();
        base.OnBlockRemoved();
        CleanupClient();
    }

    public override void OnBlockUnloaded()
    {
        if (!blockRemoved)
        {
            MountedBy?.TryUnmount();
        }
        base.OnBlockUnloaded();
        CleanupClient();
    }

    private void CleanupClient()
    {
        if (fuseSound != null)
        {
            fuseSound.Stop();
            fuseSound.Dispose();
            fuseSound = null;
        }

        renderer?.Dispose();
        renderer = null;
    }
}
