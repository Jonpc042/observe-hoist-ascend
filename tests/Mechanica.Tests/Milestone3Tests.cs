using System;
using Mechanica.Client;
using Mechanica.Core;
using Mechanica.EmbeddedCargoFix;
using Mechanica.Entities;
using Mechanica.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace Mechanica.Tests;

public class Milestone3Tests
{
    [Fact]
    public void CraneHostId_RoundTripsBlockAndEntitySlot()
    {
        var blockId = CraneHostId.ForBlock(new BlockPos(12, 64, -8, 0));
        var treeBlock = new TreeAttribute();
        blockId.ToTreeAttributes(treeBlock);
        Assert.Equal(blockId, CraneHostId.FromTreeAttributes(treeBlock));

        var slotId = CraneHostId.ForEntitySlot(987654321L, 7);
        var treeSlot = new TreeAttribute();
        slotId.ToTreeAttributes(treeSlot);
        Assert.Equal(slotId, CraneHostId.FromTreeAttributes(treeSlot));
        Assert.NotEqual(blockId, slotId);
    }

    [Fact]
    public void SailboatDavitEnvelope_ClampsAndComputesHookPos()
    {
        CraneEnvelopeConfig env = CraneEnvelopeConfig.SailboatDavit;
        Assert.Equal(env.MinTrolleyOffset, CraneKinematics.ClampTrolley(0.1f, env), 4);
        Assert.Equal(env.MaxTrolleyOffset, CraneKinematics.ClampTrolley(5.0f, env), 4);
        Assert.Equal(env.MinCableDepth, CraneKinematics.ClampCableDepth(0.05f, env), 4);

        Assert.True(env.MaxTrolleyOffset >= 3.3f);
        Assert.True(env.JibPivotHeight - env.MinCableDepth - CraneConfig.HoistCageAssemblyBottomOffset >= 0.85f);

        var (hx, hy, hz) = CraneKinematics.ComputeHookWorldPos(10.0, 64.0, 20.0, 0f, 2.0f, 1.0f, env);
        Assert.Equal(10.0, hx, 4);
        Assert.Equal(64.0 + env.JibPivotHeight - 1.0, hy, 4);
        Assert.Equal(22.0, hz, 4);
    }

    [Fact]
    public void IsDavitExtendedForSailLock_RequiresFurledAndRetractedStateToSail()
    {
        CraneEnvelopeConfig env = CraneEnvelopeConfig.SailboatDavit;
        Assert.False(CraneKinematics.IsDavitExtendedForSailLock(env.DefaultCableDepth, hasAnyPayload: false, env));
        Assert.True(CraneKinematics.IsDavitExtendedForSailLock(env.DefaultCableDepth + 0.5f, hasAnyPayload: false, env));
        Assert.True(CraneKinematics.IsDavitExtendedForSailLock(env.DefaultCableDepth, hasAnyPayload: true, env));
    }

    [Fact]
    public void HandCartPhysics_EvaluateCartStep_PassesUpTo065AndBlocksFullBlock()
    {
        CartStepResult flat = HandCartPhysics.EvaluateCartStep(64.0, 64.0);
        Assert.True(flat.CanMove);
        Assert.Equal(64.0, flat.TargetY, 4);

        CartStepResult slab = HandCartPhysics.EvaluateCartStep(64.0, 64.5);
        Assert.True(slab.CanMove);
        Assert.Equal(64.5, slab.TargetY, 4);

        CartStepResult slightSlope = HandCartPhysics.EvaluateCartStep(64.0, 64.62);
        Assert.True(slightSlope.CanMove);
        Assert.Equal(64.62, slightSlope.TargetY, 4);

        CartStepResult maxStep = HandCartPhysics.EvaluateCartStep(64.0, 64.65);
        Assert.True(maxStep.CanMove);
        Assert.Equal(64.65, maxStep.TargetY, 4);

        CartStepResult tooSteep = HandCartPhysics.EvaluateCartStep(64.0, 64.75);
        Assert.False(tooSteep.CanMove);

        CartStepResult fullLedge = HandCartPhysics.EvaluateCartStep(64.0, 65.0);
        Assert.False(fullLedge.CanMove);
        Assert.Equal(64.0, fullLedge.TargetY, 4);

        CartStepResult dropDown = HandCartPhysics.EvaluateCartStep(64.0, 63.0);
        Assert.True(dropDown.CanMove);
        Assert.Equal(63.0, dropDown.TargetY, 4);
    }

    [Fact]
    public void HandCartPhysics_HalvesJumpVelocitySquared()
    {
        float normalJumpVel = 8.2f / 60f;
        double clamped = HandCartPhysics.ClampPulledJumpMotionY(normalJumpVel, 8.2f);
        double heightRatio = (clamped * clamped) / (normalJumpVel * normalJumpVel);
        Assert.Equal(0.5, heightRatio, 4);
    }

