using System;
using System.Collections.Generic;
using CargoFix.Runtime;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace CargoFix.Tests;

public class StowedCargoRotationTests
{
    private sealed class TestLogger : LoggerBase
    {
        protected override void LogImpl(EnumLogType logType, string format, params object[] args) { }
    }

    [Fact]
    public void ComputeRelativeCardinalRotationDeg_FacesPlayerForAllFourDirectionsOnBoat()
    {
        // Boat at yaw=0, shape rotateY=0, ORIGIN step-parent chain rotY=180 => slotBaseYaw=270deg;
        // playerYaw=90deg wants container front (+Z) facing West toward player (desired=270deg => rel=0deg).
        Assert.Equal(0, StowedCargoRotationService.ComputeRelativeCardinalRotationDeg(90f * GameMath.DEG2RAD, 0f, 0f, 180f));
        Assert.Equal(90, StowedCargoRotationService.ComputeRelativeCardinalRotationDeg(180f * GameMath.DEG2RAD, 0f, 0f, 180f));
        Assert.Equal(180, StowedCargoRotationService.ComputeRelativeCardinalRotationDeg(270f * GameMath.DEG2RAD, 0f, 0f, 180f));
        Assert.Equal(270, StowedCargoRotationService.ComputeRelativeCardinalRotationDeg(0f, 0f, 0f, 180f));

        // Boat turned 90deg CCW (yaw = 90deg => slotBaseYaw = 0deg); player at 180deg (desired = 0deg) sees default 0deg.
        Assert.Equal(0, StowedCargoRotationService.ComputeRelativeCardinalRotationDeg(180f * GameMath.DEG2RAD, 90f * GameMath.DEG2RAD, 0f, 180f));
        Assert.Equal(90, StowedCargoRotationService.ComputeRelativeCardinalRotationDeg(270f * GameMath.DEG2RAD, 90f * GameMath.DEG2RAD, 0f, 180f));
    }

    [Fact]
    public void ComputeRelativeCardinalRotationDeg_AccountsForZeroAndCustomStepParentChains()
    {
        // Hand Cart / Raft at yaw=0 has step-parent chain rotY=0 (180deg opposite of Sailboat's ORIGIN rotY=180).
        Assert.Equal(180, StowedCargoRotationService.ComputeRelativeCardinalRotationDeg(90f * GameMath.DEG2RAD, 0f, 0f, 0f));
        Assert.Equal(270, StowedCargoRotationService.ComputeRelativeCardinalRotationDeg(180f * GameMath.DEG2RAD, 0f, 0f, 0f));
        Assert.Equal(0, StowedCargoRotationService.ComputeRelativeCardinalRotationDeg(270f * GameMath.DEG2RAD, 0f, 0f, 0f));
        Assert.Equal(90, StowedCargoRotationService.ComputeRelativeCardinalRotationDeg(0f, 0f, 0f, 0f));

        // Custom modded vehicle bone rotated +90deg in shape.
        Assert.Equal(90, StowedCargoRotationService.ComputeRelativeCardinalRotationDeg(90f * GameMath.DEG2RAD, 0f, 0f, 90f));
    }

    [Fact]
    public void TryComputeElementChainRotationYDeg_AccumulatesAncestorRotations()
    {
        var boatShape = new Shape
        {
            Elements = new[]
            {
                new ShapeElement
                {
                    Name = "ORIGIN",
                    RotationY = 180.0,
                    Children = new[]
                    {
                        new ShapeElement { Name = "LeftStorage1", RotationY = 0.0 }
                    }
                }
            }
        };

        var handCartShape = new Shape
        {
            Elements = new[]
            {
                new ShapeElement
                {
                    Name = "CartFrame",
                    RotationY = 0.0,
                    Children = new[]
                    {
                        new ShapeElement { Name = "CargoSP", RotationY = 0.0 }
                    }
                }
            }
        };

        var nestedModdedShape = new Shape
        {
            Elements = new[]
            {
                new ShapeElement
                {
                    Name = "Chassis",
                    RotationY = 90.0,
                    Children = new[]
                    {
                        new ShapeElement
                        {
                            Name = "Bed",
                            RotationY = 90.0,
                            Children = new[]
                            {
                                new ShapeElement { Name = "CargoSlot", RotationY = -45.0 }
                            }
                        }
                    }
                }
            }
        };

        Assert.True(StowedCargoRotationService.TryComputeElementChainRotationYDeg(boatShape, "LeftStorage1", out float boatRot));
        Assert.Equal(180f, boatRot, 3);

        Assert.True(StowedCargoRotationService.TryComputeElementChainRotationYDeg(handCartShape, "CargoSP", out float cartRot));
        Assert.Equal(0f, cartRot, 3);

        Assert.True(StowedCargoRotationService.TryComputeElementChainRotationYDeg(nestedModdedShape, "CargoSlot", out float moddedRot));
        Assert.Equal(135f, moddedRot, 3);

        Assert.False(StowedCargoRotationService.TryComputeElementChainRotationYDeg(boatShape, "MissingBone", out _));
    }

