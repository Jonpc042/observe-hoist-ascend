using System;
using System.Collections.Generic;
using GalacticStoryCore.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace GalacticStoryCore.Entities;

/// <summary>
/// Free-flying Bronze Age black-powder rocket entity with rail-guided launch, primitive wobble/wind drift,
/// ballistic nose-over descent, smoke/spark plume, and small lithobraking impact blast.
/// </summary>
public sealed class EntityBlackPowderRocket : Entity, IRenderer
{
    private RocketFlightState flightState;
    private BlockPos? railBlockPos;
    private string? ignitedByUid;
    private bool configured;
    private bool detonated;

    private ICoreClientAPI? capi;
    private ILoadedSound? burnSound;
    private Vec3d? lastClientTrailPos;

    private static readonly SimpleParticleProperties SmokeTrail = new(
        2, 3,
        ColorUtil.ToRgba(175, 225, 220, 210),
        new Vec3d(), new Vec3d(),
        new Vec3f(-0.4f, -0.3f, -0.4f),
        new Vec3f(0.4f, 0.4f, 0.4f),
        0.9f,
        -0.02f,
        0.25f, 0.55f,
        EnumParticleModel.Quad
    );

    private static readonly SimpleParticleProperties SparkTrail = new(
        2, 3,
        ColorUtil.ToRgba(255, 255, 185, 45),
        new Vec3d(), new Vec3d(),
        new Vec3f(-0.9f, -0.9f, -0.9f),
        new Vec3f(0.9f, 0.9f, 0.9f),
        0.22f,
        0.3f,
        0.08f, 0.16f,
        EnumParticleModel.Quad
    )
    {
        VertexFlags = 255
    };

    public override bool ApplyGravity => false;
    public override bool IsInteractable => false;

    public double RenderOrder => 0.5;
    public int RenderRange => 160;

    public bool IsBurning => flightState.IsBurning;
    public Vec3d FlightVelocity => flightState.Vel;

    public override void Initialize(EntityProperties properties, ICoreAPI api, long InChunkIndex3d)
    {
        base.Initialize(properties, api, InChunkIndex3d);

        if (api is ICoreClientAPI clientApi)
        {
            capi = clientApi;
            capi.Event.RegisterRenderer(this, EnumRenderStage.Before, "galacticstorycore-rocket");
            burnSound = capi.World.LoadSound(new SoundParams
            {
                Location = new AssetLocation("sounds/environment/fire"),
                ShouldLoop = true,
                Position = Pos.XYZ.ToVec3f(),
                DisposeOnFinish = false,
                Volume = 0.45f,
                Range = 48
            });
        }
    }

    public void ConfigureLaunch(
        Vec3d spawnPos,
        Vec3d railOrigin,
        Vec3d launchDir,
        BlockPos? railPos,
        int seed,
        string? playerUid)
    {
        flightState = RocketBallistics.CreateInitialFlightState(spawnPos, railOrigin, launchDir, seed);
        railBlockPos = railPos?.Copy();
        ignitedByUid = playerUid;
        configured = true;
        detonated = false;

        Pos.SetPos(spawnPos);
        SyncOrientationAndAttributes();
    }

    public override void OnGameTick(float dt)
    {
        base.OnGameTick(dt);

        if (World.Side == EnumAppSide.Server)
        {
            if (configured && !detonated)
            {
                StepFlightServer(Math.Min(0.1f, dt));
            }
            return;
        }

        TickClientEffects();
    }

    /// <summary>
    /// Advances ballistic rocket flight on the server by <paramref name="dt"/> seconds and checks lithobraking impact.
    /// Returns false if the rocket has detonated or despawned.
    /// </summary>
    public bool StepFlightServer(float dt)
    {
        if (World.Side != EnumAppSide.Server || !configured || detonated)
        {
            return false;
        }

        Vec3d prevPos = flightState.Pos.Clone();
        Vec3d wind = World.BlockAccessor.GetWindSpeedAt(flightState.Pos);

        RocketBallistics.Step(ref flightState, dt, wind);
        Pos.SetPos(flightState.Pos);
        Pos.Motion.Set(flightState.Vel.X * dt, flightState.Vel.Y * dt, flightState.Vel.Z * dt);
        SyncOrientationAndAttributes();

        if (TryFindImpact(prevPos, flightState.Pos, out Vec3d impactPos, out BlockPos blastPos))
        {
            Detonate(impactPos, blastPos);
            return false;
        }

        if (flightState.ElapsedSec >= RocketConfig.MaxFlightSeconds
            || flightState.Pos.Y < -5.0
            || flightState.Pos.Y > World.BlockAccessor.MapSizeY + 128.0)
        {
            detonated = true;
            Die(EnumDespawnReason.Removed);
            return false;
        }

        return true;
    }

