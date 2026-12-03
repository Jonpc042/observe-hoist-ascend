using System;
using GalacticStoryCore.Core;
using Vintagestory.API.Datastructures;

namespace GalacticStoryCore.Tests;

public class Milestone2Tests
{
    [Theory]
    [InlineData(0.5f, 2.95f)]
    [InlineData(16.25f, 1.70f)]
    [InlineData(32.0f, 0.45f)]
    [InlineData(-5.0f, 2.95f)]
    [InlineData(99.0f, 0.45f)]
    public void ComputeCounterweightDrop_FollowsInverseCompoundStroke(float cableDepth, float expectedDrop)
    {
        float actual = CraneKinematics.ComputeCounterweightDrop(cableDepth);
        Assert.Equal(expectedDrop, actual, 3);
    }

    [Fact]
    public void ComputeCounterweightDrop_TotalStrokeIs2Point5Blocks()
    {
        float topToBottom = CraneKinematics.ComputeCounterweightDrop(CraneConfig.MinCableDepth)
            - CraneKinematics.ComputeCounterweightDrop(CraneConfig.MaxCableDepth);
        Assert.Equal(CraneConfig.CounterweightStrokeBlocks, topToBottom, 5);
    }

    [Fact]
    public void StepSoloWinch_RequiresCounterweightAndLatchedEntity()
    {
        var state = new CraneState { CableDepth = 10.0f };

        Assert.False(CraneKinematics.StepSoloWinch(state, 1, 0.5f));
        Assert.Equal(10.0f, state.CableDepth, 4);

        state.LatchedEntityId = 42;
        Assert.False(CraneKinematics.StepSoloWinch(state, 1, 0.5f));
        Assert.Equal(10.0f, state.CableDepth, 4);

        state.CounterweightCode = "game:anchor-stone";
        Assert.True(CraneKinematics.StepSoloWinch(state, 1, 0.5f));
        Assert.Equal(10.0f - 0.5f * CraneConfig.SoloWinchAscendSpeedBlocksPerSec, state.CableDepth, 4);

        float afterAscent = state.CableDepth;
        Assert.True(CraneKinematics.StepSoloWinch(state, -1, 0.5f));
        Assert.Equal(afterAscent + 0.5f * CraneConfig.SoloWinchDescendSpeedBlocksPerSec, state.CableDepth, 4);
        Assert.True(CraneConfig.SoloWinchDescendSpeedBlocksPerSec >= 7.99f);
    }

    [Fact]
    public void ComputeHorizontalLookDir_NormalizesAndFallsBackOnVerticalPitch()
    {
        var (lx, lz) = CraneKinematics.ComputeHorizontalLookDir(3f, 4f, 0f);
        Assert.Equal(0.6, lx, 4);
        Assert.Equal(0.8, lz, 4);

        var (fx, fz) = CraneKinematics.ComputeHorizontalLookDir(0f, 0f, MathF.PI);
        Assert.Equal(0.0, fx, 4);
        Assert.Equal(1.0, fz, 4);
    }

    [Fact]
    public void ScoreDismountCandidate_PrefersLookDirectionAndDryGround()
    {
        double lookX = 1.0;
        double lookZ = 0.0;

        double aheadDry = CraneKinematics.ScoreDismountCandidate(10.5, 50.0, 10.5, 11.5, 50.05, 10.5, lookX, lookZ, isFluid: false, preferDry: true);
        double behindDry = CraneKinematics.ScoreDismountCandidate(10.5, 50.0, 10.5, 9.5, 50.05, 10.5, lookX, lookZ, isFluid: false, preferDry: true);
        double aheadWet = CraneKinematics.ScoreDismountCandidate(10.5, 50.0, 10.5, 11.5, 50.05, 10.5, lookX, lookZ, isFluid: true, preferDry: true);

        Assert.True(aheadDry < behindDry, "Candidate in rider look direction must outrank opposite side");
        Assert.True(aheadDry < aheadWet, "Dry candidate must outrank submerged candidate when dry is preferred");
    }

