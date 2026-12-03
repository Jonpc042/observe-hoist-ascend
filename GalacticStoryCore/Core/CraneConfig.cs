namespace GalacticStoryCore.Core;

/// <summary>
/// Physical envelope and motion constants for the Tier 1 Pivoting Timber Derrick Crane.
/// </summary>
public static class CraneConfig
{
    public const float MastHeightBlocks = 4.0f;
    public const float JibPivotHeight = 3.65f;
    public const float JibLengthBlocks = 4.0f;

    public const float MinTrolleyOffset = 1.15f;
    public const float MaxTrolleyOffset = 4.0f;
    public const float DefaultTrolleyOffset = 2.0f;

    public const float MinCableDepth = 0.5f;
    public const float MaxCableDepth = 32.0f;
    public const float DefaultCableDepth = 1.25f;

    public const float RotateSpeedRadPerSec = 1.1f;
    public const float TrolleySpeedBlocksPerSec = 2.0f;
    public const float TrolleyScrollStepBlocks = 0.35f;
    public const float CableSpeedBlocksPerSec = 3.5f;
    public const float SoloWinchAscendSpeedBlocksPerSec = 4.2f;
    public const float SoloWinchDescendSpeedBlocksPerSec = 8.0f;
    public const float SoloWinchSpeedBlocksPerSec = SoloWinchAscendSpeedBlocksPerSec;
    public const float UnderwaterSpeedMultiplier = 0.5f;

    public const float CounterweightArmOffset = 0.95f;
    public const float CounterweightTopDrop = 0.45f;
    public const float CounterweightStrokeBlocks = 2.5f;

    public const float HoistCageHeightBlocks = 2.25f;
    public const float HoistCageHalfWidth = 0.55f;
    public const float HookToCageTopOffset = 0.05f;
    public const float HoistCageAssemblyBottomOffset = HoistCageHeightBlocks + HookToCageTopOffset;
    public const double HoistCageCollisionSampleHalfExtent = 0.45;
    public const float ElevatorFallbackExitOffset = 1.75f;
    public const float DivingBellExitDownOffset = 1.80f;
    public const float DivingBellFallbackHorizOffset = 1.25f;

    public const float DivingBellMaxAirSeconds = 180.0f;
    public const float DivingBellRefillRatePerSec = 45.0f;
    public const float DivingBellLungRefillRateSecPerSec = 10.0f;
    public const float PlayerOxygenUnitsPerSecond = 1000.0f;
    public const float DivingBellWarnLowRatio = 0.30f;
    public const float DivingBellWarnCriticalRatio = 0.10f;
    public const int DivingBellSealsRequired = 3;

    /// <summary>
    /// Vertical gap between the hook tip and the top of a carried 1x1x1 container block.
    /// </summary>
    public const float HookToPayloadTopOffset = 0.1f;

    /// <summary>
    /// Vertical offset from the hook reference origin (Y=0 in hook.json) to the bottom of HookCrossbar (-4.5 voxels).
    /// </summary>
    public const float EmptyHookBottomOffset = 4.5f / 16f;

    public static float GetAssemblyBottomOffset(bool hasPayload)
    {
        return hasPayload ? (1.0f + HookToPayloadTopOffset) : EmptyHookBottomOffset;
    }

    public static float GetAssemblyBottomOffset(bool hasBlockPayload, bool hasLatchedEntity)
    {
        return hasLatchedEntity ? HoistCageAssemblyBottomOffset : GetAssemblyBottomOffset(hasBlockPayload);
    }
}
