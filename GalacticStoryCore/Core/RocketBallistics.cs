using System;
using Vintagestory.API.MathTools;

namespace GalacticStoryCore.Core;

/// <summary>
/// Immutable-free value state for a primitive black-powder rocket flight simulation.
/// </summary>
public struct RocketFlightState
{
    public Vec3d Pos;
    public Vec3d Vel;
    public Vec3d NoseDir;
    public Vec3d LaunchOrigin;
    public Vec3d LaunchDir;
    public float ElapsedSec;
    public float BurnElapsedSec;
    public double DistanceFromRail;
    public int Seed;

    public readonly bool IsBurning => BurnElapsedSec < RocketConfig.BurnDurationSeconds;
}

/// <summary>
/// Pure ballistic kinematics, launch rail aiming steps, and exhaust backblast checks.
/// </summary>
public static class RocketBallistics
{
    private const float DegToRad = MathF.PI / 180f;
    private const float RadToDeg = 180f / MathF.PI;

    public static float ClampPitchDegrees(float pitchDeg)
    {
        if (float.IsNaN(pitchDeg) || float.IsInfinity(pitchDeg)) return RocketConfig.DefaultPitchDegrees;
        return Math.Clamp(pitchDeg, RocketConfig.MinPitchDegrees, RocketConfig.MaxPitchDegrees);
    }

    public static float StepPitchDegrees(float currentPitchDeg, int deltaSteps)
    {
        float next = currentPitchDeg + deltaSteps * RocketConfig.PitchStepDegrees;
        float span = RocketConfig.MaxPitchDegrees - RocketConfig.MinPitchDegrees + RocketConfig.PitchStepDegrees;
        if (next > RocketConfig.MaxPitchDegrees)
        {
            next -= span;
        }
        else if (next < RocketConfig.MinPitchDegrees)
        {
            next += span;
        }
        return ClampPitchDegrees(next);
    }

    public static float NormalizeYawDegrees(float yawDeg)
    {
        if (float.IsNaN(yawDeg) || float.IsInfinity(yawDeg)) return 0f;
        float wrapped = yawDeg % 360f;
        if (wrapped < 0f) wrapped += 360f;
        if (wrapped >= 360f) wrapped = 0f;
        return wrapped;
    }

    public static float StepYawDegrees(float currentYawDeg, int deltaSteps)
    {
        return NormalizeYawDegrees(currentYawDeg + deltaSteps * RocketConfig.YawStepDegrees);
    }

    public static float SnapYawFromHorizontalDir(double dx, double dz)
    {
        return SnapPlacementYawDegrees(dx, dz);
    }

    /// <summary>
    /// Snaps horizontal direction to 12-way (30-degree) A-frame placement orientations.
    /// </summary>
    public static float SnapPlacementYawDegrees(double dx, double dz)
    {
        if (dx * dx + dz * dz < 1e-8) return 0f;
        double deg = Math.Atan2(dx, dz) * RadToDeg;
        float snapped = MathF.Round((float)deg / RocketConfig.PlacementYawStepDegrees) * RocketConfig.PlacementYawStepDegrees;
        return NormalizeYawDegrees(snapped);
    }

    /// <summary>
    /// Returns shortest signed angular difference from <paramref name="fromDeg"/> to <paramref name="toDeg"/> in (-180, 180].
    /// </summary>
    public static float ComputeSignedAngleDeltaDegrees(float fromDeg, float toDeg)
    {
        float delta = (NormalizeYawDegrees(toDeg) - NormalizeYawDegrees(fromDeg)) % 360f;
        if (delta > 180f) delta -= 360f;
        if (delta <= -180f) delta += 360f;
        return delta;
    }

    public static float ClampYawAroundBase(
        float desiredYawDeg,
        float baseYawDeg,
        float maxOffsetDeg = RocketConfig.MaxAimYawOffsetDegrees)
    {
        if (float.IsNaN(desiredYawDeg) || float.IsInfinity(desiredYawDeg))
        {
            return NormalizeYawDegrees(baseYawDeg);
        }

        float normBase = NormalizeYawDegrees(baseYawDeg);
        float delta = ComputeSignedAngleDeltaDegrees(normBase, desiredYawDeg);
        float clampedDelta = Math.Clamp(delta, -Math.Abs(maxOffsetDeg), Math.Abs(maxOffsetDeg));
        return NormalizeYawDegrees(normBase + clampedDelta);
    }