    [Fact]
    public void ClampCableDepthToSurface_StopsLatchedCageAtFloor()
    {
        double anchorY = 100.0;
        double floorTopY = 100.0;
        float prevDepth = 1.0f;
        float proposedDepth = 3.5f;

        float clamped = CraneKinematics.ClampCableDepthToSurface(
            anchorY,
            prevDepth,
            proposedDepth,
            CraneConfig.HoistCageAssemblyBottomOffset,
            floorTopY);

        double cageBottom = CraneKinematics.ComputeAssemblyBottomY(
            anchorY,
            clamped,
            CraneConfig.HoistCageAssemblyBottomOffset);

        Assert.Equal(floorTopY, cageBottom, 4);
    }

    [Fact]
    public void CraneState_RoundTripsCounterweightAndLatchedEntity()
    {
        var original = new CraneState
        {
            Yaw = 0.5f,
            TrolleyOffset = 2.5f,
            CableDepth = 8.0f,
            CounterweightCode = "game:anchor-stone",
            LatchedEntityId = 123456789L,
            LatchedEntityOriginalYaw = 1.2f,
            LatchedEntityPickupJibYaw = 0.4f
        };

        var tree = new TreeAttribute();
        original.ToTreeAttributes(tree);

        var restored = new CraneState();
        restored.FromTreeAttributes(tree);

        Assert.Equal("game:anchor-stone", restored.CounterweightCode);
        Assert.True(restored.HasCounterweight);
        Assert.Equal(123456789L, restored.LatchedEntityId);
        Assert.True(restored.HasLatchedEntity);
        Assert.Equal(1.2f, restored.LatchedEntityOriginalYaw, 4);
        Assert.Equal(0.4f, restored.LatchedEntityPickupJibYaw, 4);
    }

    [Fact]
    public void DivingBellAirState_RequiresFullCaulkingBeforeProtectingUnderwater()
    {
        var bell = new DivingBellAirState();
        Assert.False(bell.IsSealed);

        DivingBellTickResult leak = bell.Step(1.0f, isSubmerged: true, hasOccupant: true);
        Assert.False(leak.ProtectsRider);
        Assert.True(leak.LeakingUnsealed);

        Assert.True(bell.ApplySealProgress(0.34f));
        Assert.False(bell.IsSealed);
        Assert.True(bell.ApplySealProgress(0.34f));
        Assert.False(bell.IsSealed);
        Assert.True(bell.ApplySealProgress(0.34f));
        Assert.True(bell.IsSealed);
        Assert.False(bell.ApplySealProgress(0.2f));
    }