    [Fact]
    public void TryStripEmptyBackpack_StripsEmptyVanillaSlotsAndPreservesNonEmptyOrCustomMetadata()
    {
        var block = new Block { BlockId = 10, Code = new AssetLocation("game:chest-east") };
        var freshStack = new ItemStack(block);
        freshStack.Attributes.SetString("type", "normal-generic");

        var openedEmptyStack = freshStack.Clone();
        var slots = new TreeAttribute();
        slots["slot-0"] = new ItemstackAttribute(null);
        slots["slot-1"] = new ItemstackAttribute(null);
        var bp = new TreeAttribute();
        bp["slots"] = slots;
        openedEmptyStack.Attributes["backpack"] = bp;

        Assert.False(freshStack.Attributes.Equals(null!, openedEmptyStack.Attributes));

        Assert.True(StowedContainerDetachSanitizer.TryStripEmptyBackpack(openedEmptyStack, out ITreeAttribute? stripped));
        Assert.NotNull(stripped);
        Assert.False(openedEmptyStack.Attributes.HasAttribute("backpack"));
        Assert.True(freshStack.Attributes.Equals(null!, openedEmptyStack.Attributes));

        // Failed detach rollback restores exact backpack tree.
        StowedContainerDetachSanitizer.RestoreBackpack(openedEmptyStack, stripped);
        Assert.True(openedEmptyStack.Attributes.HasAttribute("backpack"));

        // Non-empty backpack is preserved.
        var nonEmptyStack = freshStack.Clone();
        var nonEmptySlots = new TreeAttribute();
        nonEmptySlots["slot-0"] = new ItemstackAttribute(new ItemStack(new Item { ItemId = 5, Code = new AssetLocation("game:stick") }, 2));
        var nonEmptyBp = new TreeAttribute();
        nonEmptyBp["slots"] = nonEmptySlots;
        nonEmptyStack.Attributes["backpack"] = nonEmptyBp;
        Assert.False(StowedContainerDetachSanitizer.TryStripEmptyBackpack(nonEmptyStack, out _));
        Assert.True(nonEmptyStack.Attributes.HasAttribute("backpack"));

        // Custom metadata alongside "slots" is preserved.
        var customBpStack = freshStack.Clone();
        var customBp = new TreeAttribute();
        customBp["slots"] = new TreeAttribute();
        customBp.SetString("customBagTag", "keepme");
        customBpStack.Attributes["backpack"] = customBp;
        Assert.False(StowedContainerDetachSanitizer.TryStripEmptyBackpack(customBpStack, out _));
        Assert.True(customBpStack.Attributes.HasAttribute("backpack"));
    }

