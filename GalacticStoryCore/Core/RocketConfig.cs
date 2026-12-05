namespace GalacticStoryCore.Core;

/// <summary>
/// Central tuning constants for the Portable Timber Launch Rail and Bronze Black-Powder Rocket.
/// </summary>
public static class RocketConfig
{
    public const float MinPitchDegrees = 20f;
    public const float MaxPitchDegrees = 85f;
    public const float DefaultPitchDegrees = 55f;
    public const float PitchStepDegrees = 5f;
    public const float YawStepDegrees = 22.5f;
    public const float PlacementYawStepDegrees = 30f;
    public const float MaxAimYawOffsetDegrees = 45f;

    public const float TorchIgniteSeconds = 1.0f;
    public const float FuseDurationSeconds = 1.5f;
    public const float RailGuideLengthBlocks = 1.35f;
    public const float RailClearanceGraceSeconds = 0.15f;

    public const float ExhaustConeLengthBlocks = 3.5f;
    public const float ExhaustConeHalfAngleDeg = 32f;
    public const float ExhaustMaxDamage = 2.5f;
    public const float ExhaustKnockbackSpeed = 0.22f;

    public const float ThrustAccel = 56.0f;
    public const float BurnDurationSeconds = 1.85f;
    public const float Gravity = 9.81f;
    public const float QuadraticDrag = 0.0055f;
    public const float WobbleAngularRateRad = 0.34f;
    public const float DriftRateRadPerSec = 0.11f;
    public const float WindDriftFactor = 0.35f;
    public const float MaxFlightSeconds = 30.0f;

    public const float ImpactBlastRadius = 2.4f;
    public const float ImpactInjureRadius = 5.5f;
}
