using Naturalia.Core;

namespace Naturalia.Tests;

public class OpticsTests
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
}
