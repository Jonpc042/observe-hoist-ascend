using System;
using Mechanica.Entities;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Mechanica.Core;

/// <summary>
/// Probes world block collision boxes and supported entity surfaces (Hoist Cage tops and Sailboat deck floor)
/// beneath the descending crane hook or carried container.
/// </summary>
public static class CraneCollisionService
{
    private const double SkinEpsilon = 0.05;
    private const double PayloadSampleHalfExtent = 0.25;

    public const double SailboatFloorTopOffsetY = 0.02;
    private const double SailboatBeamCenterOffset = 0.0625;
    private const double SailboatMidHalfBeam = 1.06;
    private const double SailboatSternKeel = -2.2;
    private const double SailboatMidSternKeel = -0.8;
    private const double SailboatMidBowKeel = 3.5;
    private const double SailboatBowKeel = 4.8;
    private const double SailboatSternHalfBeam = 0.45;
    private const double SailboatBowHalfBeam = 0.35;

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

    /// <summary>
    /// Finds the highest solid stop surface swept by a descending assembly, combining world block collision
    /// boxes with unlatched <see cref="EntityHoistCage"/> tops and the interior deck bottom of <see cref="EntityBoat"/>.
    /// </summary>
    public static double? FindDescendingStopSurface(
        IWorldAccessor world,
        double worldX,
        double worldZ,
        double prevBottomY,
        double proposedBottomY,
        double sampleHalfExtent,
        int dimension,
        long excludeEntityId = 0)
    {
        if (proposedBottomY >= prevBottomY) return null;

        double? highestSurface = FindGroundSurface(
            world,
            worldX,
            worldZ,
            prevBottomY,
            proposedBottomY,
            sampleHalfExtent,
            dimension);

        var probeCenter = new Vec3d(worldX, (prevBottomY + proposedBottomY) * 0.5, worldZ);
        float horizRange = (float)(6.5 + sampleHalfExtent);
        float vertRange = (float)(Math.Abs(prevBottomY - proposedBottomY) + 4.0);

        Entity[] nearby = world.GetEntitiesAround(
            probeCenter,
            horizRange,
            vertRange,
            e => e.Alive
                && e.EntityId != excludeEntityId
                && e.Pos.Dimension == dimension
                && (e is EntityHoistCage || e is EntityBoat));

        for (int i = 0; i < nearby.Length; i++)
        {
            double? entityTopY = null;
            if (nearby[i] is EntityHoistCage cage)
            {
                entityTopY = ProbeHoistCageTopSurface(
                    worldX,
                    worldZ,
                    sampleHalfExtent,
                    prevBottomY,
                    proposedBottomY,
                    cage.Pos.X,
                    cage.Pos.InternalY,
                    cage.Pos.Z);
            }
            else if (nearby[i] is EntityBoat boat
                && boat.Code?.Path?.StartsWith("boat-sailed", StringComparison.Ordinal) == true)
            {
                entityTopY = ProbeSailboatBottomSurface(
                    worldX,
                    worldZ,
                    sampleHalfExtent,
                    prevBottomY,
                    proposedBottomY,
                    boat.Pos.X,
                    boat.Pos.InternalY,
                    boat.Pos.Z,
                    boat.Pos.Yaw);
            }

            if (entityTopY.HasValue && (!highestSurface.HasValue || entityTopY.Value > highestSurface.Value))
            {
                highestSurface = entityTopY.Value;
            }
        }

        return highestSurface;
    }

    /// <summary>
    /// Tests whether a descending assembly sweeps across the top of a hoist cage / diving bell entity.
    /// </summary>
    public static double? ProbeHoistCageTopSurface(
        double sampleX,
        double sampleZ,
        double sampleHalfExtent,
        double prevBottomY,
        double proposedBottomY,
        double cageX,
        double cageBottomY,
        double cageZ,
        double cageHalfWidth = CraneConfig.HoistCageHalfWidth,
        double cageHeight = CraneConfig.HoistCageHeightBlocks)
    {
        if (proposedBottomY >= prevBottomY) return null;

        double reach = cageHalfWidth + sampleHalfExtent;
        if (Math.Abs(sampleX - cageX) > reach || Math.Abs(sampleZ - cageZ) > reach)
        {
            return null;
        }

        double topY = cageBottomY + cageHeight;
        if (topY <= prevBottomY + SkinEpsilon && topY >= proposedBottomY)
        {
            return topY;
        }

        return null;
    }

    /// <summary>
    /// Returns the half-beam width of the vanilla sailed boat floor at local keel coordinate <paramref name="keel"/>,
    /// or 0 outside the bow/stern floor bounds.
    /// </summary>
    public static double GetSailboatHalfBeamAtKeel(double keel)
    {
        if (keel < SailboatSternKeel || keel > SailboatBowKeel) return 0.0;
        if (keel >= SailboatMidSternKeel && keel <= SailboatMidBowKeel) return SailboatMidHalfBeam;

        if (keel < SailboatMidSternKeel)
        {
            double t = (keel - SailboatSternKeel) / (SailboatMidSternKeel - SailboatSternKeel);
            return SailboatSternHalfBeam + (SailboatMidHalfBeam - SailboatSternHalfBeam) * t;
        }

        double bowT = (keel - SailboatMidBowKeel) / (SailboatBowKeel - SailboatMidBowKeel);
        return SailboatMidHalfBeam + (SailboatBowHalfBeam - SailboatMidHalfBeam) * bowT;
    }

    /// <summary>
    /// Tests whether any footprint sample point of a descending assembly lies over the interior deck floor of a sailed boat
    /// and sweeps across the floor top plane without catching outside the gunwales.
    /// </summary>
    public static double? ProbeSailboatBottomSurface(
        double worldX,
        double worldZ,
        double sampleHalfExtent,
        double prevBottomY,
        double proposedBottomY,
        double boatX,
        double boatBottomY,
        double boatZ,
        float boatYaw)
    {
        if (proposedBottomY >= prevBottomY) return null;

        double topY = boatBottomY + SailboatFloorTopOffsetY;
        if (topY > prevBottomY + SkinEpsilon || topY < proposedBottomY)
        {
            return null;
        }

        double cos = Math.Cos(boatYaw);
        double sin = Math.Sin(boatYaw);
        int sampleCount = sampleHalfExtent > 0.0 ? 5 : 1;

        for (int i = 0; i < sampleCount; i++)
        {
            (double sx, double sz) = GetSamplePoint(worldX, worldZ, i, sampleHalfExtent);
            double dx = sx - boatX;
            double dz = sz - boatZ;
            double beam = dx * cos - dz * sin;
            double keel = dx * sin + dz * cos;
            double halfBeam = GetSailboatHalfBeamAtKeel(keel);
            if (halfBeam > 0.0 && Math.Abs(beam - SailboatBeamCenterOffset) <= halfBeam)
            {
                return topY;
            }
        }

        return null;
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