    [Fact]
    public void HandCartPhysics_StepTrailerPose_MaintainsDrawbarAndYaw()
    {
        CartTrailerPose pose = HandCartPhysics.StepTrailerPose(10.0, 10.0, 10.0, 13.0, 0f);
        double dx = 10.0 - pose.X;
        double dz = 10.0 - pose.Z;
        double dist = Math.Sqrt(dx * dx + dz * dz);
        Assert.Equal(HandCartPhysics.DrawbarLength, dist, 4);
        Assert.Equal(0f, pose.Yaw, 4);
        Assert.True(pose.WheelDeltaRad > 0f);
    }

    [Fact]
    public void HandCartPhysics_DollyRangesAndWheelFrameWrapCorrectly()
    {
        // A player standing DrawbarLength (1.42m) ahead of the cart looking 1.7m ahead onto ground
        // is ~3.12m from the cart center, which must pass unload range but respect far limits.
        Assert.True(HandCartPhysics.IsWithinDollyUnloadRange(0.0, 64.0, 0.0, 0.0, 64.5, -3.16));
        Assert.False(HandCartPhysics.IsWithinDollyUnloadRange(0.0, 64.0, 0.0, 0.0, 64.5, -4.50));

        Assert.True(HandCartPhysics.IsWithinDollyLoadRange(0.0, 64.0, 0.0, 0.0, 64.5, -2.50));
        Assert.False(HandCartPhysics.IsWithinDollyLoadRange(0.0, 64.0, 0.0, 0.0, 64.5, -3.50));

        Assert.Equal(0f, HandCartPhysics.ComputeWheelFrame(0f, 36), 4);
        Assert.Equal(18f, HandCartPhysics.ComputeWheelFrame(MathF.PI, 36), 3);
        Assert.Equal(27f, HandCartPhysics.ComputeWheelFrame(-MathF.PI * 0.5f, 36), 3);
        Assert.Equal(9f, HandCartPhysics.ComputeWheelFrame(MathF.PI * 2.5f, 36), 3);
    }

    [Fact]
    public void ConstructionRules_SalvageMath_PreservesHardwareAndAppliesLossyToRaw()
    {
        var specs = new[]
        {
            new SalvageDropSpec("game:metalplate-tinbronze", false, 3, true),
            new SalvageDropSpec("game:plank-oak", false, 10, false),
            new SalvageDropSpec("game:rope", false, 4, false)
        };

        var lossy = ConstructionRules.ComputeSalvageDrops(specs, lossless: false);
        Assert.Contains(("game:metalplate-tinbronze", false, 3), lossy);
        Assert.Contains(("game:plank-oak", false, 6), lossy);
        Assert.Contains(("game:rope", false, 2), lossy);

        var lossless = ConstructionRules.ComputeSalvageDrops(specs, lossless: true);
        Assert.Contains(("game:metalplate-tinbronze", false, 3), lossless);
        Assert.Contains(("game:plank-oak", false, 10), lossless);
        Assert.Contains(("game:rope", false, 4), lossless);
    }

    [Fact]
    public void ConstructionRules_HandCartStageDrops_MatchReverseAssemblyStages()
    {
        Assert.True(HandCartPhysics.DisassembleStageDurationSeconds > 0f);

        var stage2 = ConstructionRules.GetHandCartStageDrops(2, "game:plank-pine");
        Assert.Contains(("game:plank-pine", false, 2), stage2);
        Assert.Contains(("game:stick", false, 2), stage2);

        var stage1 = ConstructionRules.GetHandCartStageDrops(1, null);
        Assert.Contains(("game:plank-oak", false, 6), stage1);

        var stage0 = ConstructionRules.GetHandCartStageDrops(0, "game:plank-pine");
        Assert.Contains((ModConstants.ModId + ":constructionstarter-handcartaxle", false, 1), stage0);

        Assert.Empty(ConstructionRules.GetHandCartStageDrops(3, null));
    }

    [Fact]
    public void ConstructionRules_SailboatDavitLossyDrops_MatchStage1AndStage2()
    {
        var stage1 = ConstructionRules.GetSailboatDavitLossyDrops(1, "game:metalplate-iron");
        Assert.Contains(("game:metalplate-iron", false, 3), stage1);
        Assert.Contains(("game:plank-oak", false, 4), stage1);
        Assert.Equal(2, stage1.Count);

        var stage2 = ConstructionRules.GetSailboatDavitLossyDrops(2, "game:metalplate-bismuthbronze");
        Assert.Contains(("game:metalplate-bismuthbronze", false, 4), stage2);
        Assert.Contains(("game:plank-oak", false, 6), stage2);
        Assert.Contains(("game:rope", false, 2), stage2);
        Assert.Equal(3, stage2.Count);
    }

