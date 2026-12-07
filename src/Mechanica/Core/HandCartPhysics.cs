using System;

namespace Mechanica.Core;

public readonly struct CartStepResult
{
    public bool CanMove { get; }
    public double TargetY { get; }

    public CartStepResult(bool canMove, double targetY)
    {
        CanMove = canMove;
        TargetY = targetY;
    }
}

public readonly struct CartTrailerPose
{
    public double X { get; }
    public double Z { get; }
    public float Yaw { get; }
    public float WheelDeltaRad { get; }

    public CartTrailerPose(double x, double z, float yaw, float wheelDeltaRad)
    {
        X = x;
        Z = z;
        Yaw = yaw;
        WheelDeltaRad = wheelDeltaRad;
    }
}

/// <summary>
/// Pure-C# trailer kinematics, step-height cap (0.55m max; blocks 1.0m ledges),
/// and jump-velocity clamp (halving peak jump height) for the Milestone 3 Hand Cart.
/// </summary>
public static class HandCartPhysics
{
    public const string StatSourceId = "mechanica:handcart";
    public const float WalkSpeedModifier = -0.25f;
    public const float JumpHeightMulStatDelta = -0.50f;
    public const float DefaultPlayerStepHeight = 0.60f;
    public const float MaxCartStepHeight = 0.65f;
    public const double MaxHorizontalSubstep = 0.12;

    public const double DrawbarLength = 1.24;
    public const double MaxDrawbarStretch = 2.60;
    public const double DollyInteractRange = 3.0;
    public const double DollyLoadRange = 3.0;
    public const double DollyUnloadRange = 3.6;
    public const double ServerRangeGrace = 0.4;
    public const float DollyDurationSeconds = 1.50f;
    public const float DisassembleDurationSeconds = 1.20f;
    public const float DisassembleStageDurationSeconds = 0.80f;
    public const float WheelRadiusBlocks = 7.6f / 16f;

    public static bool IsWithinDollyLoadRange(
        double cartX,
        double cartY,
        double cartZ,
        double targetX,
        double targetY,
        double targetZ,
        double grace = 0.0)
    {
        double dx = targetX - cartX;
        double dy = targetY - cartY;
        double dz = targetZ - cartZ;
        double maxRange = DollyLoadRange + Math.Max(0.0, grace);
        return dx * dx + dy * dy + dz * dz <= maxRange * maxRange;
    }

    public static bool IsWithinDollyUnloadRange(
        double cartX,
        double cartY,
        double cartZ,
        double targetX,
        double targetY,
        double targetZ,
        double grace = 0.0)
    {
        double dx = targetX - cartX;
        double dy = targetY - cartY;
        double dz = targetZ - cartZ;
        double maxRange = DollyUnloadRange + Math.Max(0.0, grace);
        return dx * dx + dy * dy + dz * dz <= maxRange * maxRange;
    }

    public static float ComputeWheelFrame(float wheelRotationRad, int maxFrame = 36)
    {
        if (maxFrame <= 0) return 0f;
        const float twoPi = MathF.PI * 2f;
        float wrapped = wheelRotationRad % twoPi;
        if (wrapped < 0f) wrapped += twoPi;
        return (wrapped / twoPi) * maxFrame;
    }

    /// <summary>
    /// Normal vanilla jump impulse is GlobalConstants.BaseJumpForce / 60f (~0.13667).
    /// Scaling initial upward velocity by Sqrt(0.5) halves peak jump height (~0.62 blocks),
    /// preventing players from jumping onto a 1.0-block ledge while pulling a Hand Cart.
    /// </summary>
    public static float ComputeHalvedJumpVelocityY(float baseJumpForce = 8.2f)
    {
        return (baseJumpForce / 60f) * MathF.Sqrt(0.5f);
    }

    public static double ClampPulledJumpMotionY(double currentMotionY, float baseJumpForce = 8.2f)
    {
        double cap = ComputeHalvedJumpVelocityY(baseJumpForce);
        return currentMotionY > cap ? cap : currentMotionY;
    }

    /// <summary>
    /// Evaluates whether the cart at <paramref name="currentY"/> can step onto a surface at
    /// <paramref name="groundTopY"/> (allowing drops and climbs &lt;= 0.65m, rejecting 1.0m ledges).
    /// </summary>
    public static CartStepResult EvaluateCartStep(double currentY, double? groundTopY)
    {
        if (!groundTopY.HasValue)
        {
            return new CartStepResult(true, currentY);
        }

        double rise = groundTopY.Value - currentY;
        if (rise > MaxCartStepHeight + 1e-4)
        {
            return new CartStepResult(false, currentY);
        }

        // Allow smooth stepping up <= 0.65m or dropping onto lower terrain.
        return new CartStepResult(true, groundTopY.Value);
    }

    /// <summary>
    /// Computes the trailing two-wheel cart position and yaw behind a puller at (pullerX, pullerZ).
    /// At Yaw=0, handles point toward -Z (EntityPos.GetViewVector(0, 0)), matching EntityShapeRenderer.
    /// </summary>
    public static CartTrailerPose StepTrailerPose(
        double pullerX,
        double pullerZ,
        double cartX,
        double cartZ,
        float currentYaw)
    {
        double dx = pullerX - cartX;
        double dz = pullerZ - cartZ;
        double distSq = dx * dx + dz * dz;
        if (distSq < 1e-8)
        {
            return new CartTrailerPose(cartX, cartZ, currentYaw, 0f);
        }

        double dist = Math.Sqrt(distSq);
        float targetYaw = CraneKinematics.NormalizeYaw((float)Math.Atan2(-dx, -dz));

        double nx = dx / dist;
        double nz = dz / dist;

        double targetX = pullerX - nx * DrawbarLength;
        double targetZ = pullerZ - nz * DrawbarLength;

        double moveX = targetX - cartX;
        double moveZ = targetZ - cartZ;
        double forwardDot = moveX * nx + moveZ * nz;
        float wheelDelta = (float)(forwardDot / WheelRadiusBlocks);

        return new CartTrailerPose(targetX, targetZ, targetYaw, wheelDelta);
    }
}