    [Fact]
    public void SetAndClearSlotRotation_OmitsAttributeAtZeroAndScrubsCleanly()
    {
        var stack = new ItemStack(new Block { BlockId = 1, Code = new AssetLocation("game:chest-east") });

        Assert.Equal(0, StowedCargoRotationService.GetSlotRotationDeg(stack));
        Assert.False(stack.Attributes.HasAttribute(CargoFixConstants.SlotRotationAttributeKey));

        StowedCargoRotationService.SetSlotRotationDeg(stack, 180);
        Assert.True(stack.Attributes.HasAttribute(CargoFixConstants.SlotRotationAttributeKey));
        Assert.Equal(180, StowedCargoRotationService.GetSlotRotationDeg(stack));

        // Setting back to 0 (or 360) removes the attribute completely for clean vanilla stacking
        StowedCargoRotationService.SetSlotRotationDeg(stack, 360);
        Assert.False(stack.Attributes.HasAttribute(CargoFixConstants.SlotRotationAttributeKey));
        Assert.Equal(0, StowedCargoRotationService.GetSlotRotationDeg(stack));

        StowedCargoRotationService.SetSlotRotationDeg(stack, 90);
        StowedCargoRotationService.ClearSlotRotation(stack);
        Assert.False(stack.Attributes.HasAttribute(CargoFixConstants.SlotRotationAttributeKey));
    }

    [Fact]
    public void IsRotatableCargo_FiltersTo1x1CargoContainersOnly()
    {
        var chest = new ItemStack(new BlockGenericTypedContainer { BlockId = 10, Code = new AssetLocation("game:chest-east") });
        var crate = new ItemStack(new BlockCrate { BlockId = 11, Code = new AssetLocation("game:crate") });
        var barrel = new ItemStack(new BlockBarrel { BlockId = 12, Code = new AssetLocation("game:barrel") });
        var lantern = new ItemStack(new Block { BlockId = 13, Code = new AssetLocation("game:lantern") });
        var seatItem = new ItemStack(new Item { ItemId = 14, Code = new AssetLocation("game:boatseat") });

        Assert.True(StowedCargoRotationService.IsRotatableCargo(chest));
        Assert.True(StowedCargoRotationService.IsRotatableCargo(crate));
        Assert.True(StowedCargoRotationService.IsRotatableCargo(barrel));
        Assert.False(StowedCargoRotationService.IsRotatableCargo(lantern));
        Assert.False(StowedCargoRotationService.IsRotatableCargo(seatItem));
        Assert.False(StowedCargoRotationService.IsRotatableCargo(null));
    }

    [Fact]
    public void TryApplySlotRotation_WithLidAnimation_RotatesAndKeepsClosedLidAtIdentity()
    {
        var leftStorage1 = new ShapeElement
        {
            Name = "LeftStorage1",
            From = new[] { 16.0, 2.0, -15.0 },
            To = new[] { 32.0, 18.0, 1.0 },
            RotationOrigin = new[] { 16.0, 2.0, 1.0 }
        };
        var leftStorage2 = new ShapeElement
        {
            Name = "LeftStorage2",
            From = new[] { 0.0, 2.0, -15.0 },
            To = new[] { 16.0, 18.0, 1.0 },
            RotationOrigin = new[] { 0.0, 2.0, 1.0 }
        };
        var boatShape = new Shape
        {
            Elements = new[] { leftStorage1, leftStorage2 }
        };
        var logger = new TestLogger();
        boatShape.ResolveReferences(logger, "mock-boat");

        Shape chest5 = CreateUnresolvedMockChest("LeftStorage1");
        Shape chest6 = CreateUnresolvedMockChest("LeftStorage2");

        Assert.True(StowedContainerAnimationService.TryInjectSlotLidAnimation(boatShape, chest5, 5, out _));
        Assert.True(StowedCargoRotationService.TryApplySlotRotation(chest5, 5, 180, 0));

        Assert.True(StowedContainerAnimationService.TryInjectSlotLidAnimation(boatShape, chest6, 6, out _));
        Assert.True(StowedCargoRotationService.TryApplySlotRotation(chest6, 6, 90, 0));

        Assert.True(boatShape.StepParentShape(chest5, "chest5", "boat", logger, (_, _) => { }));
        Assert.True(boatShape.StepParentShape(chest6, "chest6", "boat", logger, (_, _) => { }));

        boatShape.InitForAnimations(logger, "boat");

        ShapeElement pivot5 = leftStorage1.Children![0];
        ShapeElement pivot6 = leftStorage2.Children![0];
        Assert.Equal(180.0, pivot5.RotationY);
        Assert.Equal(90.0, pivot6.RotationY);

        ShapeElement lid5 = pivot5.Children![0].Children![0];
        ShapeElement lid6 = pivot6.Children![0].Children![0];

        var animator = new ClientAnimator(() => 1.0, boatShape.Animations, boatShape.Elements, boatShape.JointsById);
        var active = new Dictionary<string, AnimationMetaData>
        {
            ["cargofix-lidopen-5"] = StowedContainerAnimationService.CreateLidAnimationMetaData("cargofix-lidopen-5")
        };
        animator.OnFrame(active, 0.25f);

        float[] identity =
        {
            1f, 0f, 0f, 0f,
            0f, 1f, 0f, 0f,
            0f, 0f, 1f, 0f,
            0f, 0f, 0f, 1f
        };

        int base6 = lid6.JointId * 16;
        for (int i = 0; i < 16; i++)
        {
            Assert.InRange(animator.Matrices[base6 + i], identity[i] - 1e-4f, identity[i] + 1e-4f);
        }

        int base5 = lid5.JointId * 16;
        float maxDiff5 = 0f;
        for (int i = 0; i < 16; i++)
        {
            maxDiff5 = Math.Max(maxDiff5, Math.Abs(animator.Matrices[base5 + i] - identity[i]));
        }
        Assert.True(maxDiff5 > 0.01f, "Expected open rotated lid matrix to differ from identity");
    }