    [Fact]
    public void DavitCraneRenderer_BuildJibPivotMatrix_CancelsOrigin180AndAlignsWithKinematics()
    {
        float[] boatYaws = { 0f, 0.75f, MathF.PI, 4.9f };
        float[] davitYaws = { 0f, MathF.PI * 0.5f, MathF.PI, 5.1f };
        const float trolleyOffset = 2.15f;
        const float cableDepth = 1.25f;
        CraneEnvelopeConfig env = CraneEnvelopeConfig.SailboatDavit;

        var slotMat = new Matrixf();
        var jibPivotMat = new Matrixf();

        foreach (float boatYaw in boatYaws)
        {
            foreach (float davitYaw in davitYaws)
            {
                // Replicate boat/sailed.json's EntityShapeRenderer RotateY(PI/2 + boatYaw) + ORIGIN rotationY=180 (PI).
                slotMat
                    .Identity()
                    .RotateY(GameMath.PIHALF + boatYaw)
                    .Translate(-0.5f, 0f, -0.5f)
                    .Translate(0.5f, 0.15f, 0.5f)
                    .RotateY(MathF.PI)
                    .Translate(-0.5f, 0f, -0.5f);

                float worldYaw = CraneKinematics.NormalizeYaw(boatYaw + davitYaw);
                DavitCraneRenderer.BuildJibPivotMatrix(slotMat, env.JibPivotHeight, worldYaw, jibPivotMat);

                Vec4f pivotPos = slotMat.TransformVector(new Vec4f(0.5f, 0f, 0.5f, 1f));
                Vec4f trolleyPos = jibPivotMat.TransformVector(new Vec4f(0f, 0f, trolleyOffset, 1f));

                var (hx, hy, hz) = CraneKinematics.ComputeHookWorldPos(
                    pivotPos.X, pivotPos.Y, pivotPos.Z,
                    worldYaw, trolleyOffset, cableDepth, env);

                Assert.Equal(hx, trolleyPos.X, 4);
                Assert.Equal(hy, trolleyPos.Y - cableDepth, 4);
                Assert.Equal(hz, trolleyPos.Z, 4);
            }
        }
    }

    [Fact]
    public void CraneCollisionService_ProbeHoistCageTopSurface_StopsOnTopAndRespectsBounds()
    {
        double cageX = 10.0;
        double cageBottomY = 64.0;
        double cageZ = 20.0;
        double expectedTop = cageBottomY + CraneConfig.HoistCageHeightBlocks;

        // Centered empty hook sweeps across cage top
        double? hitCenter = CraneCollisionService.ProbeHoistCageTopSurface(
            cageX, cageZ, 0.0, expectedTop + 0.1, expectedTop - 0.2,
            cageX, cageBottomY, cageZ);
        Assert.NotNull(hitCenter);
        Assert.Equal(expectedTop, hitCenter!.Value, 4);

        // Payload / diving bell footprint expands horizontal reach
        double? hitEdgePayload = CraneCollisionService.ProbeHoistCageTopSurface(
            cageX + CraneConfig.HoistCageHalfWidth + 0.2, cageZ, 0.25,
            expectedTop + 0.1, expectedTop - 0.2,
            cageX, cageBottomY, cageZ);
        Assert.NotNull(hitEdgePayload);
        Assert.Equal(expectedTop, hitEdgePayload!.Value, 4);

        // Outside footprint misses
        Assert.Null(CraneCollisionService.ProbeHoistCageTopSurface(
            cageX + CraneConfig.HoistCageHalfWidth + 0.4, cageZ, 0.25,
            expectedTop + 0.1, expectedTop - 0.2,
            cageX, cageBottomY, cageZ));

        // Moving upward or above top misses
        Assert.Null(CraneCollisionService.ProbeHoistCageTopSurface(
            cageX, cageZ, 0.0, expectedTop - 0.2, expectedTop + 0.1,
            cageX, cageBottomY, cageZ));
        Assert.Null(CraneCollisionService.ProbeHoistCageTopSurface(
            cageX, cageZ, 0.0, expectedTop + 0.5, expectedTop + 0.2,
            cageX, cageBottomY, cageZ));
    }

