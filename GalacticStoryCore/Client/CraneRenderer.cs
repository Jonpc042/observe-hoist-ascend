using System;
using GalacticStoryCore.Blocks;
using GalacticStoryCore.Core;
using GalacticStoryCore.Entities;
using GalacticStoryCore.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace GalacticStoryCore.Client;

/// <summary>
/// Articulated client renderer for the Tier 1 Pivoting Timber Derrick Crane.
/// Draws the rotating jib, sliding trolley, 0-32m scaled cable, hook, carried container mesh,
/// and rear compound-pulley Boat Anchor counterweight, while syncing latched cages in Before stage.
/// </summary>
public sealed class CraneRenderer : IRenderer
{
    private readonly ICoreClientAPI capi;
    private readonly BlockEntityTimberCrane be;

    private MultiTextureMeshRef? jibMesh;
    private MultiTextureMeshRef? trolleyMesh;
    private MultiTextureMeshRef? cableMesh;
    private MultiTextureMeshRef? hookMesh;
    private MultiTextureMeshRef? payloadMesh;
    private MultiTextureMeshRef? counterweightMesh;

    private string? cachedPayloadKey;
    private bool payloadDirty = true;
    private string? cachedCounterweightCode;
    private bool counterweightDirty = true;
    private bool disposed;

    private float displayYaw;
    private float displayTrolley;
    private float displayCable;

    private readonly Matrixf modelMat = new();
    private readonly Matrixf shadowMvpMat = new();

    public double RenderOrder => 0.5;
    public int RenderRange => 64;

    public CraneRenderer(ICoreClientAPI capi, BlockEntityTimberCrane be)
    {
        this.capi = capi;
        this.be = be;

        displayYaw = be.State.Yaw;
        displayTrolley = be.State.TrolleyOffset;
        displayCable = be.State.CableDepth;

        LoadCranePartMeshes();

        capi.Event.RegisterRenderer(this, EnumRenderStage.Before, "galacticstorycore-crane");
        capi.Event.RegisterRenderer(this, EnumRenderStage.Opaque, "galacticstorycore-crane");
        capi.Event.RegisterRenderer(this, EnumRenderStage.ShadowNear, "galacticstorycore-crane");
        capi.Event.RegisterRenderer(this, EnumRenderStage.ShadowFar, "galacticstorycore-crane");
    }

    public void NotifyPayloadChanged()
    {
        payloadDirty = true;
    }

    public void NotifyCounterweightChanged()
    {
        counterweightDirty = true;
    }

    private void LoadCranePartMeshes()
    {
        Block? craneBlock = be.Block ?? capi.World.GetBlock(new AssetLocation(ModConstants.TimberCraneBlockCode));
        if (craneBlock == null) return;

        jibMesh = UploadShape(craneBlock, "shapes/block/crane/jib.json");
        trolleyMesh = UploadShape(craneBlock, "shapes/block/crane/trolley.json");
        cableMesh = UploadShape(craneBlock, "shapes/block/crane/cable.json");
        hookMesh = UploadShape(craneBlock, "shapes/block/crane/hook.json");
    }

    private MultiTextureMeshRef? UploadShape(Block textureSourceBlock, string shapePath)
    {
        var loc = new AssetLocation(ModConstants.ModId, shapePath);
        Shape? shape = Shape.TryGet(capi, loc);
        if (shape == null)
        {
            capi.Logger.Warning("[{0}] Could not load crane shape '{1}'", ModConstants.ModId, loc);
            return null;
        }

        capi.Tesselator.TesselateShape(textureSourceBlock, shape, out MeshData mesh);
        return capi.Render.UploadMultiTextureMesh(mesh);
    }

