using System;
using System.Collections.Generic;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

/// <summary>
/// Renders vanilla interior contents (item fill plane for open crates, and liquid/solid fill
/// for unsealed barrels when enabled) inside Cargo Slots of any EntityBehaviorAttachable Carrier.
/// </summary>
internal sealed class StowedCargoContentsRenderer : IRenderer
{
    private readonly record struct SlotRenderKey(long EntityId, int SlotIndex);

    private sealed class CachedSlotMesh
    {
        public string ContentKey = string.Empty;
        public MultiTextureMeshRef? Mesh;
        public bool NeedsBlend;
        public long LastSeenTick;
    }

    private readonly ICoreClientAPI capi;
    private readonly CargoFixRuntime runtime;
    private readonly Dictionary<SlotRenderKey, CachedSlotMesh> cache = new();
    private readonly List<SlotRenderKey> staleKeys = new();
    private readonly Matrixf modelMat = new();
    private long renderTick;
    private bool disposed;

    public double RenderOrder => 0.85;
    public int RenderRange => 48;

    public StowedCargoContentsRenderer(ICoreClientAPI capi, CargoFixRuntime runtime)
    {
        this.capi = capi;
        this.runtime = runtime;
        capi.Event.RegisterRenderer(this, EnumRenderStage.Opaque, "oha-cargofix-stowed-contents");
    }

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
    {
        if (disposed || stage != EnumRenderStage.Opaque) return;

        bool renderCrates = runtime.Election.EnableStowedOpenCrateContentsRender;
        bool renderBarrels = runtime.Election.EnableBoatableBarrels;
        if (!renderCrates && !renderBarrels) return;

        EntityPlayer? playerEntity = capi.World.Player?.Entity;
        if (playerEntity == null || capi.World.LoadedEntities == null) return;

        renderTick++;
        Vec3d camPos = playerEntity.CameraPos;
        double maxDistSq = RenderRange * RenderRange;

        IRenderAPI rpi = capi.Render;
        IStandardShaderProgram? prog = null;

        try
        {
            foreach (Entity entity in capi.World.LoadedEntities.Values)
            {
                if (entity == null || !entity.Alive || entity is EntityPlayer) continue;

                double dx = entity.Pos.X - camPos.X;
                double dy = entity.Pos.InternalY - camPos.Y;
                double dz = entity.Pos.Z - camPos.Z;
                if (dx * dx + dy * dy + dz * dz > maxDistSq) continue;

                EntityBehaviorAttachable? attachable = entity.GetBehavior<EntityBehaviorAttachable>();
                if (attachable == null) continue;

                WearableSlotConfig[]? configs = AttachableSlotHelper.GetWearableSlotConfigs(entity);
                if (configs == null) continue;

                IAnimator? animator = entity.AnimManager?.Animator;
                if (animator == null) continue;

                bool entityShaderBound = false;
                int count = Math.Min(attachable.Inventory.Count, configs.Length);
                for (int si = 0; si < count; si++)
                {
                    WearableSlotConfig cfg = configs[si];
                    if (!AttachableSlotHelper.IsCargoSlot(cfg)) continue;

                    ItemSlot slot = attachable.Inventory[si];
                    if (slot.Empty || slot.Itemstack == null) continue;

                    if (slot.Itemstack.Block is BlockCrate && !renderCrates) continue;
                    if (slot.Itemstack.Block is BlockBarrel && !renderBarrels) continue;

                    string? contentKey = TryGetVehicleSlotContentKey(slot.Itemstack);
                    if (contentKey == null) continue;

                    AttachmentPointAndPose? apap = animator.GetAttachmentPointPose(cfg.AttachmentPointCode);
                    if (apap == null) continue;

                    var cacheKey = new SlotRenderKey(entity.EntityId, si);
                    if (!cache.TryGetValue(cacheKey, out CachedSlotMesh? entry))
                    {
                        entry = new CachedSlotMesh();
                        cache[cacheKey] = entry;
                    }

                    entry.LastSeenTick = renderTick;

                    if (entry.ContentKey != contentKey)
                    {
                        entry.Mesh?.Dispose();
                        entry.Mesh = null;
                        entry.NeedsBlend = false;
                        entry.ContentKey = contentKey;

                        try
                        {
                            MeshData? mesh = TryBuildVehicleSlotContentsMesh(capi, slot.Itemstack, out bool needsBlend);
                            if (mesh != null)
                            {
                                entry.Mesh = capi.Render.UploadMultiTextureMesh(mesh);
                                entry.NeedsBlend = needsBlend;
                            }
                        }
                        catch (Exception ex)
                        {
                            capi.Logger.Warning(
                                "[CargoFix] Failed to tesselate stowed cargo contents for entity {0} slot {1}: {2}",
                                entity.EntityId,
                                si,
                                ex.Message);
                        }
                    }

                    if (entry.Mesh == null) continue;

                    if (!entityShaderBound)
                    {
                        prog?.Stop();
                        prog = rpi.PreparedStandardShader(
                            (int)Math.Floor(entity.Pos.X),
                            (int)Math.Floor(entity.Pos.InternalY + 0.5),
                            (int)Math.Floor(entity.Pos.Z));
                        if (prog == null) break;
                        prog.ViewMatrix = rpi.CameraMatrixOriginf;
                        prog.ProjectionMatrix = rpi.CurrentProjectionMatrix;
                        entityShaderBound = true;
                    }

                    if (AttachableSlotHelper.TryBuildSlotModelMatrix(entity, playerEntity, cfg.AttachmentPointCode, modelMat))
                    {
                        if (runtime.Election.EnableRotatableStowedCargo)
                        {
                            int rotDeg = StowedCargoRotationService.GetSlotRotationDeg(slot.Itemstack);
                            if (rotDeg != 0)
                            {
                                modelMat.Translate(0.5f, 0f, 0.5f);
                                modelMat.RotateY(rotDeg * GameMath.DEG2RAD);
                                modelMat.Translate(-0.5f, 0f, -0.5f);
                            }
                        }

                        prog!.ModelMatrix = modelMat.Values;
                        if (entry.NeedsBlend) rpi.GlToggleBlend(true);
                        rpi.RenderMultiTextureMesh(entry.Mesh, "tex");
                        if (entry.NeedsBlend) rpi.GlToggleBlend(false);
                    }
                }
            }
        }
        finally
        {
            prog?.Stop();
        }

        if (renderTick % 120 == 0 && cache.Count > 0)
        {
            PruneStaleEntries();
        }
    }