    [Fact]
    public void CraneCollisionService_ProbeSailboatBottomSurface_StopsOnDeckAndClearsOutboard()
    {
        double boatX = 100.0;
        double boatY = 63.0;
        double boatZ = 200.0;
        double expectedDeckTop = boatY + CraneCollisionService.SailboatFloorTopOffsetY;

        float[] testYaws = { 0f, 1.1f };
        foreach (float boatYaw in testYaws)
        {
            double cos = Math.Cos(boatYaw);
            double sin = Math.Sin(boatYaw);

            // Port (beam=+0.5625) and starboard (beam=-0.4375) storage slots at keel=+3.0
            foreach (double beam in new[] { 0.5625, -0.4375 })
            {
                double keel = 3.0;
                double wx = boatX + beam * cos + keel * sin;
                double wz = boatZ - beam * sin + keel * cos;

                double? hit = CraneCollisionService.ProbeSailboatBottomSurface(
                    wx, wz, 0.0, expectedDeckTop + 0.15, expectedDeckTop - 0.2,
                    boatX, boatY, boatZ, boatYaw);
                Assert.NotNull(hit);
                Assert.Equal(expectedDeckTop, hit!.Value, 4);
            }

            // Outboard diving bell off port/starboard sides must clear hull even with 0.45m sample half-extent
            foreach (double outboardBeam in new[] { 2.1, -2.0 })
            {
                double keel = 1.5;
                double wx = boatX + outboardBeam * cos + keel * sin;
                double wz = boatZ - outboardBeam * sin + keel * cos;

                Assert.Null(CraneCollisionService.ProbeSailboatBottomSurface(
                    wx, wz, CraneConfig.HoistCageCollisionSampleHalfExtent,
                    expectedDeckTop + 0.15, expectedDeckTop - 0.2,
                    boatX, boatY, boatZ, boatYaw));
            }

            // Beyond bow and stern floor bounds must clear hull
            foreach (double outKeel in new[] { -2.5, 5.2 })
            {
                double wx = boatX + outKeel * sin;
                double wz = boatZ + outKeel * cos;

                Assert.Null(CraneCollisionService.ProbeSailboatBottomSurface(
                    wx, wz, 0.0, expectedDeckTop + 0.15, expectedDeckTop - 0.2,
                    boatX, boatY, boatZ, boatYaw));
            }
        }
    }

    [Fact]
    public void EntityBehaviorSailboatDavit_IsHitNearSlotBox_MatchesSlotVolume()
    {
        var slotBase = new Vec3d(10.0, 64.15, 20.0);
        var slotCenter = new Vec3d(10.0, 64.65, 20.0);

        // Center & corners of the 1x1x1 slot box
        Assert.True(EntityBehaviorSailboatDavit.IsHitNearSlotBox(slotCenter, slotCenter, slotBase));
        Assert.True(EntityBehaviorSailboatDavit.IsHitNearSlotBox(new Vec3d(10.49, 64.15, 20.49), slotCenter, slotBase));
        Assert.True(EntityBehaviorSailboatDavit.IsHitNearSlotBox(new Vec3d(9.51, 65.15, 19.51), slotCenter, slotBase));
        // Slight wave-rocking / mast height offset
        Assert.True(EntityBehaviorSailboatDavit.IsHitNearSlotBox(new Vec3d(10.55, 65.50, 20.55), slotCenter, slotBase));

        // Distant stern / opposite side hits on boat hull must not match
        Assert.False(EntityBehaviorSailboatDavit.IsHitNearSlotBox(new Vec3d(10.0, 64.65, 16.0), slotCenter, slotBase));
        Assert.False(EntityBehaviorSailboatDavit.IsHitNearSlotBox(new Vec3d(8.8, 64.65, 20.0), slotCenter, slotBase));
        Assert.False(EntityBehaviorSailboatDavit.IsHitNearSlotBox(new Vec3d(10.0, 66.2, 20.0), slotCenter, slotBase));
    }

    [Fact]
    public void StowedBarrelService_FormatSealedDurationLine_FormatsHoursAndDays()
    {
        string shortLine = StowedBarrelService.FormatSealedDurationLine(5.0, 12.0, 24f, string.Format);
        Assert.Equal("Sealed for 5 hours / 12 hours", shortLine);

        string longLine = StowedBarrelService.FormatSealedDurationLine(36.0, 72.0, 24f, string.Format);
        Assert.Equal("Sealed for 1.5 days / 3 days", longLine);
    }

    [Fact]
    public void StowedCrateService_IsCrateStackEmpty_DetectsPopulatedBackpackSlots()
    {
        Assert.True(StowedCrateService.IsCrateStackEmpty(null));

        var crateStack = new ItemStack();
        Assert.True(StowedCrateService.IsCrateStackEmpty(crateStack));

        ITreeAttribute backpack = crateStack.Attributes.GetOrAddTreeAttribute("backpack");
        ITreeAttribute slots = backpack.GetOrAddTreeAttribute("slots");
        Assert.True(StowedCrateService.IsCrateStackEmpty(crateStack));

        slots["slot-0"] = new ItemstackAttribute(new ItemStack());
        Assert.True(StowedCrateService.IsCrateStackEmpty(crateStack));

        var nonEmptyInner = new ItemStack { StackSize = 4 };
        slots["slot-0"] = new ItemstackAttribute(nonEmptyInner);
        Assert.False(StowedCrateService.IsCrateStackEmpty(crateStack));
    }
}
