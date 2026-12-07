using System;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace Mechanica.Core;

public enum CraneHostKind : byte
{
    Block = 0,
    EntitySlot = 1
}

/// <summary>
/// Unified identity for any crane host: either a grid-aligned BlockEntity (Timber Derrick Crane)
/// or an attachment-slot-mounted crane on an entity (Sailboat Davit Crane).
/// </summary>
public readonly struct CraneHostId : IEquatable<CraneHostId>
{
    public CraneHostKind Kind { get; }
    public int X { get; }
    public int Y { get; }
    public int Z { get; }
    public int Dim { get; }
    public long EntityId { get; }
    public int SlotIndex { get; }

    public bool IsValid => Kind == CraneHostKind.EntitySlot ? EntityId != 0 && SlotIndex >= 0 : (X != 0 || Y != 0 || Z != 0 || Dim != 0);

    private CraneHostId(CraneHostKind kind, int x, int y, int z, int dim, long entityId, int slotIndex)
    {
        Kind = kind;
        X = x;
        Y = y;
        Z = z;
        Dim = dim;
        EntityId = entityId;
        SlotIndex = slotIndex;
    }

    public static CraneHostId ForBlock(BlockPos pos)
    {
        return new CraneHostId(CraneHostKind.Block, pos.X, pos.InternalY, pos.Z, pos.dimension, 0, -1);
    }

    public static CraneHostId ForBlock(int x, int y, int z, int dim)
    {
        return new CraneHostId(CraneHostKind.Block, x, y, z, dim, 0, -1);
    }

    public static CraneHostId ForEntitySlot(long entityId, int slotIndex)
    {
        return new CraneHostId(CraneHostKind.EntitySlot, 0, 0, 0, 0, entityId, slotIndex);
    }

    public BlockPos ToBlockPos() => new(X, Y, Z, Dim);

    public void ToTreeAttributes(ITreeAttribute tree)
    {
        tree.SetInt("craneHostKind", (int)Kind);
        if (Kind == CraneHostKind.Block)
        {
            tree.SetInt("craneX", X);
            tree.SetInt("craneY", Y);
            tree.SetInt("craneZ", Z);
            tree.SetInt("craneDim", Dim);
            tree.SetLong("craneEntityId", 0);
            tree.SetInt("craneSlotIndex", -1);
        }
        else
        {
            tree.SetLong("craneEntityId", EntityId);
            tree.SetInt("craneSlotIndex", SlotIndex);
            tree.SetInt("craneX", 0);
            tree.SetInt("craneY", 0);
            tree.SetInt("craneZ", 0);
            tree.SetInt("craneDim", 0);
        }
    }

    public static CraneHostId FromTreeAttributes(ITreeAttribute tree)
    {
        int kindInt = tree.GetInt("craneHostKind", (int)CraneHostKind.Block);
        if (kindInt == (int)CraneHostKind.EntitySlot)
        {
            return ForEntitySlot(tree.GetLong("craneEntityId", 0), tree.GetInt("craneSlotIndex", -1));
        }

        return ForBlock(
            tree.GetInt("craneX", 0),
            tree.GetInt("craneY", 0),
            tree.GetInt("craneZ", 0),
            tree.GetInt("craneDim", 0));
    }

    public bool Equals(CraneHostId other)
    {
        return Kind == other.Kind
            && X == other.X
            && Y == other.Y
            && Z == other.Z
            && Dim == other.Dim
            && EntityId == other.EntityId
            && SlotIndex == other.SlotIndex;
    }

    public override bool Equals(object? obj) => obj is CraneHostId other && Equals(other);

    public override int GetHashCode()
    {
        return HashCode.Combine((int)Kind, X, Y, Z, Dim, EntityId, SlotIndex);
    }

    public static bool operator ==(CraneHostId left, CraneHostId right) => left.Equals(right);
    public static bool operator !=(CraneHostId left, CraneHostId right) => !left.Equals(right);

    public override string ToString()
    {
        return Kind == CraneHostKind.EntitySlot
            ? $"EntitySlot({EntityId}:{SlotIndex})"
            : $"Block({X},{Y},{Z},d{Dim})";
    }
}
