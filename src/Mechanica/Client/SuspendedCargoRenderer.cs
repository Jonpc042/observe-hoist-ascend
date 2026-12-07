using System;
using System.Collections.Generic;
using Mechanica.Cargo;
using Mechanica.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace Mechanica.Client;

/// <summary>
/// Shared client renderer helper for Suspended Container Cargo and its Cargo Harness
/// (rope sling) across both Timber Derrick Cranes and Sailboat Davits.
/// </summary>
public sealed class SuspendedCargoRenderer : IDisposable
{
    private readonly ICoreClientAPI capi;
    private readonly Dictionary<SlingVisualProfile, MultiTextureMeshRef> slingMeshes = new();
    private bool slingsLoaded;
    private bool disposed;

    public SuspendedCargoRenderer(ICoreClientAPI capi)
    {
        this.capi = capi;
    }

    public void EnsureSlingsLoaded()
    {
        if (slingsLoaded || disposed) return;
        slingsLoaded = true;

        Block? texSource = capi.World?.GetBlock(new AssetLocation(ModConstants.TimberCraneBlockCode));
        if (texSource == null) return;

        TryUploadSling(texSource, SlingVisualProfile.BoxCrate, "shapes/block/crane/sling-box.json");
        TryUploadSling(texSource, SlingVisualProfile.Barrel, "shapes/block/crane/sling-barrel.json");
        TryUploadSling(texSource, SlingVisualProfile.StorageVessel, "shapes/block/crane/sling-vessel.json");
        TryUploadSling(texSource, SlingVisualProfile.IrregularNet, "shapes/block/crane/sling-box.json");
    }

    private void TryUploadSling(Block texSource, SlingVisualProfile profile, string shapePath)
    {
        var loc = new AssetLocation(ModConstants.ModId, shapePath);
        Shape? shape = Shape.TryGet(capi, loc);
        if (shape == null)
        {
            capi.Logger.Warning("[{0}] Could not load Cargo Harness shape '{1}'", ModConstants.ModId, loc);
            return;
        }

        capi.Tesselator.TesselateShape(texSource, shape, out MeshData mesh);
        slingMeshes[profile] = capi.Render.UploadMultiTextureMesh(mesh);
    }

    public SlingVisualProfile ResolveSlingProfile(CranePayloadData? payload)
    {
        if (payload == null || capi.World == null) return SlingVisualProfile.None;
        return CargoRegistry.GetSlingProfile(capi.World, payload);
    }

    public void RenderSuspendedContainerAndHarness(
        IRenderAPI rpi,
        IStandardShaderProgram? prog,
        EnumRenderStage stage,
        MultiTextureMeshRef payloadMesh,
        bool payloadNeedsBlend,
        SlingVisualProfile slingProfile,
        Matrixf modelMat,
        Matrixf shadowMvpMat)
    {
        bool toggleBlend = stage == EnumRenderStage.Opaque && payloadNeedsBlend;
        if (toggleBlend) rpi.GlToggleBlend(true);
        RenderMesh(rpi, prog, stage, payloadMesh, modelMat, shadowMvpMat);
        if (toggleBlend) rpi.GlToggleBlend(false);

        if (slingProfile != SlingVisualProfile.None
            && slingProfile != SlingVisualProfile.BuiltInShackle
            && slingMeshes.TryGetValue(slingProfile, out MultiTextureMeshRef? slingMesh)
            && slingMesh != null)
        {
            RenderMesh(rpi, prog, stage, slingMesh, modelMat, shadowMvpMat);
        }
    }

    public static void RenderMesh(
        IRenderAPI rpi,
        IStandardShaderProgram? prog,
        EnumRenderStage stage,
        MultiTextureMeshRef mesh,
        Matrixf mat,
        Matrixf shadowMvpMat)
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

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;

        foreach (MultiTextureMeshRef mesh in slingMeshes.Values)
        {
            mesh?.Dispose();
        }
        slingMeshes.Clear();
    }
}
