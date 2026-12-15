using System;
using System.Collections.Generic;
using System.Reflection;
using CargoFix.Runtime;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.GameContent;

namespace CargoFix.Tests;

public class StowedContainerAnimationTests
{
    private sealed class TestLogger : LoggerBase
    {
        protected override void LogImpl(EnumLogType logType, string format, params object[] args) { }
    }

    private static Shape CreateMockBoatShape(bool withAnimations = true, int animVersion = 0)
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
        var rudder = new ShapeElement
        {
            Name = "RudderPost1",
            From = new[] { 0.0, 0.0, 0.0 },
            To = new[] { 1.0, 8.0, 1.0 },
            RotationOrigin = new[] { 0.5, 0.0, 0.5 }
        };

        var shape = new Shape
        {
            Elements = new[] { leftStorage1, leftStorage2, rudder },
            Animations = withAnimations
                ? new[]
                {
                    new Animation
                    {
                        Code = "turnleft",
                        Name = "turnLeft",
                        Version = animVersion,
                        QuantityFrames = 3,
                        OnAnimationEnd = EnumEntityAnimationEndHandling.Hold,
                        OnActivityStopped = EnumEntityActivityStoppedHandling.EaseOut,
                        KeyFrames = new[]
                        {
                            new AnimationKeyFrame
                            {
                                Frame = 0,
                                Elements = new Dictionary<string, AnimationKeyFrameElement>
                                {
                                    ["RudderPost1"] = new AnimationKeyFrameElement { RotationX = 0, RotationY = 0, RotationZ = 0 }
                                }
                            },
                            new AnimationKeyFrame
                            {
                                Frame = 2,
                                Elements = new Dictionary<string, AnimationKeyFrameElement>
                                {
                                    ["RudderPost1"] = new AnimationKeyFrameElement { RotationX = 0, RotationY = 20, RotationZ = 0 }
                                }
                            }
                        }
                    }
                }
                : null
        };