    public static void ClampAimToAFrame(
        float desiredYawDeg,
        float desiredPitchDeg,
        float baseYawDeg,
        out float clampedYawDeg,
        out float clampedPitchDeg)
    {
        clampedYawDeg = ClampYawAroundBase(desiredYawDeg, baseYawDeg, RocketConfig.MaxAimYawOffsetDegrees);
        clampedPitchDeg = ClampPitchDegrees(desiredPitchDeg);
    }

    public static void AimDegreesToMouseAngles(
        float yawDeg,
        float pitchDeg,
        out float mouseYawRad,
        out float mousePitchRad)
    {
        mouseYawRad = NormalizeYawDegrees(yawDeg) * DegToRad;
        mousePitchRad = MathF.PI - ClampPitchDegrees(pitchDeg) * DegToRad;
    }

    public static void MouseAnglesToAimDegrees(
        float mouseYawRad,
        float mousePitchRad,
        out float yawDeg,
        out float pitchDeg)
    {
        yawDeg = NormalizeYawDegrees(mouseYawRad * RadToDeg);
        pitchDeg = (MathF.PI - mousePitchRad) * RadToDeg;
    }

    /// <summary>
    /// Returns unit launch direction where Yaw=0 points along +Z and Yaw=90 points along +X.
    /// </summary>
    public static Vec3d ComputeLaunchDirection(float yawDeg, float pitchDeg)
    {
        float yawRad = NormalizeYawDegrees(yawDeg) * DegToRad;
        float pitchRad = ClampPitchDegrees(pitchDeg) * DegToRad;
        double cosPitch = Math.Cos(pitchRad);
        return new Vec3d(
            Math.Sin(yawRad) * cosPitch,
            Math.Sin(pitchRad),
            Math.Cos(yawRad) * cosPitch
        ).Normalize();
    }

    /// <summary>
    /// Checks whether a world point lies inside the rear launch exhaust cone behind the rail.
    /// </summary>
    public static bool IsPointInExhaustCone(Vec3d railOrigin, Vec3d launchDir, Vec3d targetPos, out float proximityFactor)
    {
        proximityFactor = 0f;
        Vec3d backDir = new Vec3d(-launchDir.X, -launchDir.Y, -launchDir.Z).Normalize();
        Vec3d offset = targetPos - railOrigin;
        double axialDist = offset.Dot(backDir);
        if (axialDist < 0.05 || axialDist > RocketConfig.ExhaustConeLengthBlocks)
        {
            return false;
        }

        Vec3d radial = offset - backDir * axialDist;
        double radialDist = radial.Length();
        double maxRadial = Math.Tan(RocketConfig.ExhaustConeHalfAngleDeg * DegToRad) * axialDist;
        if (radialDist > maxRadial)
        {
            return false;
        }

        double distFactor = 1.0 - (axialDist / RocketConfig.ExhaustConeLengthBlocks);
        double coneFactor = maxRadial > 1e-6 ? 1.0 - 0.5 * (radialDist / maxRadial) : 1.0;
        proximityFactor = (float)Math.Clamp(distFactor * coneFactor, 0.05, 1.0);
        return true;
    }

    public static RocketFlightState CreateInitialFlightState(Vec3d spawnPos, Vec3d railOrigin, Vec3d launchDir, int seed)
    {
        Vec3d normDir = launchDir.Clone().Normalize();
        return new RocketFlightState
        {
            Pos = spawnPos.Clone(),
            Vel = new Vec3d(0, 0, 0),
            NoseDir = normDir.Clone(),
            LaunchOrigin = railOrigin.Clone(),
            LaunchDir = normDir,
            ElapsedSec = 0f,
            BurnElapsedSec = 0f,
            DistanceFromRail = spawnPos.DistanceTo(railOrigin),
            Seed = seed
        };
    }

    public static void Step(ref RocketFlightState state, float dt, Vec3d? windVelocity = null)
    {
        if (dt <= 0f) return;

        // Clamp big frame deltas by subdividing so rocket integration stays smooth and deterministic.
        const float maxSubStep = 0.025f;
        int subSteps = Math.Max(1, (int)MathF.Ceiling(dt / maxSubStep));
        float h = dt / subSteps;

        for (int i = 0; i < subSteps; i++)
        {
            StepSingle(ref state, h, windVelocity);
        }
    }

