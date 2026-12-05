using System;

namespace GalacticStoryCore.Core;

/// <summary>
/// Pure math helpers for the Tier 1 Brass Spyglass fixed 4.5x optical zoom and mouse dampening.
/// </summary>
public static class SpyglassMath
{
    public const float FixedMagnification = 4.5f;
    public const float ZoomTransitionSeconds = 0.18f;
    public const int MinZoomedFovDeg = 10;
    public const int MaxZoomedFovDeg = 60;
    public const int MinZoomedSensitivity = 5;
    public const float SpyglassInfoRangeBlocks = 50f;

    public static float ComputeEdgeHazeIntensity(float normalizedT)
    {
        float t = Math.Clamp(normalizedT, 0f, 1f);
        float t2 = t * t;
        return 0.25f * t2 + 0.75f * (t2 * t2);
    }

    public static int ComputeZoomedFovDegrees(int baseFovDeg, float magnification = FixedMagnification)
    {
        float safeMag = Math.Max(1.0f, magnification);
        double halfBaseRad = Math.Clamp(baseFovDeg, 25, 130) * (Math.PI / 180.0) * 0.5;
        double zoomedRad = 2.0 * Math.Atan(Math.Tan(halfBaseRad) / safeMag);
        int zoomedDeg = (int)Math.Round(zoomedRad * (180.0 / Math.PI));
        return Math.Clamp(zoomedDeg, MinZoomedFovDeg, Math.Min(MaxZoomedFovDeg, baseFovDeg));
    }

    public static float StepZoomAlpha(float currentAlpha, bool aiming, float dt)
    {
        if (float.IsNaN(currentAlpha) || float.IsInfinity(currentAlpha)) currentAlpha = 0f;
        if (dt <= 0f) return Math.Clamp(currentAlpha, 0f, 1f);

        float delta = dt / ZoomTransitionSeconds;
        float next = aiming ? currentAlpha + delta : currentAlpha - delta;
        return Math.Clamp(next, 0f, 1f);
    }

    public static int ComputeInterpolatedFov(int baseFovDeg, float zoomAlpha, float magnification = FixedMagnification)
    {
        float t = SmoothStep(Math.Clamp(zoomAlpha, 0f, 1f));
        int targetFov = ComputeZoomedFovDegrees(baseFovDeg, magnification);
        return (int)Math.Round(baseFovDeg + (targetFov - baseFovDeg) * t);
    }

    public static int ComputeZoomedSensitivity(int baseSensitivity, float zoomAlpha, float magnification = FixedMagnification)
    {
        float t = SmoothStep(Math.Clamp(zoomAlpha, 0f, 1f));
        float safeMag = Math.Max(1.0f, magnification);
        int targetSens = Math.Max(MinZoomedSensitivity, (int)Math.Round(baseSensitivity / safeMag));
        return (int)Math.Round(baseSensitivity + (targetSens - baseSensitivity) * t);
    }

    private static float SmoothStep(float x)
    {
        return x * x * (3f - 2f * x);
    }
}