        shape.ResolveReferences(new TestLogger(), "mock-boat");
        return shape;
    }

    private static Shape CreateMockChestShape(
        string stepParentName,
        string texturePrefix = "chest-east-normal-generic-",
        int animVersion = 0,
        bool resolveReferences = true)
    {
        var lidFace = new ShapeElementFace { Texture = "lid", Enabled = true };
        var lid = new ShapeElement
        {
            Name = "lid",
            From = new[] { 2.0, 12.0, 2.0 },
            To = new[] { 14.0, 13.0, 13.0 },
            RotationOrigin = new[] { 8.0, 11.0, 1.0 },
            FacesResolved = new ShapeElementFace[] { null!, null!, null!, null!, lidFace, null! },
            inverseModelTransform = new float[16]
        };

        var origin = new ShapeElement
        {
            Name = "origin",
            StepParentName = stepParentName,
            From = new[] { 0.0, 0.0, 0.0 },
            To = new[] { 0.0, 0.0, 0.0 },
            RotationOrigin = new[] { 8.0, 0.0, 8.0 },
            Children = new[] { lid },
            inverseModelTransform = new float[16]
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
                    Version = animVersion,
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

        shape.SubclassForStepParenting(texturePrefix, 0f);
        if (resolveReferences)
        {
            shape.ResolveReferences(new TestLogger(), "mock-chest");
        }
        return shape;
    }

    [Fact]
    public void TryInjectSlotLidAnimation_DisambiguatesTwoIdenticalContainers()
    {
        Shape boatShape = CreateMockBoatShape();
        Shape chestA = CreateMockChestShape("LeftStorage1");
        Shape chestB = CreateMockChestShape("LeftStorage2");

        Assert.True(StowedContainerAnimationService.TryInjectSlotLidAnimation(boatShape, chestA, 5, out string? animA));
        Assert.True(StowedContainerAnimationService.TryInjectSlotLidAnimation(boatShape, chestB, 6, out string? animB));
        Assert.Equal("cargofix-lidopen-5", animA);
        Assert.Equal("cargofix-lidopen-6", animB);

        // Child animations stripped so vanilla StepParentShape won't redundantly merge
        Assert.Null(chestA.Animations);
        Assert.Null(chestB.Animations);

        // Element names disambiguated per slot, StepParentName & texture codes preserved, inverseModelTransform cleared
        ShapeElement originA = chestA.Elements[0];
        ShapeElement lidA = originA.Children![0];
        ShapeElement originB = chestB.Elements[0];
        ShapeElement lidB = originB.Children![0];

        Assert.Equal("cfslot5-chest-east-normal-generic-origin", originA.Name);
        Assert.Equal("cfslot5-chest-east-normal-generic-lid", lidA.Name);
        Assert.Equal("cfslot6-chest-east-normal-generic-origin", originB.Name);
        Assert.Equal("cfslot6-chest-east-normal-generic-lid", lidB.Name);
        Assert.Equal("LeftStorage1", originA.StepParentName);
        Assert.Equal("LeftStorage2", originB.StepParentName);
        Assert.Equal("chest-east-normal-generic-lid", lidA.FacesResolved![4].Texture);
        Assert.Null(originA.inverseModelTransform);
        Assert.Null(lidA.inverseModelTransform);

        // Step-parent into boatShape and verify full animation resolution
        var logger = new TestLogger();
        Assert.True(boatShape.StepParentShape(chestA, "chestA", "boat", logger, (_, _) => { }));
        Assert.True(boatShape.StepParentShape(chestB, "chestB", "boat", logger, (_, _) => { }));

        boatShape.InitForAnimations(logger, "boat");

        Assert.Equal(3, boatShape.Animations!.Length);
        Animation? boatAnim5 = Array.Find(boatShape.Animations, a => a.Code == "cargofix-lidopen-5");
        Animation? boatAnim6 = Array.Find(boatShape.Animations, a => a.Code == "cargofix-lidopen-6");
        Assert.NotNull(boatAnim5);
        Assert.NotNull(boatAnim6);
        Assert.True(boatAnim5!.KeyFrames[1].Elements.ContainsKey("cfslot5-chest-east-normal-generic-lid"));
        Assert.True(boatAnim6!.KeyFrames[1].Elements.ContainsKey("cfslot6-chest-east-normal-generic-lid"));
        Assert.Same(lidA, boatAnim5.KeyFrames[1].Elements["cfslot5-chest-east-normal-generic-lid"].ForElement);
        Assert.Same(lidB, boatAnim6.KeyFrames[1].Elements["cfslot6-chest-east-normal-generic-lid"].ForElement);
        Assert.NotEqual(0, lidA.JointId);
        Assert.NotEqual(0, lidB.JointId);
        Assert.NotEqual(lidA.JointId, lidB.JointId);
    }

    [Fact]
    public void TryInjectSlotLidAnimation_InitializesNullParentAnimations()
    {
        Shape raftShape = CreateMockBoatShape(withAnimations: false);
        Shape basketShape = CreateMockChestShape("LeftStorage1", "stationarybasket-east-reed-");

        Assert.True(StowedContainerAnimationService.TryInjectSlotLidAnimation(raftShape, basketShape, 0, out string? animCode));
        Assert.Equal("cargofix-lidopen-0", animCode);
        Assert.NotNull(raftShape.Animations);
        Assert.Single(raftShape.Animations);
        Assert.Equal("cargofix-lidopen-0", raftShape.Animations[0].Code);
    }

    [Fact]
    public void TryInjectSlotLidAnimation_SkipsVersionMismatchAndRespectsJointBudget()
    {
        Shape boatV0 = CreateMockBoatShape(withAnimations: true, animVersion: 0);
        Shape chestV1 = CreateMockChestShape("LeftStorage1", animVersion: 1);
        Assert.False(StowedContainerAnimationService.TryInjectSlotLidAnimation(boatV0, chestV1, 5, out _));
        Assert.Single(boatV0.Animations);

        // Fill parent shape up to MaxAnimatedElements - 16 so adding another animated element exceeds budget
        Shape fullBoat = CreateMockBoatShape(withAnimations: true, animVersion: 0);
        int limit = GlobalConstants.MaxAnimatedElements - 16;
        var elements = new Dictionary<string, AnimationKeyFrameElement>();
        for (int i = 0; i < limit; i++)
        {
            elements["bone" + i] = new AnimationKeyFrameElement { RotationY = 1 };
        }
        fullBoat.Animations[0].KeyFrames[0].Elements = elements;

        Shape extraChest = CreateMockChestShape("LeftStorage1", animVersion: 0);
        Assert.False(StowedContainerAnimationService.TryInjectSlotLidAnimation(fullBoat, extraChest, 5, out _));
    }

    [Fact]
    public void StowedLidViewerTracker_HandlesMultiPlayerOpenCloseDisconnectAndDespawn()
    {
        var tracker = new StowedLidViewerTracker();

        Assert.True(tracker.TryAddViewer(100, 5, "plr-a", out int count));
        Assert.Equal(1, count);
        Assert.False(tracker.TryAddViewer(100, 5, "plr-a", out count));
        Assert.Equal(1, count);

        Assert.True(tracker.TryAddViewer(100, 5, "plr-b", out count));
        Assert.Equal(2, count);

        Assert.True(tracker.TryAddViewer(100, 6, "plr-b", out count));
        Assert.Equal(1, count);

        Assert.Single(tracker.GetAllOpenSlots().FindAll(x => x.SlotIndex == 5));
        Assert.Equal(2, tracker.GetAllOpenSlots().Count);

        // First viewer closes slot 5 -> still 1 viewer open
        Assert.True(tracker.TryRemoveViewer(100, 5, "plr-a", out count));
        Assert.Equal(1, count);

        // Second viewer disconnects -> both slot 5 and slot 6 drop to 0
        List<(long EntityId, int SlotIndex, int NewCount)> disconnectChanges = tracker.RemovePlayer("plr-b");
        Assert.Equal(2, disconnectChanges.Count);
        Assert.All(disconnectChanges, c => Assert.Equal(0, c.NewCount));
        Assert.Equal(0, tracker.OpenSlotCount);

        // Entity despawn notifies any active open slots with 0
        Assert.True(tracker.TryAddViewer(200, 7, "plr-a", out _));
        List<(int SlotIndex, int NewCount)> despawnChanges = tracker.RemoveEntity(200);
        Assert.Single(despawnChanges);
        Assert.Equal((7, 0), despawnChanges[0]);
        Assert.Equal(0, tracker.OpenSlotCount);
    }

    [Fact]
    public void HarmonyTargets_AllResolveInVintageStory1227()
    {
        Assert.NotNull(CargoFixHarmonyPatches.ResolveAttachableAddGearToShapeMethod());

        MethodInfo? stepParent = AccessTools.Method(
            typeof(Shape),
            nameof(Shape.StepParentShape),
            new[]
            {
                typeof(Shape),
                typeof(string),
                typeof(string),
                typeof(ILogger),
                typeof(Action<string, AssetLocation>)
            });
        Assert.NotNull(stepParent);

        MethodInfo? entityOnTess = AccessTools.Method(
            typeof(Entity),
            nameof(Entity.OnTesselation),
            new[] { typeof(Shape).MakeByRefType(), typeof(string) });
        Assert.NotNull(entityOnTess);

        MethodInfo? wsInteract = AccessTools.Method(
            typeof(AttachedContainerWorkspace),
            nameof(AttachedContainerWorkspace.OnInteract),
            new[] { typeof(ItemSlot), typeof(int), typeof(Entity), typeof(EntityAgent), typeof(Vintagestory.API.MathTools.Vec3d) });
        Assert.NotNull(wsInteract);

        MethodInfo? wsClose = AccessTools.Method(
            typeof(AttachedContainerWorkspace),
            nameof(AttachedContainerWorkspace.Close),
            new[] { typeof(IPlayer) });
        Assert.NotNull(wsClose);

        FieldInfo? activeOrRunning = AccessTools.Field(typeof(AnimatorBase), "activeOrRunning");
        Assert.NotNull(activeOrRunning);

        FieldInfo? jointsById = AccessTools.Field(typeof(ClientAnimator), "jointsById");
        Assert.NotNull(jointsById);
    }

    [Fact]
    public void TryInjectSlotLidAnimation_UnresolvedWearableSupplierShape_KeepsClosedNestedLidsAtIdentity()
    {
        Shape boatShape = CreateMockBoatShape();
        Shape chestA = CreateMockChestShape("LeftStorage1", resolveReferences: false);
        Shape chestB = CreateMockChestShape("LeftStorage2", resolveReferences: false);

        // Matches BlockGenericTypedContainer (IWearableShapeSupplier): nested lid has ParentElement == null before injection
        Assert.Null(chestA.Elements[0].Children![0].ParentElement);
        Assert.Null(chestB.Elements[0].Children![0].ParentElement);

        Assert.True(StowedContainerAnimationService.TryInjectSlotLidAnimation(boatShape, chestA, 5, out _));
        Assert.True(StowedContainerAnimationService.TryInjectSlotLidAnimation(boatShape, chestB, 6, out _));

        var logger = new TestLogger();
        Assert.True(boatShape.StepParentShape(chestA, "chestA", "boat", logger, (_, _) => { }));
        Assert.True(boatShape.StepParentShape(chestB, "chestB", "boat", logger, (_, _) => { }));

        boatShape.InitForAnimations(logger, "boat");

        ShapeElement originB = chestB.Elements[0];
        ShapeElement lidA = chestA.Elements[0].Children![0];
        ShapeElement lidB = originB.Children![0];
        Assert.Same(originB, lidB.ParentElement);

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

        int baseB = lidB.JointId * 16;
        for (int i = 0; i < 16; i++)
        {
            Assert.InRange(animator.Matrices[baseB + i], identity[i] - 1e-4f, identity[i] + 1e-4f);
        }

        int baseA = lidA.JointId * 16;
        float maxDiffA = 0f;
        for (int i = 0; i < 16; i++)
        {
            maxDiffA = Math.Max(maxDiffA, Math.Abs(animator.Matrices[baseA + i] - identity[i]));
        }
        Assert.True(maxDiffA > 0.01f, "Expected open lid matrix to differ from identity");
    }
}
