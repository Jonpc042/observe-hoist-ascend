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
    public const float CableSpeedBlocksPerSec = 3.5f;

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
}
