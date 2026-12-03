using System;

namespace GalacticStoryCore.Core;

/// <summary>
/// Pure kinematic helpers for crane motion, bounds clamping, and grid alignment.
/// Decoupled from client rendering so Tier 1 unit tests run without Vintage Story runtime.
/// </summary>
public static class CraneKinematics
{
    public const float TwoPi = MathF.PI * 2f;
    public const float HalfPi = MathF.PI * 0.5f;

    public static float NormalizeYaw(float yaw)
    {
        if (float.IsNaN(yaw) || float.IsInfinity(yaw)) return 0f;
        float wrapped = yaw % TwoPi;
        if (wrapped < 0f) wrapped += TwoPi;
        if (wrapped >= TwoPi) wrapped = 0f;
        return wrapped;
    }

    public static float ClampTrolley(float offset)
    {
        return Math.Clamp(offset, CraneConfig.MinTrolleyOffset, CraneConfig.MaxTrolleyOffset);
    }

    public static float ClampCableDepth(float depth)
    {
        return Math.Clamp(depth, CraneConfig.MinCableDepth, CraneConfig.MaxCableDepth);
    }

    /// <summary>
    /// Advances crane pose by <paramref name="dt"/> seconds under <paramref name="input"/>.
    /// Returns true if any pose axis changed.
    /// </summary>
    public static bool Step(CraneState state, CraneInputState input, float dt)
    {
        if (dt <= 0f || !input.IsActive) return false;

        float prevYaw = state.Yaw;
        float prevTrolley = state.TrolleyOffset;
        float prevCable = state.CableDepth;

        if (input.RotateDir != 0)
        {
            int dir = Math.Sign(input.RotateDir);
            state.Yaw = NormalizeYaw(state.Yaw + dir * CraneConfig.RotateSpeedRadPerSec * dt);
        }

        if (input.TrolleyDir != 0)
        {
            int dir = Math.Sign(input.TrolleyDir);
            state.TrolleyOffset = ClampTrolley(state.TrolleyOffset + dir * CraneConfig.TrolleySpeedBlocksPerSec * dt);
        }

        if (input.CableDir != 0)
        {
            int dir = Math.Sign(input.CableDir);
            state.CableDepth = ClampCableDepth(state.CableDepth + dir * CraneConfig.CableSpeedBlocksPerSec * dt);
        }

        return Math.Abs(state.Yaw - prevYaw) > 1e-6f
            || Math.Abs(state.TrolleyOffset - prevTrolley) > 1e-6f
            || Math.Abs(state.CableDepth - prevCable) > 1e-6f;
    }

    /// <summary>
    /// Computes the world-space hook tip position for a crane anchored at block/world origin (anchorX, anchorY, anchorZ).
    /// Jib extends along +Z at Yaw = 0 and rotates around +Y.
    /// </summary>
    public static (double X, double Y, double Z) ComputeHookWorldPos(
        double anchorX,
        double anchorY,
        double anchorZ,
        float yaw,
        float trolleyOffset,
        float cableDepth)
    {
        double sinY = Math.Sin(yaw);
        double cosY = Math.Cos(yaw);

        double x = anchorX + 0.5 + sinY * trolleyOffset;
        double y = anchorY + CraneConfig.JibPivotHeight - cableDepth;
        double z = anchorZ + 0.5 + cosY * trolleyOffset;
        return (x, y, z);
    }

    /// <summary>
    /// Computes the world-space vertical center of a 1x1x1 container suspended below the hook tip.
    /// </summary>
    public static double ComputeCarriedPayloadCenterY(double hookY)
    {
        return hookY - 0.5 - CraneConfig.HookToPayloadTopOffset;
    }

    /// <summary>
    /// Computes the world-space bottom Y of either the empty hook crossbar or a carried 1x1x1 container.
    /// </summary>
    public static double ComputeAssemblyBottomY(double anchorY, float cableDepth, bool hasPayload)
    {
        return anchorY + CraneConfig.JibPivotHeight - cableDepth - CraneConfig.GetAssemblyBottomOffset(hasPayload);
    }

    /// <summary>
    /// Clamps downward cable extension against a detected solid surface top Y without lifting an already-lowered cable.
    /// </summary>
    public static float ClampCableDepthToSurface(
        double anchorY,
        float prevCableDepth,
        float proposedCableDepth,
        bool hasPayload,
        double? surfaceTopY)
    {
        if (proposedCableDepth <= prevCableDepth || !surfaceTopY.HasValue)
        {
            return ClampCableDepth(proposedCableDepth);
        }

        float maxDepth = (float)((anchorY + CraneConfig.JibPivotHeight)
            - (surfaceTopY.Value + CraneConfig.GetAssemblyBottomOffset(hasPayload)));

        return ClampCableDepth(Math.Min(proposedCableDepth, Math.Max(prevCableDepth, maxDepth)));
    }

    /// <summary>
    /// Computes the continuous world yaw of a carried container preserving its original facing plus jib delta.
    /// </summary>
    public static float ComputeRotatedPayloadYaw(float originalMeshAngle, float pickupJibYaw, float currentJibYaw)
    {
        return NormalizeYaw(originalMeshAngle + (currentJibYaw - pickupJibYaw));
    }

    /// <summary>
    /// Computes the snapped 90-degree cardinal yaw for placing a carried container onto the block grid.
    /// </summary>
    public static float ComputePlacedPayloadYaw(float originalMeshAngle, float pickupJibYaw, float currentJibYaw)
    {
        return SnapYawToCardinal(ComputeRotatedPayloadYaw(originalMeshAngle, pickupJibYaw, currentJibYaw));
    }

    /// <summary>
    /// Snaps an arbitrary yaw angle to the nearest 90-degree cardinal angle in [0, 2*PI).
    /// </summary>
    public static float SnapYawToCardinal(float yaw)
    {
        float normalized = NormalizeYaw(yaw);
        int quadrant = (int)MathF.Round(normalized / HalfPi) % 4;
        if (quadrant < 0) quadrant += 4;
        return quadrant * HalfPi;
    }

    /// <summary>
    /// Converts continuous world coordinates to Vintage Story integer block grid coordinates.
    /// </summary>
    public static (int X, int Y, int Z) WorldToBlockCoords(double x, double y, double z)
    {
        return ((int)Math.Floor(x), (int)Math.Floor(y), (int)Math.Floor(z));
    }
}
