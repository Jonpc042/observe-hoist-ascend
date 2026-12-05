using System;
using GalacticStoryCore.Blocks;
using GalacticStoryCore.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace GalacticStoryCore.Client;

/// <summary>
/// Articulated client renderer for the Portable Timber Launch Rail A-frame stand,
/// thin open V-trough with side aiming lever, and loaded rocket.
/// </summary>
public sealed class LaunchRailRenderer : IRenderer, IDisposable
{
    private readonly ICoreClientAPI capi;
    private readonly BlockEntityLaunchRail be;

    private MultiTextureMeshRef? standMesh;
    private MultiTextureMeshRef? troughMesh;
    private MultiTextureMeshRef? rocketMesh;
    private readonly Matrixf modelMat = new();
    private readonly Matrixf shadowMvpMat = new();
    private bool disposed;

    public double RenderOrder => 0.5;
    public int RenderRange => 64;

    public LaunchRailRenderer(ICoreClientAPI capi, BlockEntityLaunchRail be)
    {
        this.capi = capi;
        this.be = be;

        LoadMeshes();

        capi.Event.RegisterRenderer(this, EnumRenderStage.Opaque, "galacticstorycore-launchrail");
        capi.Event.RegisterRenderer(this, EnumRenderStage.ShadowNear, "galacticstorycore-launchrail");
        capi.Event.RegisterRenderer(this, EnumRenderStage.ShadowFar, "galacticstorycore-launchrail");
    }

    private void LoadMeshes()
    {
        Block? railBlock = be.Block ?? capi.World.GetBlock(new AssetLocation(ModConstants.LaunchRailBlockCode));
        if (railBlock != null)
        {
            standMesh = UploadBlockShape(railBlock, "shapes/block/rocket/launchrail-base.json");
            troughMesh = UploadBlockShape(railBlock, "shapes/block/rocket/launchrail-trough.json");
        }

        Item? rocketItem = capi.World.GetItem(new AssetLocation(ModConstants.BlackPowderRocketItemCode));
        if (rocketItem != null)
        {
            try
            {
                capi.Tesselator.TesselateItem(rocketItem, out MeshData mesh);
                rocketMesh = capi.Render.UploadMultiTextureMesh(mesh);
            }
            catch (Exception ex)
            {
                capi.Logger.Warning("[{0}] Failed to tesselate launch rail rocket mesh: {1}", ModConstants.ModId, ex.Message);
            }
        }
    }

    private MultiTextureMeshRef? UploadBlockShape(Block sourceBlock, string shapePath)
    {
        Shape? shape = Shape.TryGet(capi, new AssetLocation(ModConstants.ModId, shapePath));
        if (shape == null)
        {
            capi.Logger.Warning("[{0}] LaunchRailRenderer missing shape '{1}'.", ModConstants.ModId, shapePath);
            return null;
        }

        capi.Tesselator.TesselateShape(sourceBlock, shape, out MeshData mesh);
        return capi.Render.UploadMultiTextureMesh(mesh);
    }

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
    {
        if (disposed || troughMesh == null) return;

        IRenderAPI rpi = capi.Render;
        Vec3d camPos = capi.World.Player.Entity.CameraPos;
        BlockPos pos = be.Pos;

        float baseX = (float)(pos.X + 0.5 - camPos.X);
        float baseY = (float)(pos.InternalY - camPos.Y);
        float baseZ = (float)(pos.Z + 0.5 - camPos.Z);

        float pivotX = baseX;
        float pivotY = (float)(pos.InternalY + 0.62 - camPos.Y);
        float pivotZ = baseZ;

        float baseYawRad = RocketBallistics.NormalizeYawDegrees(be.BaseYawDegrees) * GameMath.DEG2RAD;
        float yawRad = RocketBallistics.NormalizeYawDegrees(be.YawDegrees) * GameMath.DEG2RAD;
        float tiltRad = MathF.PI * 0.5f - RocketBallistics.ClampPitchDegrees(be.PitchDegrees) * GameMath.DEG2RAD;

        IStandardShaderProgram? prog = null;
        if (stage == EnumRenderStage.Opaque)
        {
            prog = rpi.PreparedStandardShader(pos.X, pos.InternalY, pos.Z);
            prog.ViewMatrix = rpi.CameraMatrixOriginf;
            prog.ProjectionMatrix = rpi.CurrentProjectionMatrix;
        }

        if (standMesh != null)
        {
            modelMat
                .Identity()
                .Translate(baseX, baseY, baseZ)
                .RotateY(baseYawRad)
                .Translate(-0.5f, 0.0f, -0.5f);
            RenderMesh(rpi, prog, stage, standMesh, modelMat);
        }

        modelMat
            .Identity()
            .Translate(pivotX, pivotY, pivotZ)
            .RotateY(yawRad)
            .RotateX(tiltRad)
            .Translate(-0.5f, -0.35f, -0.5f);
        RenderMesh(rpi, prog, stage, troughMesh, modelMat);

        if (be.HasRocket && rocketMesh != null)
        {
            modelMat
                .Identity()
                .Translate(pivotX, pivotY, pivotZ)
                .RotateY(yawRad)
                .RotateX(tiltRad)
                .Translate(-0.5f, -0.1f, -0.5f);
            RenderMesh(rpi, prog, stage, rocketMesh, modelMat);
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
        else if (stage == EnumRenderStage.ShadowNear || stage == EnumRenderStage.ShadowFar)
        {
            shadowMvpMat.Set(rpi.CurrentProjectionMatrix).Mul(rpi.CurrentModelviewMatrix).Mul(mat.Values);
            rpi.CurrentActiveShader.UniformMatrix("mvpMatrix", shadowMvpMat.Values);
            rpi.CurrentActiveShader.Uniform("origin", new Vec3f());
            rpi.RenderMultiTextureMesh(mesh, "tex2d");
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;

        capi.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
        capi.Event.UnregisterRenderer(this, EnumRenderStage.ShadowNear);
        capi.Event.UnregisterRenderer(this, EnumRenderStage.ShadowFar);

        standMesh?.Dispose();
        standMesh = null;
        troughMesh?.Dispose();
        troughMesh = null;
        rocketMesh?.Dispose();
        rocketMesh = null;
    }
}