    private void SyncOrientationAndAttributes()
    {
        RocketBallistics.ComputeRenderAngles(flightState.NoseDir, out float yawRad, out _);
        Pos.Yaw = yawRad;
        Pos.Pitch = 0f;

        WatchedAttributes.SetBool("burning", flightState.IsBurning);
        WatchedAttributes.SetDouble("dirX", flightState.NoseDir.X);
        WatchedAttributes.SetDouble("dirY", flightState.NoseDir.Y);
        WatchedAttributes.SetDouble("dirZ", flightState.NoseDir.Z);
    }

    private bool TryFindImpact(Vec3d from, Vec3d to, out Vec3d impactPos, out BlockPos blastPos)
    {
        impactPos = to;
        var lastAirPos = new BlockPos((int)Math.Floor(from.X), (int)Math.Floor(from.Y), (int)Math.Floor(from.Z), Pos.Dimension);
        blastPos = lastAirPos.Copy();

        Vec3d delta = to - from;
        double len = delta.Length();
        int steps = Math.Max(1, (int)Math.Ceiling(len / 0.2));
        bool inGrace = flightState.ElapsedSec < RocketConfig.RailClearanceGraceSeconds;

        for (int i = 1; i <= steps; i++)
        {
            double t = (double)i / steps;
            Vec3d sample = from + delta * t;
            int bx = (int)Math.Floor(sample.X);
            int by = (int)Math.Floor(sample.Y);
            int bz = (int)Math.Floor(sample.Z);

            var sampleBlockPos = new BlockPos(bx, by, bz, Pos.Dimension);
            if (inGrace && railBlockPos != null && sampleBlockPos.Equals(railBlockPos))
            {
                lastAirPos = sampleBlockPos;
                continue;
            }

            if (by >= 0 && by < World.BlockAccessor.MapSizeY)
            {
                Block block = World.BlockAccessor.GetBlock(sampleBlockPos);
                Cuboidf[]? boxes = block.GetCollisionBoxes(World.BlockAccessor, sampleBlockPos);
                if (boxes != null && boxes.Length > 0)
                {
                    double rx = sample.X - bx;
                    double ry = sample.Y - by;
                    double rz = sample.Z - bz;
                    for (int c = 0; c < boxes.Length; c++)
                    {
                        Cuboidf box = boxes[c];
                        if (rx >= box.X1 && rx <= box.X2
                            && ry >= box.Y1 && ry <= box.Y2
                            && rz >= box.Z1 && rz <= box.Z2)
                        {
                            impactPos = sample;
                            blastPos = lastAirPos;
                            return true;
                        }
                    }
                }
            }

            if (!inGrace)
            {
                Entity[] hits = World.GetEntitiesAround(sample, 0.55f, 0.55f, e => e.EntityId != EntityId && e.Alive && e is EntityAgent);
                if (hits.Length > 0)
                {
                    impactPos = sample;
                    blastPos = sampleBlockPos;
                    return true;
                }
            }

            lastAirPos = sampleBlockPos;
        }

        return false;
    }

    private void Detonate(Vec3d impactPos, BlockPos blastPos)
    {
        if (detonated) return;
        detonated = true;

        if (World is IServerWorldAccessor serverWorld && !IsNearClaimedLand(blastPos))
        {
            serverWorld.CreateExplosion(
                blastPos,
                EnumBlastType.RockBlast,
                RocketConfig.ImpactBlastRadius,
                RocketConfig.ImpactInjureRadius,
                1f,
                ignitedByUid);
        }
        else
        {
            World.PlaySoundAt(new AssetLocation("sounds/sizzle"), impactPos.X, impactPos.Y, impactPos.Z, null, false, 18f, 0.7f);
            SparkTrail.MinPos.Set(impactPos.X - 0.15, impactPos.Y - 0.15, impactPos.Z - 0.15);
            SparkTrail.AddPos.Set(0.3, 0.3, 0.3);
            World.SpawnParticles(SparkTrail);
        }

        Die(EnumDespawnReason.Removed);
    }