    [Fact]
    public void DivingBellAirState_Drains180sTriggersWarningsAndRefillsOnSurface()
    {
        var bell = new DivingBellAirState();
        bell.ApplySealProgress(1.0f);

        // 120s submerged -> 60s left (33.3%), still safe, no warning yet
        DivingBellTickResult r1 = bell.Step(120f, isSubmerged: true, hasOccupant: true);
        Assert.True(r1.ProtectsRider);
        Assert.Null(r1.NewlyCrossedWarning);
        Assert.Equal(60f, bell.AirSeconds, 3);

        // Step 10s -> 50s left (27.8%), crosses Low30 once
        DivingBellTickResult r2 = bell.Step(10f, isSubmerged: true, hasOccupant: true);
        Assert.True(r2.ProtectsRider);
        Assert.Equal(DivingBellWarningLevel.Low30, r2.NewlyCrossedWarning);

        // Next tick still above 10% does not re-trigger Low30
        DivingBellTickResult r2b = bell.Step(10f, isSubmerged: true, hasOccupant: true);
        Assert.Null(r2b.NewlyCrossedWarning);

        // Step 25s -> 15s left (8.3%), crosses Critical10 once
        DivingBellTickResult r3 = bell.Step(25f, isSubmerged: true, hasOccupant: true);
        Assert.True(r3.ProtectsRider);
        Assert.Equal(DivingBellWarningLevel.Critical10, r3.NewlyCrossedWarning);

        // Step 15s -> 0s left, depleted and stops protecting
        DivingBellTickResult r4 = bell.Step(15f, isSubmerged: true, hasOccupant: true);
        Assert.False(r4.ProtectsRider);
        Assert.Equal(DivingBellWarningLevel.Depleted, r4.NewlyCrossedWarning);

        // Surface for 5s -> full 180s refill and warning tier resets
        DivingBellTickResult surf = bell.Step(5.0f, isSubmerged: false, hasOccupant: true);
        Assert.True(surf.Refilled);
        Assert.Equal(CraneConfig.DivingBellMaxAirSeconds, bell.AirSeconds, 3);
        Assert.Equal(DivingBellWarningLevel.None, bell.LastTriggeredWarning);

        // Attribute round-trip preserves sealed & air state
        var tree = new TreeAttribute();
        bell.ToTreeAttributes(tree);
        var restored = new DivingBellAirState();
        restored.FromTreeAttributes(tree);
        Assert.True(restored.IsSealed);
        Assert.Equal(CraneConfig.DivingBellMaxAirSeconds, restored.AirSeconds, 3);
    }

    [Fact]
    public void ConsumeAirForLungRefill_EnforcesSmoothConservationAndPartialTransfer()
    {
        var unsealed = new DivingBellAirState();
        Assert.Equal(0f, unsealed.ConsumeAirForLungRefill(10000f, 40000f, 1.0f, out float stayOxy, out var unsealedWarn));
        Assert.Equal(10000f, stayOxy, 3);
        Assert.Null(unsealedWarn);

        var bell = new DivingBellAirState();
        bell.ApplySealProgress(1.0f);

        // Smooth timed transfer at 10s/s: dt=1.0f restores 10,000 oxygen (15k -> 25k) and deducts 10.0s (180 -> 170s)
        float t1 = bell.ConsumeAirForLungRefill(15000f, 40000f, 1.0f, out float oxy1, out var warn1);
        Assert.Equal(10.0f, t1, 3);
        Assert.Equal(25000f, oxy1, 3);
        Assert.Equal(170.0f, bell.AirSeconds, 3);
        Assert.Null(warn1);

        // Next dt=2.0f finishes remaining 15s deficit (25k -> 40k) and deducts 15.0s (170 -> 155s)
        float t2 = bell.ConsumeAirForLungRefill(oxy1, 40000f, 2.0f, out float oxy2, out var warn2);
        Assert.Equal(15.0f, t2, 3);
        Assert.Equal(40000f, oxy2, 3);
        Assert.Equal(155.0f, bell.AirSeconds, 3);
        Assert.Null(warn2);

        // Drain to 10s left, then try instantaneous refill of 30s -> only 10s transferred, bell hits 0s & emits Depleted
        bell.Step(145.0f, isSubmerged: true, occupantCount: 1);
        Assert.Equal(10.0f, bell.AirSeconds, 3);

        float partial = bell.ConsumeAirForLungRefill(10000f, 40000f, out float partialOxy, out var warn3);
        Assert.Equal(10.0f, partial, 3);
        Assert.Equal(20000f, partialOxy, 3);
        Assert.Equal(0f, bell.AirSeconds, 3);
        Assert.Equal(DivingBellWarningLevel.Depleted, warn3);
    }

    [Fact]
    public void DivingBellAirState_MultiOccupantDrainsProportionally()
    {
        var bell = new DivingBellAirState();
        bell.ApplySealProgress(1.0f);

        DivingBellTickResult res = bell.Step(10.0f, isSubmerged: true, occupantCount: 2);
        Assert.True(res.ProtectsRider);
        Assert.Equal(160.0f, bell.AirSeconds, 3);
    }
}
