using System;

namespace GalacticStoryCore.Core;

/// <summary>
/// Pure validation and speed scaling rules for shaping quartz lenses on vanilla Grinding Wheels.
/// </summary>
public static class LensGrindingLogic
{
    public const float MinWheelSpeed = 0.05f;
    public const float BaseGrindSeconds = 3.0f;
    public const float MinSpeedFactor = 0.5f;
    public const float MaxSpeedFactor = 2.5f;

    public static bool IsValidLensBlankCode(string? assetCode)
    {
        if (string.IsNullOrWhiteSpace(assetCode)) return false;
        string code = StripDomain(assetCode);

        return code.Equals("clearquartz", StringComparison.OrdinalIgnoreCase)
            || code.Equals("glass-plain", StringComparison.OrdinalIgnoreCase)
            || code.StartsWith("glassslab-plain", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsValidAbrasiveCode(string? assetCode)
    {
        if (string.IsNullOrWhiteSpace(assetCode)) return false;
        string code = StripDomain(assetCode);

        return code.StartsWith("sand-", StringComparison.OrdinalIgnoreCase)
            || code.Equals("sand", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsWheelSpinning(float wheelTrueSpeed)
    {
        return !float.IsNaN(wheelTrueSpeed) && !float.IsInfinity(wheelTrueSpeed) && MathF.Abs(wheelTrueSpeed) >= MinWheelSpeed;
    }

    public static float ComputeGrindDurationSeconds(float wheelTrueSpeed)
    {
        float factor = Math.Clamp(MathF.Abs(wheelTrueSpeed) * 2.5f, MinSpeedFactor, MaxSpeedFactor);
        return BaseGrindSeconds / factor;
    }

    private static string StripDomain(string assetCode)
    {
        int colon = assetCode.IndexOf(':');
        return colon >= 0 ? assetCode[(colon + 1)..] : assetCode;
    }
}
