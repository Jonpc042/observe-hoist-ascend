using System;
using System.Collections.Generic;
using Mechanica.Cargo;
using Mechanica.Core;
using Mechanica.Entities;
using Mechanica.Network;
using Mechanica.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Mechanica.Client;

/// <summary>
/// Articulated client renderer for all Stage-2 Sailboat Davit Cranes attached to an EntityBoat.
/// Draws jib, sliding trolley, cable, hook, carried container mesh, and syncs latched hoist rigs
/// pixel-locked with the ship's world position, yaw, and wave rocking.
/// </summary>
public sealed class DavitCraneRenderer : IRenderer
{
    private sealed class PoseState
    {
        public float DisplayYaw;
        public float DisplayTrolley;
        public float DisplayCable;
        public MultiTextureMeshRef? PayloadMesh;
        public string? CachedPayloadKey;
        public bool PayloadNeedsBlend;
        public SlingVisualProfile SlingProfile;
    }

    private readonly ICoreClientAPI capi;
    private readonly EntityBoat boat;
    private readonly EntityBehaviorSailboatDavit behavior;
    private readonly Dictionary<int, PoseState> poses = new();
    private readonly SuspendedCargoRenderer suspendedCargoRenderer;

    private MultiTextureMeshRef? jibMesh;
    private MultiTextureMeshRef? trolleyMesh;
    private MultiTextureMeshRef? cableMesh;
    private MultiTextureMeshRef? hookMesh;
    private MeshRef? highlightCubeMesh;

    private bool payloadDirty = true;
    private bool disposed;

    private readonly Matrixf modelMat = new();
    private readonly Matrixf slotMat = new();
    private readonly Matrixf jibPivotMat = new();
    private readonly Matrixf shadowMvpMat = new();
    private readonly List<int> staleSlots = new();

    public double RenderOrder => 0.5;
    public int RenderRange => 64;

    public DavitCraneRenderer(ICoreClientAPI capi, EntityBoat boat, EntityBehaviorSailboatDavit behavior)
    {
        this.capi = capi;
        this.boat = boat;
        this.behavior = behavior;
        suspendedCargoRenderer = new SuspendedCargoRenderer(capi);

        LoadPartMeshes();
        suspendedCargoRenderer.EnsureSlingsLoaded();
        highlightCubeMesh = HudElementCraneTarget.CreateHighlightCubeMesh(capi);

        capi.Event.RegisterRenderer(this, EnumRenderStage.Before, "Mechanica-davit");
        capi.Event.RegisterRenderer(this, EnumRenderStage.Opaque, "Mechanica-davit");
        capi.Event.RegisterRenderer(this, EnumRenderStage.ShadowNear, "Mechanica-davit");
        capi.Event.RegisterRenderer(this, EnumRenderStage.ShadowFar, "Mechanica-davit");
        capi.Event.RegisterRenderer(this, EnumRenderStage.AfterFinalComposition, "Mechanica-davit");
    }

    public void NotifyPayloadChanged()
    {
        payloadDirty = true;
    }

    public void RemoveSlotPose(int slotIndex)
    {
        if (poses.TryGetValue(slotIndex, out PoseState? ps))
        {
            ps.PayloadMesh?.Dispose();
            ps.PayloadMesh = null;
            poses.Remove(slotIndex);
        }
    }

    private void PruneStalePoses()
    {
        if (poses.Count <= behavior.Hosts.Count) return;

        staleSlots.Clear();
        foreach (int key in poses.Keys)
        {
            if (!behavior.Hosts.ContainsKey(key))
            {
                staleSlots.Add(key);
            }
        }
        for (int i = 0; i < staleSlots.Count; i++)
        {
            RemoveSlotPose(staleSlots[i]);
        }
    }

    private void LoadPartMeshes()
    {
        Block? texSource = capi.World.GetBlock(new AssetLocation(ModConstants.TimberCraneBlockCode));
        if (texSource == null) return;

        jibMesh = UploadShape(texSource, "shapes/entity/davit/jib.json");
        trolleyMesh = UploadShape(texSource, "shapes/entity/davit/trolley.json");
        cableMesh = UploadShape(texSource, "shapes/block/crane/cable.json");
        hookMesh = UploadShape(texSource, "shapes/block/crane/hook.json");
    }

