using System;

namespace GalacticStoryCore.Core;

/// <summary>
/// Normalized directional input state driven by the mounted operator.
/// </summary>
public sealed class CraneInputState : IEquatable<CraneInputState>
{
    public sbyte RotateDir { get; set; }
    public sbyte TrolleyDir { get; set; }
    public sbyte CableDir { get; set; }

    public bool IsActive => RotateDir != 0 || TrolleyDir != 0 || CableDir != 0;

    public void Reset()
    {
        RotateDir = 0;
        TrolleyDir = 0;
        CableDir = 0;
    }

    public CraneInputState Clone()
    {
        return new CraneInputState
        {
            RotateDir = RotateDir,
            TrolleyDir = TrolleyDir,
            CableDir = CableDir
        };
    }

    public bool Equals(CraneInputState? other)
    {
        if (other is null) return false;
        return RotateDir == other.RotateDir
            && TrolleyDir == other.TrolleyDir
            && CableDir == other.CableDir;
    }

    public override bool Equals(object? obj) => Equals(obj as CraneInputState);

    public override int GetHashCode() => HashCode.Combine(RotateDir, TrolleyDir, CableDir);
}
