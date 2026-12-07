namespace Mechanica.Core;

/// <summary>
/// Parameterizes physical reach and pivot geometry for a crane host variant.
/// </summary>
public readonly struct CraneEnvelopeConfig
{
    public float JibPivotHeight { get; init; }
    public float MinTrolleyOffset { get; init; }
    public float MaxTrolleyOffset { get; init; }
    public float DefaultTrolleyOffset { get; init; }
    public float MinCableDepth { get; init; }
    public float MaxCableDepth { get; init; }
    public float DefaultCableDepth { get; init; }
    public double AnchorCenterOffset { get; init; }

    public static CraneEnvelopeConfig TimberCrane { get; } = new()
    {
        JibPivotHeight = CraneConfig.JibPivotHeight,
        MinTrolleyOffset = CraneConfig.MinTrolleyOffset,
        MaxTrolleyOffset = CraneConfig.MaxTrolleyOffset,
        DefaultTrolleyOffset = CraneConfig.DefaultTrolleyOffset,
        MinCableDepth = CraneConfig.MinCableDepth,
        MaxCableDepth = CraneConfig.MaxCableDepth,
        DefaultCableDepth = CraneConfig.DefaultCableDepth,
        AnchorCenterOffset = 0.5
    };

    public static CraneEnvelopeConfig SailboatDavit { get; } = new()
    {
        JibPivotHeight = 3.55f,
        MinTrolleyOffset = 0.70f,
        MaxTrolleyOffset = 3.35f,
        DefaultTrolleyOffset = 1.55f,
        MinCableDepth = 0.35f,
        MaxCableDepth = 32.0f,
        DefaultCableDepth = 0.90f,
        AnchorCenterOffset = 0.0
    };
}
