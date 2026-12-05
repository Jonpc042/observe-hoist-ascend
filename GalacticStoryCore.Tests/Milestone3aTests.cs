using System;
using GalacticStoryCore.Core;
using Vintagestory.API.MathTools;

namespace GalacticStoryCore.Tests;

public class Milestone3aTests
{
    [Theory]
    [InlineData("game:clearquartz", true)]
    [InlineData("clearquartz", true)]
    [InlineData("game:glass-plain", true)]
    [InlineData("game:glassslab-plain-down-free", true)]
    [InlineData("game:glass-quartz", false)]
    [InlineData("game:quartzglass", false)]
    [InlineData("game:glassslab-quartz-down-free", false)]
    [InlineData("game:flint", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void LensGrinding_ValidatesLensBlanksCorrectly(string? code, bool expected)
    {
        Assert.Equal(expected, LensGrindingLogic.IsValidLensBlankCode(code));
    }

    [Theory]
    [InlineData("game:sand-granite", true)]
    [InlineData("game:sand-quartz", true)]
    [InlineData("game:sand-sandstone", true)]
    [InlineData("game:sand-bauxite", true)]
    [InlineData("game:sand-chert", true)]
    [InlineData("sand-limestone", true)]
    [InlineData("game:gravel-granite", false)]
    [InlineData(null, false)]
    public void LensGrinding_ValidatesAbrasiveSandCorrectly(string? code, bool expected)
    {
        Assert.Equal(expected, LensGrindingLogic.IsValidAbrasiveCode(code));
    }

    [Fact]
    public void LensGrinding_SpeedThresholdAndDurationScaling()
    {
        Assert.False(LensGrindingLogic.IsWheelSpinning(0f));
        Assert.False(LensGrindingLogic.IsWheelSpinning(0.02f));
        Assert.True(LensGrindingLogic.IsWheelSpinning(0.1f));

        float slowDuration = LensGrindingLogic.ComputeGrindDurationSeconds(0.1f);
        float fastDuration = LensGrindingLogic.ComputeGrindDurationSeconds(0.8f);
        Assert.True(fastDuration < slowDuration);
        Assert.InRange(fastDuration, 1.19f, 6.01f);
    }

    [Theory]
    [InlineData(70, 18)]
    [InlineData(90, 25)]
    [InlineData(60, 15)]
    public void SpyglassMath_Computes4Point5xPinholeFov(int baseFov, int expectedZoomedFov)
    {
        int actual = SpyglassMath.ComputeZoomedFovDegrees(baseFov, SpyglassMath.FixedMagnification);
        Assert.Equal(expectedZoomedFov, actual);
    }

    [Fact]
    public void SpyglassMath_ZoomTransitionAndSensitivityDampening()
    {
        float alpha = 0f;
        alpha = SpyglassMath.StepZoomAlpha(alpha, true, 0.09f);
        Assert.InRange(alpha, 0.49f, 0.51f);
        alpha = SpyglassMath.StepZoomAlpha(alpha, true, 0.5f);
        Assert.Equal(1f, alpha, 4);

        Assert.Equal(70, SpyglassMath.ComputeInterpolatedFov(70, 0f));
        Assert.Equal(18, SpyglassMath.ComputeInterpolatedFov(70, 1f));
        Assert.Equal(50, SpyglassMath.ComputeZoomedSensitivity(50, 0f));
        Assert.Equal(11, SpyglassMath.ComputeZoomedSensitivity(50, 1f));
        Assert.Equal(SpyglassMath.MinZoomedSensitivity, SpyglassMath.ComputeZoomedSensitivity(10, 1f));
    }

    [Fact]
    public void SpyglassMath_ExtendedInfoRangeAndGradualEdgeHaze()
    {
        Assert.Equal(50f, SpyglassMath.SpyglassInfoRangeBlocks, 3);
        Assert.Equal(0f, SpyglassMath.ComputeEdgeHazeIntensity(0f), 4);
        Assert.True(SpyglassMath.ComputeEdgeHazeIntensity(0.2f) < 0.02f);
        Assert.InRange(SpyglassMath.ComputeEdgeHazeIntensity(0.5f), 0.10f, 0.12f);
        Assert.Equal(1f, SpyglassMath.ComputeEdgeHazeIntensity(1f), 4);

        float prev = -1f;
        for (int i = 0; i <= 10; i++)
        {
            float val = SpyglassMath.ComputeEdgeHazeIntensity(i / 10f);
            Assert.True(val >= prev);
            prev = val;
        }
    }

    [Fact]
    public void RocketBallistics_StepsPitchAnd12WayPlacementAndClampsYawArc()
    {
        float p = RocketConfig.MaxPitchDegrees;
        Assert.Equal(RocketConfig.MinPitchDegrees, RocketBallistics.StepPitchDegrees(p, 1), 3);
        Assert.Equal(RocketConfig.MaxPitchDegrees, RocketBallistics.StepPitchDegrees(RocketConfig.MinPitchDegrees, -1), 3);

        // 12-way placement snapping (30 degree steps)
        Assert.Equal(90f, RocketBallistics.SnapPlacementYawDegrees(1.0, 0.05), 3);
        Assert.Equal(30f, RocketBallistics.SnapPlacementYawDegrees(Math.Sin(30.0 * Math.PI / 180.0), Math.Cos(30.0 * Math.PI / 180.0)), 3);

        // +/-45 deg clamping across 0/360 wraparound
        Assert.Equal(315f, RocketBallistics.ClampYawAroundBase(290f, 0f), 3);
        Assert.Equal(45f, RocketBallistics.ClampYawAroundBase(75f, 0f), 3);
        Assert.Equal(350f, RocketBallistics.ClampYawAroundBase(350f, 15f), 3);
        Assert.Equal(35f, RocketBallistics.ClampYawAroundBase(50f, 350f), 3);

        RocketBallistics.ClampAimToAFrame(150f, 10f, 90f, out float cy, out float cp);
        Assert.Equal(135f, cy, 3);
        Assert.Equal(RocketConfig.MinPitchDegrees, cp, 3);

        // Mouse yaw/pitch <-> aim degrees round-trip
        RocketBallistics.AimDegreesToMouseAngles(315f, 55f, out float mYaw, out float mPitch);
        RocketBallistics.MouseAnglesToAimDegrees(mYaw, mPitch, out float rtYaw, out float rtPitch);
        Assert.Equal(315f, rtYaw, 2);
        Assert.Equal(55f, rtPitch, 2);
    }

    [Fact]
    public void RocketBallistics_ExhaustConeDetectsBehindRailOnly()
    {
        var origin = new Vec3d(0, 10, 0);
        Vec3d launchDir = RocketBallistics.ComputeLaunchDirection(0f, 55f);

        Vec3d directlyBehind = origin - launchDir * 1.5;
        Assert.True(RocketBallistics.IsPointInExhaustCone(origin, launchDir, directlyBehind, out float proxClose));
        Assert.InRange(proxClose, 0.4f, 1.0f);

        Vec3d outFront = origin + launchDir * 1.5;
        Assert.False(RocketBallistics.IsPointInExhaustCone(origin, launchDir, outFront, out _));

        Vec3d tooFarBack = origin - launchDir * (RocketConfig.ExhaustConeLengthBlocks + 1.0);
        Assert.False(RocketBallistics.IsPointInExhaustCone(origin, launchDir, tooFarBack, out _));
    }

    [Fact]
    public void RocketBallistics_FollowsRailThenArcsHigherAndLongerAndLithobrakes()
    {
        var origin = new Vec3d(0.5, 10.62, 0.5);
        Vec3d launchDir = RocketBallistics.ComputeLaunchDirection(90f, 55f);
        Vec3d spawn = origin + launchDir * 0.45;

        RocketFlightState s1 = RocketBallistics.CreateInitialFlightState(spawn, origin, launchDir, seed: 101);
        RocketFlightState s2 = RocketBallistics.CreateInitialFlightState(spawn, origin, launchDir, seed: 909);

        // Initial steps while inside guide rail must accelerate briskly along launchDir.
        RocketBallistics.Step(ref s1, 0.05f);
        RocketBallistics.Step(ref s2, 0.05f);
        Assert.True(s1.Vel.Y > 1.2 && s1.Vel.X > 0.8);

        bool peaked = false;
        double maxY = origin.Y;
        double maxSpeed = 0.0;
        for (int i = 0; i < 500; i++)
        {
            RocketBallistics.Step(ref s1, 0.05f);
            RocketBallistics.Step(ref s2, 0.05f);
            maxY = Math.Max(maxY, s1.Pos.Y);
            maxSpeed = Math.Max(maxSpeed, s1.Vel.Length());
            if (!s1.IsBurning && s1.Vel.Y < -2.0)
            {
                peaked = true;
            }

            if (peaked && s1.Pos.Y <= origin.Y)
            {
                break;
            }
        }

        double horizontalRange = Math.Sqrt(
            Math.Pow(s1.Pos.X - origin.X, 2) +
            Math.Pow(s1.Pos.Z - origin.Z, 2));

        Assert.True(peaked, "Rocket should finish burning, crest apogee, and descend under gravity");
        Assert.True(maxSpeed > 45.0, $"Rocket should accelerate to higher peak speed, got maxSpeed={maxSpeed:0.0}");
        Assert.True(maxY > origin.Y + 45.0, $"Rocket should climb higher with upgraded thrust, reached maxY={maxY:0.0}");
        Assert.True(horizontalRange > 45.0, $"Rocket should cover substantial downrange distance, got range={horizontalRange:0.0}");
        Assert.True((s1.Pos - s2.Pos).Length() > 0.25, "Different random seeds should yield slightly inaccurate trajectory divergence");
    }
}
