using System;

namespace Mechanica.Core;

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
        return ClampTrolley(offset, CraneEnvelopeConfig.TimberCrane);
    }

    public static float ClampTrolley(float offset, CraneEnvelopeConfig envelope)
    {
        return Math.Clamp(offset, envelope.MinTrolleyOffset, envelope.MaxTrolleyOffset);
    }

    public static float ClampCableDepth(float depth)
    {
        return ClampCableDepth(depth, CraneEnvelopeConfig.TimberCrane);
    }

    public static float ClampCableDepth(float depth, CraneEnvelopeConfig envelope)
    {
        return Math.Clamp(depth, envelope.MinCableDepth, envelope.MaxCableDepth);
    }

    /// <summary>
    /// Advances crane pose by <paramref name="dt"/> seconds under <paramref name="input"/>.
    /// Returns true if any pose axis changed.
    /// </summary>
    public static bool Step(CraneState state, CraneInputState input, float dt)
    {
        return Step(state, input, dt, CraneEnvelopeConfig.TimberCrane);
    }

    /// <summary>
    /// Advances crane pose by <paramref name="dt"/> seconds under <paramref name="input"/>
    /// bounded by <paramref name="envelope"/>. Returns true if any pose axis changed.
    /// </summary>
    public static bool Step(CraneState state, CraneInputState input, float dt, CraneEnvelopeConfig envelope)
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
            state.TrolleyOffset = ClampTrolley(state.TrolleyOffset + dir * CraneConfig.TrolleySpeedBlocksPerSec * dt, envelope);
        }

        if (input.CableDir != 0)
        {
            int dir = Math.Sign(input.CableDir);
            state.CableDepth = ClampCableDepth(state.CableDepth + dir * CraneConfig.CableSpeedBlocksPerSec * dt, envelope);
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
        return ComputeHookWorldPos(
            anchorX,
            anchorY,
            anchorZ,
            yaw,
            trolleyOffset,
            cableDepth,
            CraneEnvelopeConfig.TimberCrane);
    }

    /// <summary>
    /// Computes the world-space hook tip position using an explicit crane envelope configuration.
    /// </summary>
    public static (double X, double Y, double Z) ComputeHookWorldPos(
        double anchorX,
        double anchorY,
        double anchorZ,
        float worldYaw,
        float trolleyOffset,
        float cableDepth,
        CraneEnvelopeConfig envelope)
    {
        double sinY = Math.Sin(worldYaw);
        double cosY = Math.Cos(worldYaw);

        double x = anchorX + envelope.AnchorCenterOffset + sinY * trolleyOffset;
        double y = anchorY + envelope.JibPivotHeight - cableDepth;
        double z = anchorZ + envelope.AnchorCenterOffset + cosY * trolleyOffset;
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
    /// Computes the world-space bottom Y of a hoist cage or diving bell suspended below the hook tip.
    /// </summary>
    public static double ComputeLatchedCageBottomY(double hookY)
    {
        return hookY - CraneConfig.HoistCageAssemblyBottomOffset;
    }

    /// <summary>
    /// Computes the rear counter-jib cable drop distance using the inverse 2.5-block compound pulley stroke.
    /// </summary>
    public static float ComputeCounterweightDrop(float cableDepth)
    {
        float t = Math.Clamp(
            (cableDepth - CraneConfig.MinCableDepth) / (CraneConfig.MaxCableDepth - CraneConfig.MinCableDepth),
            0f,
            1f);
        return CraneConfig.CounterweightTopDrop + (1f - t) * CraneConfig.CounterweightStrokeBlocks;
    }

    /// <summary>
    /// Advances crane cable depth from inside an occupied, counterweighted hoist cage or diving bell.
    /// climbDir &gt; 0 ascends at 4.2 blocks/s; climbDir &lt; 0 descends at 8.0 blocks/s.
    /// </summary>
    public static bool StepSoloWinch(CraneState state, int climbDir, float dt)
    {
        return StepSoloWinch(state, climbDir, dt, state.HasCounterweight, CraneEnvelopeConfig.TimberCrane);
    }

    public static bool StepSoloWinch(
        CraneState state,
        int climbDir,
        float dt,
        bool hasCounterweight,
        CraneEnvelopeConfig envelope)
    {
        if (dt <= 0f || climbDir == 0 || !hasCounterweight || !state.HasLatchedEntity)
        {
            return false;
        }

        float prevCable = state.CableDepth;
        int depthSign = climbDir > 0 ? -1 : 1;
        float speed = climbDir > 0
            ? CraneConfig.SoloWinchAscendSpeedBlocksPerSec
            : CraneConfig.SoloWinchDescendSpeedBlocksPerSec;
        state.CableDepth = ClampCableDepth(state.CableDepth + depthSign * speed * dt, envelope);
        return Math.Abs(state.CableDepth - prevCable) > 1e-6f;
    }

    /// <summary>
    /// Returns true when a Sailboat Davit is extended beyond its stowed cable depth or carrying Cargo,
    /// which locks the Sailboat's sail in the furled position.
    /// </summary>
    public static bool IsDavitExtendedForSailLock(float cableDepth, bool hasAnyPayload, CraneEnvelopeConfig envelope)
    {
        return hasAnyPayload || cableDepth > envelope.DefaultCableDepth + 0.15f;
    }

    /// <summary>
    /// Computes a normalized XZ horizontal look direction from a 3D view vector,
    /// falling back to the entity's yaw when looking nearly straight up or down.
    /// </summary>
    public static (double X, double Z) ComputeHorizontalLookDir(float viewX, float viewZ, float fallbackYaw)
    {
        double lenSq = (double)viewX * viewX + (double)viewZ * viewZ;
        if (lenSq > 1e-4)
        {
            double len = Math.Sqrt(lenSq);
            return (viewX / len, viewZ / len);
        }

        return (-Math.Sin(fallbackYaw), -Math.Cos(fallbackYaw));
    }

    /// <summary>
    /// Scores a candidate safe dismount landing coordinate (lower is better),
    /// strongly favoring solid ledges in the direction the rider is looking and dry ground unless submerged in a diving bell.
    /// </summary>
    public static double ScoreDismountCandidate(
        double cageX,
        double cageY,
        double cageZ,
        double candX,
        double candY,
        double candZ,
        double lookX,
        double lookZ,
        bool isFluid,
        bool preferDry)
    {
        double dx = candX - cageX;
        double dz = candZ - cageZ;
        double horizDist = Math.Sqrt(dx * dx + dz * dz);
        double alignment = horizDist > 1e-6 ? (dx * lookX + dz * lookZ) / horizDist : 0.0;
        double fluidPenalty = (preferDry && isFluid) ? 4.0 : 0.0;
        return horizDist + Math.Abs(candY - cageY) * 0.75 - alignment * 1.8 + fluidPenalty;
    }

    /// <summary>
    /// Computes the world-space bottom Y of either the empty hook crossbar or a carried 1x1x1 container.
    /// </summary>
    public static double ComputeAssemblyBottomY(double anchorY, float cableDepth, bool hasPayload)
    {
        return ComputeAssemblyBottomY(anchorY, cableDepth, CraneConfig.GetAssemblyBottomOffset(hasPayload));
    }

    /// <summary>
    /// Computes the world-space bottom Y using an explicit suspended assembly bottom offset and envelope.
    /// </summary>
    public static double ComputeAssemblyBottomY(double anchorY, float cableDepth, float assemblyBottomOffset)
    {
        return ComputeAssemblyBottomY(anchorY, cableDepth, assemblyBottomOffset, CraneEnvelopeConfig.TimberCrane);
    }

    public static double ComputeAssemblyBottomY(
        double anchorY,
        float cableDepth,
        float assemblyBottomOffset,
        CraneEnvelopeConfig envelope)
    {
        return anchorY + envelope.JibPivotHeight - cableDepth - assemblyBottomOffset;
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
        return ClampCableDepthToSurface(
            anchorY,
            prevCableDepth,
            proposedCableDepth,
            CraneConfig.GetAssemblyBottomOffset(hasPayload),
            surfaceTopY,
            CraneEnvelopeConfig.TimberCrane);
    }

    /// <summary>
    /// Clamps downward cable extension against a detected solid surface top Y using an explicit assembly offset.
    /// </summary>
    public static float ClampCableDepthToSurface(
        double anchorY,
        float prevCableDepth,
        float proposedCableDepth,
        float assemblyBottomOffset,
        double? surfaceTopY)
    {
        return ClampCableDepthToSurface(
            anchorY,
            prevCableDepth,
            proposedCableDepth,
            assemblyBottomOffset,
            surfaceTopY,
            CraneEnvelopeConfig.TimberCrane);
    }

    public static float ClampCableDepthToSurface(
        double anchorY,
        float prevCableDepth,
        float proposedCableDepth,
        float assemblyBottomOffset,
        double? surfaceTopY,
        CraneEnvelopeConfig envelope)
    {
        if (proposedCableDepth <= prevCableDepth || !surfaceTopY.HasValue)
        {
            return ClampCableDepth(proposedCableDepth, envelope);
        }

        float maxDepth = (float)((anchorY + envelope.JibPivotHeight)
            - (surfaceTopY.Value + assemblyBottomOffset));

        return ClampCableDepth(Math.Min(proposedCableDepth, Math.Max(prevCableDepth, maxDepth)), envelope);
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