    private void PruneStaleEntries()
    {
        staleKeys.Clear();
        foreach (KeyValuePair<SlotRenderKey, CachedSlotMesh> kv in cache)
        {
            if (renderTick - kv.Value.LastSeenTick > 180)
            {
                staleKeys.Add(kv.Key);
            }
        }

        for (int i = 0; i < staleKeys.Count; i++)
        {
            SlotRenderKey key = staleKeys[i];
            if (cache.TryGetValue(key, out CachedSlotMesh? entry))
            {
                entry.Mesh?.Dispose();
                cache.Remove(key);
            }
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;

        capi.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);

        foreach (CachedSlotMesh entry in cache.Values)
        {
            entry.Mesh?.Dispose();
        }
        cache.Clear();
    }

    public static string? TryGetVehicleSlotContentKey(ItemStack? slotStack)
    {
        if (slotStack?.Block == null) return null;

        if (slotStack.Block is BlockBarrel)
        {
            byte[]? rawTree = StowedBarrelService.GetBarrelTreeBytes(slotStack);
            if (rawTree != null && rawTree.Length > 0)
            {
                TreeAttribute? tree = TryDeserializeTree(rawTree);
                if (tree == null || tree.GetBool("sealed")) return null;

                ITreeAttribute? slots = tree.GetTreeAttribute("inventory")?.GetTreeAttribute("slots");
                if (slots == null) return null;

                var sb = new StringBuilder("barrel:");
                sb.Append(slotStack.Block.Code).Append(':');
                AppendStackKey(sb, slots.GetItemstack("0"));
                sb.Append('|');
                AppendStackKey(sb, slots.GetItemstack("1"));
                return sb.ToString();
            }

            if (slotStack.Attributes?.GetBool("sealed") == true) return null;
            if (slotStack.Attributes?.HasAttribute("contents") == true)
            {
                return $"barrel-item:{slotStack.Block.Code}:{slotStack.Attributes.ToJsonToken()}";
            }

            return null;
        }

        if (slotStack.Block is BlockCrate)
        {
            string lidState = slotStack.Attributes?.GetString("lidState", "closed") ?? "closed";
            if (lidState == "closed") return null;

            ITreeAttribute? bpSlots = slotStack.Attributes?
                .GetTreeAttribute("backpack")?
                .GetTreeAttribute("slots");
            if (bpSlots == null) return null;

            ItemStack? first = ExtractFirstSlotPrefixedStack(null, bpSlots);
            if (first == null || first.StackSize <= 0) return null;

            string type = slotStack.Attributes?.GetString("type", string.Empty) ?? string.Empty;
            var sb = new StringBuilder("crate:");
            sb.Append(slotStack.Block.Code).Append('|')
              .Append(type).Append('|')
              .Append(lidState).Append('|');
            AppendStackKey(sb, first);
            return sb.ToString();
        }

        return null;
    }