    private bool IsNearClaimedLand(BlockPos pos)
    {
        if (Api is not ICoreServerAPI sapi) return false;
        int rad = (int)Math.Ceiling(RocketConfig.ImpactBlastRadius) + 1;
        var area = new Cuboidi(pos.AddCopy(-rad, -rad, -rad), pos.AddCopy(rad, rad, rad));
        List<LandClaim>? claims = sapi.WorldManager?.LandClaims;
        if (claims == null) return false;

        for (int i = 0; i < claims.Count; i++)
        {
            if (claims[i].Intersects(area)) return true;
        }

        return false;
    }

    private void TickClientEffects()
    {
        bool burning = WatchedAttributes.GetBool("burning", false);
        if (burning)
        {
            if (burnSound != null)
            {
                burnSound.SetPosition(Pos.XYZ.ToVec3f());
                if (!burnSound.IsPlaying)
                {
                    burnSound.Start();
                }
            }

            Vec3d nose = GetClientNoseDirection();
            Vec3d tail = Pos.XYZ - nose * 0.35;
            Vec3d backVel = nose * -5.0;

            SmokeTrail.MinPos.Set(tail.X - 0.08, tail.Y - 0.08, tail.Z - 0.08);
            SmokeTrail.AddPos.Set(0.16, 0.16, 0.16);
            SmokeTrail.MinVelocity.Set((float)backVel.X - 0.4f, (float)backVel.Y - 0.3f, (float)backVel.Z - 0.4f);
            SmokeTrail.AddVelocity.Set(0.8f, 0.6f, 0.8f);
            World.SpawnParticles(SmokeTrail);

            SparkTrail.MinPos.Set(tail.X - 0.05, tail.Y - 0.05, tail.Z - 0.05);
            SparkTrail.AddPos.Set(0.1, 0.1, 0.1);
            SparkTrail.MinVelocity.Set((float)backVel.X - 1.0f, (float)backVel.Y - 1.0f, (float)backVel.Z - 1.0f);
            SparkTrail.AddVelocity.Set(2.0f, 2.0f, 2.0f);
            World.SpawnParticles(SparkTrail);

            lastClientTrailPos = tail;
        }
        else if (burnSound is { IsPlaying: true })
        {
            burnSound.Stop();
            if (lastClientTrailPos != null)
            {
                SmokeTrail.MinPos.Set(lastClientTrailPos.X, lastClientTrailPos.Y, lastClientTrailPos.Z);
                World.SpawnParticles(SmokeTrail);
                lastClientTrailPos = null;
            }
        }
    }

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
    {
        if (capi == null || stage != EnumRenderStage.Before) return;
        if (Properties.Client.Renderer is not EntityShapeRenderer esr) return;

        Vec3d nose = GetClientNoseDirection();
        RocketBallistics.ComputeRenderAngles(nose, out float yawRad, out float pitchRad);
        Pos.Yaw = yawRad;
        esr.xangle = MathF.PI * 0.5f - pitchRad;
        esr.yangle = 0f;
        esr.zangle = 0f;
    }

    private Vec3d GetClientNoseDirection()
    {
        double dx = WatchedAttributes.GetDouble("dirX", 0.0);
        double dy = WatchedAttributes.GetDouble("dirY", 1.0);
        double dz = WatchedAttributes.GetDouble("dirZ", 0.0);
        var v = new Vec3d(dx, dy, dz);
        return v.LengthSq() > 1e-8 ? v.Normalize() : new Vec3d(0, 1, 0);
    }

    public override void OnEntityDespawn(EntityDespawnData despawn)
    {
        base.OnEntityDespawn(despawn);
        CleanupClient();
    }

    public void Dispose()
    {
        CleanupClient();
    }

    private void CleanupClient()
    {
        if (capi != null)
        {
            capi.Event.UnregisterRenderer(this, EnumRenderStage.Before);
            capi = null;
        }

        if (burnSound != null)
        {
            burnSound.Stop();
            burnSound.Dispose();
            burnSound = null;
        }
    }
}