    private static void StepSingle(ref RocketFlightState state, float dt, Vec3d? windVelocity)
    {
        state.ElapsedSec += dt;
        bool burning = state.IsBurning;

        if (burning)
        {
            state.BurnElapsedSec = Math.Min(RocketConfig.BurnDurationSeconds, state.BurnElapsedSec + dt);
        }

        bool onRail = state.DistanceFromRail < RocketConfig.RailGuideLengthBlocks && state.ElapsedSec < 0.35f;

        Vec3d accel = new Vec3d(0, -RocketConfig.Gravity, 0);

        if (burning)
        {
            if (onRail)
            {
                state.NoseDir = state.LaunchDir.Clone();
            }
            else
            {
                // Primitive unguided black-powder wobble & asymmetric fin drift.
                double phaseA = (state.Seed & 0xFFFF) * 0.0017;
                double phaseB = ((state.Seed >> 16) & 0xFFFF) * 0.0023;
                double biasSign = ((state.Seed & 1) == 0 ? 1.0 : -1.0);

                Vec3d refUp = Math.Abs(state.NoseDir.Y) < 0.92 ? new Vec3d(0, 1, 0) : new Vec3d(1, 0, 0);
                Vec3d sideA = state.NoseDir.Cross(refUp).Normalize();
                Vec3d sideB = sideA.Cross(state.NoseDir).Normalize();

                double wobbleA = Math.Sin(state.ElapsedSec * 9.5 + phaseA) * RocketConfig.WobbleAngularRateRad * dt;
                double wobbleB = Math.Cos(state.ElapsedSec * 7.2 + phaseB) * RocketConfig.WobbleAngularRateRad * dt;
                double driftA = biasSign * Math.Sin(phaseA + 0.7) * RocketConfig.DriftRateRadPerSec * dt;
                double driftB = biasSign * Math.Cos(phaseB + 1.1) * RocketConfig.DriftRateRadPerSec * dt;

                state.NoseDir = (state.NoseDir + sideA * (wobbleA + driftA) + sideB * (wobbleB + driftB)).Normalize();

                if (windVelocity != null)
                {
                    accel.X += windVelocity.X * RocketConfig.WindDriftFactor;
                    accel.Z += windVelocity.Z * RocketConfig.WindDriftFactor;
                }
            }

            accel += state.NoseDir * RocketConfig.ThrustAccel;
        }

        // Quadratic aerodynamic drag
        double speed = state.Vel.Length();
        if (speed > 1e-6)
        {
            double dragMag = RocketConfig.QuadraticDrag * speed * speed;
            Vec3d dragDir = state.Vel * (-1.0 / speed);
            accel += dragDir * dragMag;
        }

        state.Vel += accel * dt;
        state.Pos += state.Vel * dt;
        state.DistanceFromRail = (state.Pos - state.LaunchOrigin).Length();

        if (onRail)
        {
            // Keep velocity aligned strictly with the rail trough while still riding the wooden guide.
            double forwardSpeed = Math.Max(0.0, state.Vel.Dot(state.LaunchDir));
            state.Vel = state.LaunchDir * forwardSpeed;
            state.NoseDir = state.LaunchDir.Clone();
        }
        else if (state.Vel.LengthSq() > 0.25)
        {
            // Weathercocking & ballistic nose tracking along velocity (clean nose-over during lithobraking dive).
            double blendRate = burning ? 1.8 * dt : 5.5 * dt;
            Vec3d velDir = state.Vel.Clone().Normalize();
            state.NoseDir = (state.NoseDir + (velDir - state.NoseDir) * Math.Clamp(blendRate, 0.0, 1.0)).Normalize();
        }
    }

    public static void ComputeRenderAngles(Vec3d dir, out float yawRad, out float pitchRad)
    {
        Vec3d norm = dir.LengthSq() > 1e-8 ? dir.Clone().Normalize() : new Vec3d(0, 1, 0);
        double horiz = Math.Sqrt(norm.X * norm.X + norm.Z * norm.Z);
        pitchRad = (float)Math.Atan2(norm.Y, horiz);
        yawRad = horiz > 1e-6 ? (float)Math.Atan2(norm.X, norm.Z) : 0f;
    }
}
