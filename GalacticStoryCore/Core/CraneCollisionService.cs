using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace GalacticStoryCore.Core;

/// <summary>
/// Probes world block collision boxes beneath the descending crane hook or carried container.
/// </summary>
public static class CraneCollisionService
{
    private const double SkinEpsilon = 0.05;
    private const double PayloadSampleHalfExtent = 0.25;

    /// <summary>
    /// Finds the highest solid collision top Y swept by the hook or carried container between
    /// <paramref name="prevBottomY"/> and <paramref name="proposedBottomY"/>.
    /// Returns null if unobstructed or if not moving downward.
    /// </summary>
    public static double? FindGroundSurface(
        IWorldAccessor world,
        double worldX,
        double worldZ,
        double prevBottomY,
        double proposedBottomY,
        bool hasPayload,
        int dimension)
    {
        return FindGroundSurface(
            world,
            worldX,
            worldZ,
            prevBottomY,
            proposedBottomY,
            hasPayload ? PayloadSampleHalfExtent : 0.0,
            dimension);
    }

    /// <summary>
    /// Finds the highest solid collision top Y swept by a descending assembly with the specified footprint half-extent.
    /// </summary>
    public static double? FindGroundSurface(
        IWorldAccessor world,
        double worldX,
        double worldZ,
        double prevBottomY,
        double proposedBottomY,
        double sampleHalfExtent,
        int dimension)
    {
        if (proposedBottomY >= prevBottomY) return null;

        IBlockAccessor ba = world.BlockAccessor;
        double? highestSurface = null;

        int sampleCount = sampleHalfExtent > 0.0 ? 5 : 1;
        for (int i = 0; i < sampleCount; i++)
        {
            (double sx, double sz) = GetSamplePoint(worldX, worldZ, i, sampleHalfExtent);
            int bx = (int)Math.Floor(sx);
            int bz = (int)Math.Floor(sz);

            int yStart = (int)Math.Floor(prevBottomY + SkinEpsilon);
            int yEnd = (int)Math.Floor(proposedBottomY);

            var pos = new BlockPos(bx, yStart, bz, dimension);
            for (int y = yStart; y >= yEnd; y--)
            {
                pos.Y = y;
                if (!ba.IsValidPos(pos)) continue;

                Block block = ba.GetBlock(pos);
                Cuboidf[]? boxes = block.GetCollisionBoxes(ba, pos);
                if (boxes == null || boxes.Length == 0) continue;

                for (int b = 0; b < boxes.Length; b++)
                {
                    Cuboidf box = boxes[b];
                    double topY = y + box.Y2;
                    if (topY <= prevBottomY + SkinEpsilon && topY >= proposedBottomY)
                    {
                        if (!highestSurface.HasValue || topY > highestSurface.Value)
                        {
                            highestSurface = topY;
                        }
                    }
                }
            }
        }

        return highestSurface;
    }

    private static (double X, double Z) GetSamplePoint(double cx, double cz, int index, double halfExtent)
    {
        return index switch
        {
            0 => (cx, cz),
            1 => (cx - halfExtent, cz - halfExtent),
            2 => (cx + halfExtent, cz - halfExtent),
            3 => (cx - halfExtent, cz + halfExtent),
            _ => (cx + halfExtent, cz + halfExtent)
        };
    }
}