    private void EnsurePayloadMesh()
    {
        if (!payloadDirty) return;
        payloadDirty = false;

        CranePayloadData? payload = be.State.Payload;
        string? code = be.State.HasPayload ? payload?.BlockCode : null;
        string? type = null;
        string? label = null;
        string? lidState = null;

        if (payload != null && payload.AttributesBytes.Length > 0)
        {
            try
            {
                TreeAttribute tree = TreeAttribute.CreateFromBytes(payload.AttributesBytes);
                type = tree.GetString("type", string.Empty);
                label = tree.GetString("label", string.Empty);
                lidState = tree.GetString("lidState", string.Empty);
            }
            catch
            {
                type = null;
                label = null;
                lidState = null;
            }
        }

        string? key = code == null ? null : $"{code}|{type ?? string.Empty}|{label ?? string.Empty}|{lidState ?? string.Empty}";
        if (key == cachedPayloadKey) return;

        payloadMesh?.Dispose();
        payloadMesh = null;
        cachedPayloadKey = key;

        if (string.IsNullOrEmpty(code)) return;

        Block? payloadBlock = capi.World.GetBlock(new AssetLocation(code));
        if (payloadBlock == null || payloadBlock.Id == 0) return;

        try
        {
            MeshData? mesh = null;

            if (payloadBlock is BlockGenericTypedContainer gtc)
            {
                string resolvedType = string.IsNullOrEmpty(type)
                    ? gtc.Attributes?["defaultType"]?.AsString("normal-generic") ?? "normal-generic"
                    : type!;
                string? shapename = gtc.Attributes?["shape"]?[resolvedType]?.AsString();
                if (!string.IsNullOrEmpty(shapename))
                {
                    mesh = gtc.GenMesh(capi, resolvedType, shapename, capi.Tesselator, new Vec3f());
                }
            }
            else if (payloadBlock is BlockCrate crate)
            {
                string resolvedType = string.IsNullOrEmpty(type)
                    ? (crate.Props?.DefaultType ?? "wood-aged")
                    : type!;
                string resolvedLid = string.IsNullOrEmpty(lidState) ? "closed" : lidState!;
                CompositeShape? cshape = crate.Props?[resolvedType]?.Shape;
                if (cshape != null)
                {
                    mesh = crate.GenMesh(
                        capi,
                        null,
                        resolvedType,
                        string.IsNullOrEmpty(label) ? null : label,
                        resolvedLid,
                        cshape,
                        new Vec3f());
                }
            }

            if (mesh == null)
            {
                capi.Tesselator.TesselateBlock(payloadBlock, out mesh);
                if (payloadBlock.Shape != null && MathF.Abs(payloadBlock.Shape.rotateY) > 0.01f)
                {
                    mesh.Rotate(new Vec3f(0.5f, 0.5f, 0.5f), 0f, -payloadBlock.Shape.rotateY * GameMath.DEG2RAD, 0f);
                }
            }

            payloadMesh = capi.Render.UploadMultiTextureMesh(mesh);
        }
        catch (Exception ex)
        {
            capi.Logger.Warning("[{0}] Failed to tesselate carried block '{1}': {2}", ModConstants.ModId, code, ex.Message);
        }
    }