    public static MeshData? TryBuildVehicleSlotContentsMesh(
        ICoreClientAPI capi,
        ItemStack? slotStack,
        out bool needsBlend)
    {
        needsBlend = false;
        if (slotStack?.Block == null) return null;

        if (slotStack.Block is BlockBarrel barrel)
        {
            ItemStack? solidStack = null;
            ItemStack? liquidStack = null;
            bool isSealed = false;

            byte[]? rawTree = StowedBarrelService.GetBarrelTreeBytes(slotStack);
            if (rawTree != null && rawTree.Length > 0)
            {
                TreeAttribute? tree = TryDeserializeTree(rawTree);
                ExtractBarrelContents(capi.World, tree, out solidStack, out liquidStack, out isSealed);
            }
            else
            {
                isSealed = slotStack.Attributes?.GetBool("sealed") == true;
                liquidStack = barrel.GetContent(slotStack);
                liquidStack?.ResolveBlockOrItem(capi.World);
                if (liquidStack == null)
                {
                    ItemStack[]? contents = barrel.GetContents(capi.World, slotStack);
                    if (contents != null)
                    {
                        if (contents.Length > 0 && contents[0] != null && contents[0].StackSize > 0)
                        {
                            solidStack = contents[0];
                            solidStack.ResolveBlockOrItem(capi.World);
                        }
                        if (contents.Length > 1 && contents[1] != null && contents[1].StackSize > 0)
                        {
                            liquidStack = contents[1];
                            liquidStack.ResolveBlockOrItem(capi.World);
                        }
                    }
                }
            }

            if (isSealed || (solidStack == null && liquidStack == null))
            {
                return null;
            }

            return BuildBarrelContentsOnlyMesh(capi, barrel, solidStack, liquidStack, out needsBlend);
        }

        if (slotStack.Block is BlockCrate crate)
        {
            string lidState = slotStack.Attributes?.GetString("lidState", "closed") ?? "closed";
            if (lidState == "closed") return null;

            ITreeAttribute? bpSlots = slotStack.Attributes?
                .GetTreeAttribute("backpack")?
                .GetTreeAttribute("slots");
            ItemStack? first = ExtractFirstSlotPrefixedStack(capi.World, bpSlots);
            if (first == null || first.StackSize <= 0) return null;

            string? type = slotStack.Attributes?.GetString("type", string.Empty);
            string resolvedType = string.IsNullOrEmpty(type)
                ? (crate.Props?.DefaultType ?? "wood-aged")
                : type!;
            CompositeShape? cshape = crate.Props?[resolvedType]?.Shape;
            Vec3f? rot = cshape != null
                ? new Vec3f(cshape.rotateX, cshape.rotateY, cshape.rotateZ)
                : new Vec3f();

            return BuildCrateContentsOnlyMesh(capi, first, rot);
        }

        return null;
    }