    private MultiTextureMeshRef? UploadShape(Block textureSourceBlock, string shapePath)
    {
        var loc = new AssetLocation(ModConstants.ModId, shapePath);
        Shape? shape = Shape.TryGet(capi, loc);
        if (shape == null)
        {
            capi.Logger.Warning("[{0}] Could not load davit shape '{1}'", ModConstants.ModId, loc);
            return null;
        }

        capi.Tesselator.TesselateShape(textureSourceBlock, shape, out MeshData mesh);
        return capi.Render.UploadMultiTextureMesh(mesh);
    }

    private PoseState GetOrCreatePose(SailboatDavitInstance inst)
    {
        if (!poses.TryGetValue(inst.SlotIndex, out PoseState? ps))
        {
            ps = new PoseState
            {
                DisplayYaw = inst.State.Yaw,
                DisplayTrolley = inst.State.TrolleyOffset,
                DisplayCable = inst.State.CableDepth
            };
            poses[inst.SlotIndex] = ps;
        }
        return ps;
    }

    private void EnsurePayloadMesh(SailboatDavitInstance inst, PoseState ps)
    {
        CranePayloadData? payload = inst.State.Payload;
        string key = PayloadMeshHelper.BuildCarriedPayloadCacheKey(payload, inst.State.HasPayload);
        if (key == ps.CachedPayloadKey) return;

        ps.PayloadMesh?.Dispose();
        ps.PayloadMesh = null;
        ps.PayloadNeedsBlend = false;
        ps.SlingProfile = SlingVisualProfile.None;
        ps.CachedPayloadKey = key;

        if (!inst.State.HasPayload || payload == null || string.IsNullOrEmpty(payload.BlockCode)) return;

        try
        {
            MeshData? mesh = PayloadMeshHelper.BuildCarriedPayloadMesh(capi, payload, out bool needsBlend);
            if (mesh != null)
            {
                ps.PayloadNeedsBlend = needsBlend;
                ps.PayloadMesh = capi.Render.UploadMultiTextureMesh(mesh);
                ps.SlingProfile = suspendedCargoRenderer.ResolveSlingProfile(payload);
            }
        }
        catch (Exception ex)
        {
            capi.Logger.Warning("[{0}] Davit failed to tesselate carried block '{1}': {2}", ModConstants.ModId, payload.BlockCode, ex.Message);
        }
    }