    [Fact]
    public void RotationHarmonyTargets_ResolveInVintageStory1227()
    {
        Assert.NotNull(CargoFixHarmonyPatches.ResolveAttachableTryAttachMethod());
        Assert.NotNull(CargoFixHarmonyPatches.ResolveAttachableTryRemoveAttachmentMethod());
        Assert.NotNull(typeof(EntityBehaviorAttachable).GetMethod(
            nameof(EntityBehaviorAttachable.OnEntityDeath),
            new[] { typeof(Vintagestory.API.Common.DamageSource) }));
    }

    private static Shape CreateUnresolvedMockChest(string stepParentName)
    {
        var lidFace = new ShapeElementFace { Texture = "lid", Enabled = true };
        var lid = new ShapeElement
        {
            Name = "lid",
            From = new[] { 2.0, 12.0, 2.0 },
            To = new[] { 14.0, 13.0, 13.0 },
            RotationOrigin = new[] { 8.0, 11.0, 1.0 },
            FacesResolved = new ShapeElementFace[] { null!, null!, null!, null!, lidFace, null! }
        };

        var origin = new ShapeElement
        {
            Name = "origin",
            StepParentName = stepParentName,
            From = new[] { 0.0, 0.0, 0.0 },
            To = new[] { 0.0, 0.0, 0.0 },
            RotationOrigin = new[] { 8.0, 0.0, 8.0 },
            Children = new[] { lid }
        };

        var shape = new Shape
        {
            Elements = new[] { origin },
            Textures = new Dictionary<string, AssetLocation>
            {
                ["lid"] = new AssetLocation("game:block/wood/chest/lid")
            },
            Animations = new[]
            {
                new Animation
                {
                    Code = "lidopen",
                    Name = "lidopen",
                    Version = 0,
                    QuantityFrames = 30,
                    OnActivityStopped = EnumEntityActivityStoppedHandling.Rewind,
                    OnAnimationEnd = EnumEntityAnimationEndHandling.Hold,
                    KeyFrames = new[]
                    {
                        new AnimationKeyFrame
                        {
                            Frame = 0,
                            Elements = new Dictionary<string, AnimationKeyFrameElement>
                            {
                                ["lid"] = new AnimationKeyFrameElement { RotationX = 0, RotationY = 0, RotationZ = 0 }
                            }
                        },
                        new AnimationKeyFrame
                        {
                            Frame = 29,
                            Elements = new Dictionary<string, AnimationKeyFrameElement>
                            {
                                ["lid"] = new AnimationKeyFrameElement { RotationX = -67.5, RotationY = 0, RotationZ = 0 }
                            }
                        }
                    }
                }
            }
        };

        shape.SubclassForStepParenting("chest-east-normal-generic-", 0f);
        return shape;
    }
}