    private static MeshData? BuildBarrelContentsOnlyMesh(
        ICoreClientAPI capi,
        BlockBarrel barrel,
        ItemStack? contentStack,
        ItemStack? liquidContentStack,
        out bool needsBlend)
    {
        needsBlend = false;
        JsonObject? containerProps = liquidContentStack?.ItemAttributes?["waterTightContainerProps"];

        return TryBuildBarrelAttributeMesh(capi, barrel, contentStack, liquidContentStack)
            ?? TryBuildBarrelLiquidMesh(capi, barrel, contentStack, liquidContentStack, containerProps, out needsBlend)
            ?? TryBuildBarrelContentShapeMesh(capi, barrel, contentStack, barrel.contentsShape);
    }

    private static MeshData? TryBuildBarrelAttributeMesh(
        ICoreClientAPI capi,
        BlockBarrel barrel,
        ItemStack? contentStack,
        ItemStack? liquidContentStack)
    {
        if (liquidContentStack?.ItemAttributes?["inBarrelShape"].Exists == true && contentStack?.Collectible != null)
        {
            AssetLocation loc = AssetLocation
                .Create(liquidContentStack.ItemAttributes["inBarrelShape"].AsString(), contentStack.Collectible.Code.Domain)
                .WithPathPrefixOnce("shapes")
                .WithPathAppendixOnce(".json");
            return TryBuildBarrelContentShapeMesh(capi, barrel, contentStack, loc);
        }

        return null;
    }

    private static MeshData? TryBuildBarrelLiquidMesh(
        ICoreClientAPI capi,
        BlockBarrel barrel,
        ItemStack? contentStack,
        ItemStack? liquidContentStack,
        JsonObject? containerProps,
        out bool needsBlend)
    {
        needsBlend = false;
        bool isOpaque = containerProps?["isopaque"].AsBool(false) == true;
        bool isLiquid = containerProps?.Exists == true;

        if (liquidContentStack != null && (isLiquid || contentStack == null))
        {
            AssetLocation shapefilepath = barrel.contentsShape;
            if (isLiquid)
            {
                shapefilepath = isOpaque ? barrel.opaqueLiquidContentsShape : barrel.liquidContentsShape;
                needsBlend = !isOpaque;
            }

            return TryBuildBarrelContentShapeMesh(capi, barrel, liquidContentStack, shapefilepath);
        }

        return null;
    }

    private static MeshData? TryBuildBarrelContentShapeMesh(
        ICoreClientAPI capi,
        BlockBarrel barrel,
        ItemStack? stack,
        AssetLocation shapefilepath)
    {
        if (stack == null) return null;

        WaterTightContainableProps? props = BlockLiquidContainerBase.GetContainableProps(stack);
        ITexPositionSource? contentSource;
        float fillHeight;

        if (props != null)
        {
            if (props.Texture == null) return null;

            contentSource = new ContainerTextureSource(capi, stack, props.Texture);
            fillHeight = GameMath.Min(
                1f,
                stack.StackSize / props.ItemsPerLitre / Math.Max(50, props.MaxStackSize)) * 10f / 16f;
        }
        else
        {
            contentSource = BlockBarrel.getContentTexture(capi, stack, out fillHeight);
        }

        if (contentSource == null) return null;

        Shape? shape = Shape.TryGet(capi, shapefilepath);
        if (shape == null) return null;

        Vec3f rot = barrel.Shape != null
            ? new Vec3f(barrel.Shape.rotateX, barrel.Shape.rotateY, barrel.Shape.rotateZ)
            : new Vec3f();

        capi.Tesselator.TesselateShape(
            "barrelcontents",
            shape,
            out MeshData contentMesh,
            contentSource,
            rot,
            props?.GlowLevel ?? 0);

        contentMesh.Translate(0f, fillHeight, 0f);

        if (props?.ClimateColorMap != null)
        {
            int col = capi.World.ApplyColorMapOnRgba(
                props.ClimateColorMap,
                null,
                ColorUtil.WhiteArgb,
                196,
                128,
                false);
            byte[] rgba = ColorUtil.ToBGRABytes(col);
            for (int i = 0; i < contentMesh.Rgba.Length; i++)
            {
                contentMesh.Rgba[i] = (byte)((contentMesh.Rgba[i] * rgba[i % 4]) / 255);
            }
        }

        return contentMesh;
    }