    public static void BuildJibPivotMatrix(
        Matrixf srcSlotMat,
        float jibPivotHeight,
        float worldYaw,
        Matrixf outJibPivotMat)
    {
        Vec4f slotFwd = srcSlotMat.TransformVector(new Vec4f(0f, 0f, 1f, 0f));
        float slotYaw = MathF.Atan2(slotFwd.X, slotFwd.Z);
        outJibPivotMat
            .Set(srcSlotMat.Values)
            .Translate(0.5f, jibPivotHeight, 0.5f)
            .RotateY(worldYaw - slotYaw);
    }

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
    {
        if (disposed || jibMesh == null || behavior.Hosts.Count == 0) return;

        if (stage == EnumRenderStage.Before)
        {
            PruneStalePoses();
            foreach (SailboatDavitInstance inst in behavior.Hosts.Values)
            {
                PoseState ps = GetOrCreatePose(inst);
                InterpolatePose(inst, ps, deltaTime);

                if (inst.State.HasLatchedEntity
                    && capi.World?.GetEntityById(inst.State.LatchedEntityId) is EntityHoistCage cage)
                {
                    float worldYaw = CraneKinematics.NormalizeYaw(inst.BaseWorldYaw + ps.DisplayYaw);
                    double hx, hy, hz;
                    if (CarrierSlotService.TryBuildSlotWorldTransform(boat, inst.AttachmentPointCode, slotMat))
                    {
                        BuildJibPivotMatrix(slotMat, inst.Envelope.JibPivotHeight, worldYaw, jibPivotMat);
                        Vec4f trolleyRel = jibPivotMat.TransformVector(new Vec4f(0f, 0f, ps.DisplayTrolley, 1f));
                        hx = boat.Pos.X + trolleyRel.X;
                        hy = boat.Pos.InternalY + trolleyRel.Y - ps.DisplayCable;
                        hz = boat.Pos.Z + trolleyRel.Z;
                    }
                    else
                    {
                        Vec3d pivot = inst.AnchorWorldPos;
                        (hx, hy, hz) = CraneKinematics.ComputeHookWorldPos(
                            pivot.X, pivot.Y, pivot.Z,
                            worldYaw, ps.DisplayTrolley, ps.DisplayCable, inst.Envelope);
                    }

                    float cageYaw = CraneKinematics.ComputeRotatedPayloadYaw(
                        inst.State.LatchedEntityOriginalYaw,
                        inst.State.LatchedEntityPickupJibYaw,
                        worldYaw);
                    cage.SyncFromCraneClient(hx, hy, hz, cageYaw);
                }
            }
            return;
        }

        if (stage == EnumRenderStage.AfterFinalComposition)
        {
            if (CraneNetworkSystem.ResolveMountedCraneHost(capi.World?.Player?.Entity?.MountedOn) is SailboatDavitInstance mountedDavit
                && mountedDavit.HostId.EntityId == boat.EntityId)
            {
                HudElementCraneTarget.RenderTargetSlotHighlight(capi, mountedDavit, highlightCubeMesh, modelMat);
            }
            return;
        }

        if (stage == EnumRenderStage.Opaque && payloadDirty)
        {
            payloadDirty = false;
            foreach (SailboatDavitInstance inst in behavior.Hosts.Values)
            {
                EnsurePayloadMesh(inst, GetOrCreatePose(inst));
            }
        }

        IRenderAPI rpi = capi.Render;
        EntityPlayer? playerEntity = capi.World?.Player?.Entity;
        if (playerEntity == null) return;

        Vec3d camPos = playerEntity.CameraPos;
        BlockPos boatBlockPos = boat.Pos.AsBlockPos;

        rpi.GlDisableCullFace();

        IStandardShaderProgram? prog = null;
        if (stage == EnumRenderStage.Opaque)
        {
            prog = rpi.PreparedStandardShader(boatBlockPos.X, boatBlockPos.InternalY + 2, boatBlockPos.Z);
            prog.ViewMatrix = rpi.CameraMatrixOriginf;
            prog.ProjectionMatrix = rpi.CurrentProjectionMatrix;
        }

        foreach (SailboatDavitInstance inst in behavior.Hosts.Values)
        {
            PoseState ps = GetOrCreatePose(inst);
            float worldYaw = CraneKinematics.NormalizeYaw(inst.BaseWorldYaw + ps.DisplayYaw);

            if (CarrierSlotService.TryBuildSlotModelMatrix(boat, playerEntity, inst.AttachmentPointCode, slotMat))
            {
                BuildJibPivotMatrix(slotMat, inst.Envelope.JibPivotHeight, worldYaw, jibPivotMat);
            }
            else
            {
                Vec3d pivot = inst.AnchorWorldPos;
                float baseX = (float)(pivot.X - camPos.X);
                float baseY = (float)(pivot.Y + inst.Envelope.JibPivotHeight - camPos.Y);
                float baseZ = (float)(pivot.Z - camPos.Z);
                jibPivotMat
                    .Identity()
                    .Translate(baseX, baseY, baseZ)
                    .RotateY(worldYaw);
            }

            // 1. Rotating Jib (bolted to rocking mast pivot)
            modelMat
                .Set(jibPivotMat.Values)
                .Translate(-0.5f, 0f, -0.5f);
            RenderMesh(rpi, prog, stage, jibMesh, modelMat);

            // 2. Sliding Trolley (bolted to jib)
            if (trolleyMesh != null)
            {
                modelMat
                    .Set(jibPivotMat.Values)
                    .Translate(0f, 0f, ps.DisplayTrolley)
                    .Translate(-0.5f, 0f, -0.5f);
                RenderMesh(rpi, prog, stage, trolleyMesh, modelMat);
            }

            // World-vertical plumb line from the rocking trolley sheave
            Vec4f trolleyCam = jibPivotMat.TransformVector(new Vec4f(0f, 0f, ps.DisplayTrolley, 1f));

            // 3. Scaled Cable (hangs plumb down world -Y)
            if (cableMesh != null)
            {
                modelMat
                    .Identity()
                    .Translate(trolleyCam.X, trolleyCam.Y - ps.DisplayCable, trolleyCam.Z)
                    .RotateY(worldYaw)
                    .Scale(1f, ps.DisplayCable, 1f)
                    .Translate(-0.5f, 0f, -0.5f);
                RenderMesh(rpi, prog, stage, cableMesh, modelMat);
            }

            // 4. Hook Assembly
            if (hookMesh != null)
            {
                modelMat
                    .Identity()
                    .Translate(trolleyCam.X, trolleyCam.Y - ps.DisplayCable, trolleyCam.Z)
                    .RotateY(worldYaw)
                    .Translate(-0.5f, 0f, -0.5f);
                RenderMesh(rpi, prog, stage, hookMesh, modelMat);
            }

            // 5. Carried Container Mesh
            if (ps.PayloadMesh != null && inst.State.HasPayload && inst.State.Payload != null)
            {
                CranePayloadData payload = inst.State.Payload;
                float payloadWorldYaw = CraneKinematics.ComputeRotatedPayloadYaw(
                    payload.OriginalMeshAngle,
                    payload.PickupJibYaw,
                    worldYaw);

                float payloadBaseY = trolleyCam.Y - ps.DisplayCable - 1.0f - CraneConfig.HookToPayloadTopOffset;

                modelMat
                    .Identity()
                    .Translate(trolleyCam.X, payloadBaseY, trolleyCam.Z)
                    .RotateY(payloadWorldYaw)
                    .Translate(-0.5f, 0f, -0.5f);
                suspendedCargoRenderer.RenderSuspendedContainerAndHarness(
                    rpi,
                    prog,
                    stage,
                    ps.PayloadMesh,
                    ps.PayloadNeedsBlend,
                    ps.SlingProfile,
                    modelMat,
                    shadowMvpMat);
            }
        }

        prog?.Stop();
    }