    private void EnsureCounterweightMesh()
    {
        if (!counterweightDirty) return;
        counterweightDirty = false;

        string? code = be.State.HasCounterweight ? be.State.CounterweightCode : null;
        if (code == cachedCounterweightCode) return;

        counterweightMesh?.Dispose();
        counterweightMesh = null;
        cachedCounterweightCode = code;

        if (string.IsNullOrEmpty(code)) return;

        Item? anchorItem = capi.World.GetItem(new AssetLocation(code));
        if (anchorItem == null) return;

        try
        {
            capi.Tesselator.TesselateItem(anchorItem, out MeshData mesh);
            counterweightMesh = capi.Render.UploadMultiTextureMesh(mesh);
        }
        catch (Exception ex)
        {
            capi.Logger.Warning("[{0}] Failed to tesselate counterweight '{1}': {2}", ModConstants.ModId, code, ex.Message);
        }
    }

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
    {
        if (disposed || jibMesh == null) return;

        if (stage == EnumRenderStage.Before)
        {
            InterpolatePose(deltaTime);

            if (be.State.HasLatchedEntity
                && capi.World?.GetEntityById(be.State.LatchedEntityId) is EntityHoistCage cage)
            {
                var (hx, hy, hz) = CraneKinematics.ComputeHookWorldPos(
                    be.Pos.X,
                    be.Pos.InternalY,
                    be.Pos.Z,
                    displayYaw,
                    displayTrolley,
                    displayCable);
                float cageYaw = CraneKinematics.ComputeRotatedPayloadYaw(
                    be.State.LatchedEntityOriginalYaw,
                    be.State.LatchedEntityPickupJibYaw,
                    displayYaw);
                cage.SyncFromCraneClient(hx, hy, hz, cageYaw);
            }
            return;
        }

        if (stage == EnumRenderStage.Opaque)
        {
            EnsurePayloadMesh();
            EnsureCounterweightMesh();
        }

        IRenderAPI rpi = capi.Render;
        Vec3d camPos = capi.World.Player.Entity.CameraPos;
        BlockPos pos = be.Pos;

        float baseX = (float)(pos.X + 0.5 - camPos.X);
        float baseY = (float)(pos.InternalY + CraneConfig.JibPivotHeight - camPos.Y);
        float baseZ = (float)(pos.Z + 0.5 - camPos.Z);

        rpi.GlDisableCullFace();

        IStandardShaderProgram? prog = null;
        if (stage == EnumRenderStage.Opaque)
        {
            prog = rpi.PreparedStandardShader(pos.X, pos.InternalY + 3, pos.Z);
            prog.ViewMatrix = rpi.CameraMatrixOriginf;
            prog.ProjectionMatrix = rpi.CurrentProjectionMatrix;
        }

        // 1. Rotating Jib
        modelMat
            .Identity()
            .Translate(baseX, baseY, baseZ)
            .RotateY(displayYaw)
            .Translate(-0.5f, 0f, -0.5f);
        RenderMesh(rpi, prog, stage, jibMesh, modelMat);

        // 2. Sliding Trolley
        if (trolleyMesh != null)
        {
            modelMat
                .Identity()
                .Translate(baseX, baseY, baseZ)
                .RotateY(displayYaw)
                .Translate(0f, 0f, displayTrolley)
                .Translate(-0.5f, 0f, -0.5f);
            RenderMesh(rpi, prog, stage, trolleyMesh, modelMat);
        }

        // 3. Vertically Scaled Cable (0.5..32 blocks)
        if (cableMesh != null)
        {
            modelMat
                .Identity()
                .Translate(baseX, baseY, baseZ)
                .RotateY(displayYaw)
                .Translate(0f, -displayCable, displayTrolley)
                .Scale(1f, displayCable, 1f)
                .Translate(-0.5f, 0f, -0.5f);
            RenderMesh(rpi, prog, stage, cableMesh, modelMat);
        }

        // 4. Hook Assembly
        if (hookMesh != null)
        {
            modelMat
                .Identity()
                .Translate(baseX, baseY, baseZ)
                .RotateY(displayYaw)
                .Translate(0f, -displayCable, displayTrolley)
                .Translate(-0.5f, 0f, -0.5f);
            RenderMesh(rpi, prog, stage, hookMesh, modelMat);
        }

        // 5. Carried Container Mesh (preserves OriginalMeshAngle + jib rotation delta)
        if (payloadMesh != null && be.State.HasPayload && be.State.Payload != null)
        {
            CranePayloadData payload = be.State.Payload;
            float payloadWorldYaw = CraneKinematics.ComputeRotatedPayloadYaw(
                payload.OriginalMeshAngle,
                payload.PickupJibYaw,
                displayYaw);

            float hookWorldX = baseX + MathF.Sin(displayYaw) * displayTrolley;
            float hookWorldY = baseY - displayCable - 1.0f - CraneConfig.HookToPayloadTopOffset;
            float hookWorldZ = baseZ + MathF.Cos(displayYaw) * displayTrolley;

            modelMat
                .Identity()
                .Translate(hookWorldX, hookWorldY, hookWorldZ)
                .RotateY(payloadWorldYaw)
                .Translate(-0.5f, 0f, -0.5f);
            RenderMesh(rpi, prog, stage, payloadMesh, modelMat);
        }

        // 6. Rear Compound-Pulley Counterweight (Boat Anchor)
        if (be.State.HasCounterweight && counterweightMesh != null)
        {
            float counterDrop = CraneKinematics.ComputeCounterweightDrop(displayCable);

            if (cableMesh != null)
            {
                modelMat
                    .Identity()
                    .Translate(baseX, baseY, baseZ)
                    .RotateY(displayYaw)
                    .Translate(0f, -counterDrop, -CraneConfig.CounterweightArmOffset)
                    .Scale(1f, counterDrop, 1f)
                    .Translate(-0.5f, 0f, -0.5f);
                RenderMesh(rpi, prog, stage, cableMesh, modelMat);
            }

            modelMat
                .Identity()
                .Translate(baseX, baseY, baseZ)
                .RotateY(displayYaw)
                .Translate(0f, -counterDrop - 0.55f, -CraneConfig.CounterweightArmOffset)
                .Translate(-0.5f, 0f, -0.5f);
            RenderMesh(rpi, prog, stage, counterweightMesh, modelMat);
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

    private void InterpolatePose(float dt)
    {
        float blend = Math.Clamp(dt * 14f, 0f, 1f);

        float targetYaw = be.State.Yaw;
        float diff = targetYaw - displayYaw;
        while (diff > MathF.PI) diff -= CraneKinematics.TwoPi;
        while (diff < -MathF.PI) diff += CraneKinematics.TwoPi;
        displayYaw = CraneKinematics.NormalizeYaw(displayYaw + diff * blend);

        displayTrolley += (be.State.TrolleyOffset - displayTrolley) * blend;
        displayCable += (be.State.CableDepth - displayCable) * blend;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;

        capi.Event.UnregisterRenderer(this, EnumRenderStage.Before);
        capi.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
        capi.Event.UnregisterRenderer(this, EnumRenderStage.ShadowFar);
        capi.Event.UnregisterRenderer(this, EnumRenderStage.ShadowNear);

        jibMesh?.Dispose();
        trolleyMesh?.Dispose();
        cableMesh?.Dispose();
        hookMesh?.Dispose();
        payloadMesh?.Dispose();
        counterweightMesh?.Dispose();

        jibMesh = null;
        trolleyMesh = null;
        cableMesh = null;
        hookMesh = null;
        payloadMesh = null;
        counterweightMesh = null;
    }
}