    private static MeshData? BuildCrateContentsOnlyMesh(
        ICoreClientAPI capi,
        ItemStack contentStack,
        Vec3f? rotation)
    {
        ITexPositionSource? contentSource = BlockBarrel.getContentTexture(capi, contentStack, out float fillHeight);
        if (contentSource == null) return null;

        Shape? shape = Shape.TryGet(capi, new AssetLocation("game", "shapes/block/wood/crate/contents.json"));
        if (shape == null) return null;

        capi.Tesselator.TesselateShape(
            "cratecontents",
            shape,
            out MeshData contentMesh,
            contentSource,
            rotation);
        contentMesh.Translate(0f, fillHeight * 1.1f, 0f);
        return contentMesh;
    }

    private static TreeAttribute? TryDeserializeTree(byte[]? bytes)
    {
        if (bytes == null || bytes.Length == 0) return null;

        try
        {
            return TreeAttribute.CreateFromBytes(bytes);
        }
        catch
        {
            return null;
        }
    }

    private static void ExtractBarrelContents(
        IWorldAccessor world,
        TreeAttribute? tree,
        out ItemStack? solidStack,
        out ItemStack? liquidStack,
        out bool isSealed)
    {
        solidStack = null;
        liquidStack = null;
        isSealed = false;
        if (tree == null) return;

        isSealed = tree.GetBool("sealed");
        ITreeAttribute? slots = tree.GetTreeAttribute("inventory")?.GetTreeAttribute("slots");
        if (slots == null) return;

        solidStack = slots.GetItemstack("0");
        if (solidStack != null && solidStack.StackSize > 0)
        {
            solidStack.ResolveBlockOrItem(world);
        }
        else
        {
            solidStack = null;
        }

        liquidStack = slots.GetItemstack("1");
        if (liquidStack != null && liquidStack.StackSize > 0)
        {
            liquidStack.ResolveBlockOrItem(world);
        }
        else
        {
            liquidStack = null;
        }
    }

    private static ItemStack? ExtractFirstSlotPrefixedStack(IWorldAccessor? world, ITreeAttribute? bpSlots)
    {
        if (bpSlots == null) return null;
        int bestIdx = int.MaxValue;
        ItemStack? bestStack = null;

        foreach (KeyValuePair<string, IAttribute> kv in bpSlots)
        {
            if (!kv.Key.StartsWith("slot-", StringComparison.Ordinal)) continue;
            if (!int.TryParse(kv.Key.AsSpan(5), out int idx)) continue;
            if (idx >= bestIdx) continue;

            ItemStack? stack = bpSlots.GetItemstack(kv.Key);
            if (stack != null && stack.StackSize > 0)
            {
                bestIdx = idx;
                bestStack = stack;
            }
        }

        if (bestStack != null && world != null)
        {
            bestStack.ResolveBlockOrItem(world);
        }

        return bestStack;
    }

    private static void AppendStackKey(StringBuilder sb, ItemStack? stack)
    {
        if (stack == null || stack.StackSize <= 0)
        {
            sb.Append('-');
            return;
        }

        sb.Append(stack.Collectible?.Code?.ToString() ?? stack.Id.ToString())
          .Append('x')
          .Append(stack.StackSize);
    }
}