    private void RenderMesh(
        IRenderAPI rpi,
        IStandardShaderProgram? prog,
        EnumRenderStage stage,
        MultiTextureMeshRef mesh,
        Matrixf mat)
    {
        if (stage == EnumRenderStage.Opaque && prog != null)
        {
            prog.ModelMatrix = mat.Values;
            rpi.RenderMultiTextureMesh(mesh, "tex");
        }
        else
        {
            shadowMvpMat.Set(rpi.CurrentProjectionMatrix).Mul(rpi.CurrentModelviewMatrix).Mul(mat.Values);
            rpi.CurrentActiveShader.UniformMatrix("mvpMatrix", shadowMvpMat.Values);
            rpi.CurrentActiveShader.Uniform("origin", new Vec3f());
            rpi.RenderMultiTextureMesh(mesh, "tex2d");
        }
    }

    private static void InterpolatePose(SailboatDavitInstance inst, PoseState ps, float dt)
    {
        float blend = Math.Clamp(dt * 14f, 0f, 1f);
        float targetYaw = inst.State.Yaw;
        float diff = targetYaw - ps.DisplayYaw;
        while (diff > MathF.PI) diff -= CraneKinematics.TwoPi;
        while (diff < -MathF.PI) diff += CraneKinematics.TwoPi;
        ps.DisplayYaw = CraneKinematics.NormalizeYaw(ps.DisplayYaw + diff * blend);

        ps.DisplayTrolley += (inst.State.TrolleyOffset - ps.DisplayTrolley) * blend;
        ps.DisplayCable += (inst.State.CableDepth - ps.DisplayCable) * blend;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;

        capi.Event.UnregisterRenderer(this, EnumRenderStage.Before);
        capi.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
        capi.Event.UnregisterRenderer(this, EnumRenderStage.ShadowFar);
        capi.Event.UnregisterRenderer(this, EnumRenderStage.ShadowNear);
        capi.Event.UnregisterRenderer(this, EnumRenderStage.AfterFinalComposition);

        jibMesh?.Dispose();
        trolleyMesh?.Dispose();
        cableMesh?.Dispose();
        hookMesh?.Dispose();
        highlightCubeMesh?.Dispose();
        suspendedCargoRenderer.Dispose();

        foreach (PoseState ps in poses.Values)
        {
            ps.PayloadMesh?.Dispose();
            ps.PayloadMesh = null;
        }
        poses.Clear();
    }
}
