using System;
using GalacticStoryCore.Core;
using GalacticStoryCore.Payload;
using Vintagestory.API.Datastructures;

namespace GalacticStoryCore.Tests;

public class CraneKinematicsTests
{
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(MathF.PI, MathF.PI)]
    [InlineData(-MathF.PI * 0.5f, MathF.PI * 1.5f)]
    [InlineData(MathF.PI * 2.5f, MathF.PI * 0.5f)]
    [InlineData(float.NaN, 0f)]
    [InlineData(float.PositiveInfinity, 0f)]
    public void NormalizeYaw_WrapsIntoCanonicalRange(float input, float expected)
    {
        float actual = CraneKinematics.NormalizeYaw(input);
        Assert.InRange(actual, 0f, CraneKinematics.TwoPi - 1e-6f);
        Assert.Equal(expected, actual, 4);
    }

    [Theory]
    [InlineData(0.1f, CraneConfig.MinTrolleyOffset)]
    [InlineData(1.15f, 1.15f)]
    [InlineData(2.75f, 2.75f)]
    [InlineData(4.0f, 4.0f)]
    [InlineData(9.9f, CraneConfig.MaxTrolleyOffset)]
    public void ClampTrolley_EnforcesMastClearanceAndReach(float input, float expected)
    {
        Assert.Equal(expected, CraneKinematics.ClampTrolley(input), 5);
    }

    [Theory]
    [InlineData(-2.0f, CraneConfig.MinCableDepth)]
    [InlineData(0.5f, 0.5f)]
    [InlineData(16.0f, 16.0f)]
    [InlineData(32.0f, 32.0f)]
    [InlineData(45.0f, CraneConfig.MaxCableDepth)]
    public void ClampCableDepth_Enforces32BlockDropLimit(float input, float expected)
    {
        Assert.Equal(expected, CraneKinematics.ClampCableDepth(input), 5);
    }

    [Fact]
    public void Step_AdvancesAndClampsPose()
    {
        var state = new CraneState
        {
            Yaw = 0f,
            TrolleyOffset = 3.5f,
            CableDepth = 31.0f
        };
        var input = new CraneInputState
        {
            RotateDir = -1,
            TrolleyDir = 1,
            CableDir = 1
        };

        bool changed = CraneKinematics.Step(state, input, 1.0f);

        Assert.True(changed);
        Assert.Equal(CraneKinematics.NormalizeYaw(-CraneConfig.RotateSpeedRadPerSec), state.Yaw, 4);
        Assert.Equal(CraneConfig.MaxTrolleyOffset, state.TrolleyOffset, 5);
        Assert.Equal(CraneConfig.MaxCableDepth, state.CableDepth, 5);
    }

    [Fact]
    public void Step_WhenIdleOrZeroDt_ReturnsFalse()
    {
        var state = new CraneState();
        var input = new CraneInputState();

        Assert.False(CraneKinematics.Step(state, input, 0.05f));

        input.RotateDir = 1;
        Assert.False(CraneKinematics.Step(state, input, 0f));
    }

    [Theory]
    [InlineData(0f, 3.0f, 2.0f, 10.5, 101.65, 23.5)]
    [InlineData(MathF.PI * 0.5f, 3.0f, 2.0f, 13.5, 101.65, 20.5)]
    [InlineData(MathF.PI, 3.0f, 2.0f, 10.5, 101.65, 17.5)]
    [InlineData(MathF.PI * 1.5f, 3.0f, 2.0f, 7.5, 101.65, 20.5)]
    public void ComputeHookWorldPos_MatchesFourCardinalDirections(
        float yaw,
        float trolley,
        float cable,
        double expectedX,
        double expectedY,
        double expectedZ)
    {
        var (x, y, z) = CraneKinematics.ComputeHookWorldPos(10, 100, 20, yaw, trolley, cable);

        Assert.Equal(expectedX, x, 4);
        Assert.Equal(expectedY, y, 4);
        Assert.Equal(expectedZ, z, 4);
    }

    [Theory]
    [InlineData(0.2f, 0f)]
    [InlineData(1.4f, MathF.PI * 0.5f)]
    [InlineData(3.0f, MathF.PI)]
    [InlineData(4.8f, MathF.PI * 1.5f)]
    [InlineData(6.2f, 0f)]
    public void SnapYawToCardinal_PicksNearest90Degrees(float yaw, float expected)
    {
        Assert.Equal(expected, CraneKinematics.SnapYawToCardinal(yaw), 4);
    }

    [Theory]
    [InlineData(10.9, 5.1, 20.01, 10, 5, 20)]
    [InlineData(-0.1, 0.0, -1.9, -1, 0, -2)]
    public void WorldToBlockCoords_UsesFloorForNegativeCoords(
        double wx, double wy, double wz,
        int bx, int by, int bz)
    {
        var (x, y, z) = CraneKinematics.WorldToBlockCoords(wx, wy, wz);
        Assert.Equal((bx, by, bz), (x, y, z));
    }

    [Fact]
    public void CraneState_RoundTripsThroughTreeAttributes()
    {
        var original = new CraneState
        {
            Yaw = 1.25f,
            TrolleyOffset = 3.25f,
            CableDepth = 12.5f,
            Payload = new CranePayloadData
            {
                BlockCode = "game:chest-east",
                AttributesBytes = new byte[] { 1, 2, 3, 4 },
                OriginalMeshAngle = 1.5707964f,
                PickupJibYaw = 0.75f
            }
        };

        var tree = new TreeAttribute();
        original.ToTreeAttributes(tree);

        var restored = new CraneState();
        restored.FromTreeAttributes(tree);

        Assert.Equal(original.Yaw, restored.Yaw, 4);
        Assert.Equal(original.TrolleyOffset, restored.TrolleyOffset, 4);
        Assert.Equal(original.CableDepth, restored.CableDepth, 4);
        Assert.NotNull(restored.Payload);
        Assert.Equal("game:chest-east", restored.Payload!.BlockCode);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, restored.Payload.AttributesBytes);
        Assert.Equal(original.Payload.OriginalMeshAngle, restored.Payload.OriginalMeshAngle, 4);
        Assert.Equal(original.Payload.PickupJibYaw, restored.Payload.PickupJibYaw, 4);
    }

    [Fact]
    public void ComputeCarriedPayloadCenterY_AccountsForHookOffsetAndHalfBlock()
    {
        double centerY = CraneKinematics.ComputeCarriedPayloadCenterY(10.6);
        Assert.Equal(10.6 - 0.5 - CraneConfig.HookToPayloadTopOffset, centerY, 5);
    }

    [Theory]
    [InlineData(MathF.PI, 0f, 0f, MathF.PI)]
    [InlineData(MathF.PI, 0f, MathF.PI * 0.5f, MathF.PI * 1.5f)]
    [InlineData(MathF.PI * 1.5f, MathF.PI * 0.5f, MathF.PI, 0f)]
    public void ComputePlacedPayloadYaw_PreservesOriginalPlusJibDelta(
        float originalAngle,
        float pickupYaw,
        float releaseYaw,
        float expectedPlacedAngle)
    {
        float actual = CraneKinematics.ComputePlacedPayloadYaw(originalAngle, pickupYaw, releaseYaw);
        Assert.Equal(expectedPlacedAngle, actual, 4);
    }

    [Theory]
    [InlineData(false, 100.0, 2.0, 100.0 + CraneConfig.JibPivotHeight - 2.0 - CraneConfig.EmptyHookBottomOffset)]
    [InlineData(true, 100.0, 2.0, 100.0 + CraneConfig.JibPivotHeight - 2.0 - (1.0 + CraneConfig.HookToPayloadTopOffset))]
    public void ComputeAssemblyBottomY_AccountsForEmptyHookOrPayload(
        bool hasPayload,
        double anchorY,
        float cableDepth,
        double expectedBottomY)
    {
        double actual = CraneKinematics.ComputeAssemblyBottomY(anchorY, cableDepth, hasPayload);
        Assert.Equal(expectedBottomY, actual, 5);
    }

    [Fact]
    public void ClampCableDepthToSurface_StopsDownwardExtensionAtSurface()
    {
        double anchorY = 100.0;
        double surfaceTopY = 100.0;
        float prevDepth = 2.0f;
        float proposedDepth = 3.9f;

        float clampedEmpty = CraneKinematics.ClampCableDepthToSurface(anchorY, prevDepth, proposedDepth, false, surfaceTopY);
        double bottomEmpty = CraneKinematics.ComputeAssemblyBottomY(anchorY, clampedEmpty, false);
        Assert.Equal(surfaceTopY, bottomEmpty, 4);

        float clampedLoaded = CraneKinematics.ClampCableDepthToSurface(anchorY, 1.5f, 3.5f, true, surfaceTopY);
        double bottomLoaded = CraneKinematics.ComputeAssemblyBottomY(anchorY, clampedLoaded, true);
        Assert.Equal(surfaceTopY, bottomLoaded, 4);
    }

    [Fact]
    public void ClampCableDepthToSurface_AllowsRetractionAndNeverLiftsBelowSurface()
    {
        double anchorY = 100.0;
        double surfaceTopY = 100.0;

        // Upward retraction is never blocked by surfaceTopY
        float retracted = CraneKinematics.ClampCableDepthToSurface(anchorY, 3.3f, 2.8f, false, surfaceTopY);
        Assert.Equal(2.8f, retracted, 5);

        // If already past surfaceTopY, downward clamp preserves prevDepth rather than snapping upward
        float alreadyBelow = CraneKinematics.ClampCableDepthToSurface(anchorY, 3.8f, 4.0f, false, surfaceTopY);
        Assert.Equal(3.8f, alreadyBelow, 5);
    }
}
