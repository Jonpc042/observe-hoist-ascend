using System;
using GalacticStoryCore.Core;
using GalacticStoryCore.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace GalacticStoryCore.Client;

/// <summary>
/// Manages smooth 4.5x optical zoom, dampened mouse sensitivity, and circular brass-bezel overlay
/// while peering through a held Brass Spyglass. Always restores exact user FoV/sensitivity settings.
/// </summary>
public sealed class SpyglassZoomController : IRenderer, IDisposable
{
    public static SpyglassZoomController? Instance { get; private set; }

    private readonly ICoreClientAPI capi;
    private LoadedTexture? vignetteTexture;
    private LoadedTexture? darkBarTexture;
    private bool isAiming;
    private float zoomAlpha;

    private int? savedBaseFov;
    private int? savedBaseSensitivity;
    private int lastAppliedFov = -1;
    private int lastAppliedSens = -1;
    private bool disposed;

    public double RenderOrder => 0.95;
    public int RenderRange => 10;
    public bool IsAiming => isAiming;
    public bool IsZoomOverlayActive => !disposed && isAiming && zoomAlpha > 0.08f;

    public SpyglassZoomController(ICoreClientAPI capi)
    {
        this.capi = capi;
        Instance = this;

        capi.Event.RegisterRenderer(this, EnumRenderStage.Ortho, "galacticstorycore-spyglass");
        capi.Event.LeaveWorld += RestoreSettings;
    }

    public void SetAiming(bool aiming)
    {
        isAiming = aiming;
    }

    public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
    {
        if (disposed || stage != EnumRenderStage.Ortho) return;

        bool validAim = isAiming
            && !capi.IsGamePaused
            && (capi.Input.MouseButton.Right || capi.Input.InWorldMouseButton.Right)
            && capi.World?.Player?.InventoryManager?.ActiveHotbarSlot?.Itemstack?.Collectible is ItemBrassSpyglass;

        if (!validAim)
        {
            isAiming = false;
        }

        zoomAlpha = SpyglassMath.StepZoomAlpha(zoomAlpha, validAim, deltaTime);

        if (zoomAlpha <= 0.001f)
        {
            if (savedBaseFov.HasValue)
            {
                RestoreSettings();
                capi.Gui.PlaySound(new AssetLocation("sounds/effect/latch"), false, 0.35f);
            }
            return;
        }

        if (!savedBaseFov.HasValue)
        {
            savedBaseFov = capi.Settings.Int.Get("fieldOfView", 70);
            savedBaseSensitivity = capi.Settings.Int.Get("mouseSensivity", 50);
            lastAppliedFov = savedBaseFov.Value;
            lastAppliedSens = savedBaseSensitivity.Value;
            capi.Gui.PlaySound(new AssetLocation("sounds/effect/latch"), false, 0.45f);
        }

        int desiredFov = SpyglassMath.ComputeInterpolatedFov(savedBaseFov.Value, zoomAlpha);
        int desiredSens = SpyglassMath.ComputeZoomedSensitivity(savedBaseSensitivity ?? 50, zoomAlpha);

        if (desiredFov != lastAppliedFov)
        {
            capi.Settings.Int.Set("fieldOfView", desiredFov, true);
            lastAppliedFov = desiredFov;
        }

        if (desiredSens != lastAppliedSens)
        {
            capi.Settings.Int.Set("mouseSensivity", desiredSens, true);
            lastAppliedSens = desiredSens;
        }

        if (zoomAlpha > 0.08f && !capi.HideGuis)
        {
            DrawVignette();
        }
    }

    private void DrawVignette()
    {
        EnsureVignetteTexture();
        if (vignetteTexture == null || vignetteTexture.TextureId == 0) return;

        float w = capi.Render.FrameWidth;
        float h = capi.Render.FrameHeight;
        if (w <= 0 || h <= 0) return;

        // Draw centered square aperture matching viewport height so the lens circle stays crisp on any aspect ratio.
        float squareSize = Math.Min(w, h);
        float offsetX = (w - squareSize) * 0.5f;
        float offsetY = (h - squareSize) * 0.5f;

        if (offsetX > 0.5f && darkBarTexture != null && darkBarTexture.TextureId != 0)
        {
            capi.Render.Render2DTexture(darkBarTexture.TextureId, 0f, 0f, offsetX + 1f, h, 49f);
            capi.Render.Render2DTexture(darkBarTexture.TextureId, w - offsetX - 1f, 0f, offsetX + 1f, h, 49f);
        }

        if (offsetY > 0.5f && darkBarTexture != null && darkBarTexture.TextureId != 0)
        {
            capi.Render.Render2DTexture(darkBarTexture.TextureId, 0f, 0f, w, offsetY + 1f, 49f);
            capi.Render.Render2DTexture(darkBarTexture.TextureId, 0f, h - offsetY - 1f, w, offsetY + 1f, 49f);
        }

        capi.Render.Render2DTexture(vignetteTexture.TextureId, offsetX, offsetY, squareSize, squareSize, 50f);
    }

    private void EnsureVignetteTexture()
    {
        if (vignetteTexture != null) return;

        const int size = 1024;
        int[] pixels = new int[size * size];
        float half = size * 0.5f;
        float outerRadius = size * 0.46f;
        float bezelInner = size * 0.435f;
        float innerShadow = size * 0.412f;
        float edgeHazeStart = size * 0.278f;

        int darkMask = ColorUtil.ToRgba(248, 8, 7, 10);
        int brassRim = ColorUtil.ToRgba(255, 138, 104, 46);
        int brassHighlight = ColorUtil.ToRgba(255, 182, 145, 70);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - half;
                float dy = y + 0.5f - half;
                float dist = MathF.Sqrt(dx * dx + dy * dy);

                int idx = y * size + x;
                if (dist >= outerRadius)
                {
                    pixels[idx] = darkMask;
                }
                else if (dist >= bezelInner)
                {
                    float rimT = (dist - bezelInner) / (outerRadius - bezelInner);
                    pixels[idx] = rimT is > 0.3f and < 0.72f ? brassHighlight : brassRim;
                }
                else if (dist >= innerShadow)
                {
                    float alphaRatio = (dist - innerShadow) / (bezelInner - innerShadow);
                    int shadowAlpha = (int)Math.Clamp(44f + alphaRatio * 150f, 0f, 194f);
                    pixels[idx] = ColorUtil.ToRgba(116, 224, 220, 208);
                    BlendOver(ref pixels[idx], shadowAlpha, 18, 16, 14);
                }
                else if (dist > edgeHazeStart)
                {
                    // Gradual frosted distortion expanding 2x further inward from the outer rim
                    float t = (dist - edgeHazeStart) / (innerShadow - edgeHazeStart);
                    float intensity = SpyglassMath.ComputeEdgeHazeIntensity(t);
                    int hash = (x * 73856093) ^ (y * 19349663);
                    float grain = ((hash & 0xFF) / 255f - 0.5f) * 14f * intensity;
                    int a = (int)Math.Clamp(intensity * 116f + grain, 0f, 128f);
                    pixels[idx] = ColorUtil.ToRgba(a, 224, 220, 208);
                }
                else
                {
                    pixels[idx] = 0;
                }
            }
        }

        // Primitive hand-ground quartz lens imperfections kept well outside the center sightline
        ApplyHairlineCrack(pixels, size, half, bezelInner);
        ApplyAirBubble(pixels, size, half);

        var vigTex = new LoadedTexture(capi)
        {
            Width = size,
            Height = size
        };
        capi.Render.LoadOrUpdateTextureFromRgba(pixels, true, 0, ref vigTex);
        vignetteTexture = vigTex;

        var barTex = new LoadedTexture(capi)
        {
            Width = 1,
            Height = 1
        };
        capi.Render.LoadOrUpdateTextureFromRgba(new[] { darkMask }, false, 0, ref barTex);
        darkBarTexture = barTex;
    }

    private static void ApplyHairlineCrack(int[] pixels, int size, float half, float bezelInner)
    {
        // Delicate branching hairline fracture entering from upper-left bezel edge
        (float x0, float y0, float x1, float y1)[] segments =
        {
            (half - size * 0.312f, half - size * 0.298f, half - size * 0.285f, half - size * 0.262f),
            (half - size * 0.285f, half - size * 0.262f, half - size * 0.264f, half - size * 0.244f),
            (half - size * 0.264f, half - size * 0.244f, half - size * 0.238f, half - size * 0.236f),
            // Short secondary branch
            (half - size * 0.285f, half - size * 0.262f, half - size * 0.295f, half - size * 0.233f)
        };

        for (int s = 0; s < segments.Length; s++)
        {
            var seg = segments[s];
            int minX = Math.Max(0, (int)MathF.Floor(Math.Min(seg.x0, seg.x1)) - 3);
            int maxX = Math.Min(size - 1, (int)MathF.Ceiling(Math.Max(seg.x0, seg.x1)) + 3);
            int minY = Math.Max(0, (int)MathF.Floor(Math.Min(seg.y0, seg.y1)) - 3);
            int maxY = Math.Min(size - 1, (int)MathF.Ceiling(Math.Max(seg.y0, seg.y1)) + 3);

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float dxCenter = x + 0.5f - half;
                    float dyCenter = y + 0.5f - half;
                    if (dxCenter * dxCenter + dyCenter * dyCenter >= bezelInner * bezelInner) continue;

                    float d = DistanceToSegment(x + 0.5f, y + 0.5f, seg.x0, seg.y0, seg.x1, seg.y1, out float segT);
                    float taper = 1f - 0.35f * segT;
                    if (d < 1.35f)
                    {
                        float strength = (1f - d / 1.35f) * taper;
                        int a = (int)(78f * strength);
                        BlendOver(ref pixels[y * size + x], a, 28, 26, 24);
                    }

                    // Adjacent 1px light catch simulates quartz internal refraction glint
                    float dGlint = DistanceToSegment(x + 0.5f - 1.3f, y + 0.5f - 1.3f, seg.x0, seg.y0, seg.x1, seg.y1, out _);
                    if (dGlint < 1.15f && d >= 0.75f)
                    {
                        float gStrength = (1f - dGlint / 1.15f) * taper;
                        int a = (int)(92f * gStrength);
                        BlendOver(ref pixels[y * size + x], a, 238, 235, 222);
                    }
                }
            }
        }
    }

    private static void ApplyAirBubble(int[] pixels, int size, float half)
    {
        // Tiny off-center trapped air bubble in lower-right quadrant
        float cx = half + size * 0.205f;
        float cy = half + size * 0.185f;
        float rOuter = size * 0.0085f; // ~8.7px on 1024x1024

        int minX = Math.Max(0, (int)MathF.Floor(cx - rOuter - 2f));
        int maxX = Math.Min(size - 1, (int)MathF.Ceiling(cx + rOuter + 2f));
        int minY = Math.Max(0, (int)MathF.Floor(cy - rOuter - 2f));
        int maxY = Math.Min(size - 1, (int)MathF.Ceiling(cy + rOuter + 2f));

        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                float dx = x + 0.5f - cx;
                float dy = y + 0.5f - cy;
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist > rOuter + 1.2f) continue;

                float normR = dist / rOuter;
                if (normR < 0.72f)
                {
                    // Faint milky distortion inside bubble
                    int a = (int)(26f * (0.4f + 0.6f * normR));
                    BlendOver(ref pixels[y * size + x], a, 228, 226, 214);
                }
                else
                {
                    // Refractive ring edge: warm bright upper-left crescent, dim lower-right edge
                    float ring = Math.Clamp(1f - MathF.Abs(normR - 0.88f) / 0.28f, 0f, 1f);
                    float directional = (-dx - dy) / Math.Max(0.001f, dist * 1.414f);
                    if (directional > 0.1f)
                    {
                        int a = (int)(105f * ring * directional);
                        BlendOver(ref pixels[y * size + x], a, 245, 242, 228);
                    }
                    else
                    {
                        int a = (int)(74f * ring);
                        BlendOver(ref pixels[y * size + x], a, 32, 30, 28);
                    }
                }
            }
        }
    }

    private static float DistanceToSegment(float px, float py, float x0, float y0, float x1, float y1, out float t)
    {
        float vx = x1 - x0;
        float vy = y1 - y0;
        float lenSq = vx * vx + vy * vy;
        t = lenSq > 1e-5f ? Math.Clamp(((px - x0) * vx + (py - y0) * vy) / lenSq, 0f, 1f) : 0f;
        float projX = x0 + vx * t;
        float projY = y0 + vy * t;
        float dx = px - projX;
        float dy = py - projY;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private static void BlendOver(ref int dstRgba, int srcA, int srcR, int srcG, int srcB)
    {
        if (srcA <= 0) return;
        int dstA = (dstRgba >> 24) & 0xFF;
        int dstB = (dstRgba >> 16) & 0xFF;
        int dstG = (dstRgba >> 8) & 0xFF;
        int dstR = dstRgba & 0xFF;

        float sa = Math.Clamp(srcA / 255f, 0f, 1f);
        float da = dstA / 255f;
        float outA = sa + da * (1f - sa);
        if (outA <= 1e-5f)
        {
            dstRgba = 0;
            return;
        }

        int outR = (int)Math.Clamp((srcR * sa + dstR * da * (1f - sa)) / outA, 0f, 255f);
        int outG = (int)Math.Clamp((srcG * sa + dstG * da * (1f - sa)) / outA, 0f, 255f);
        int outB = (int)Math.Clamp((srcB * sa + dstB * da * (1f - sa)) / outA, 0f, 255f);
        int outAlphaByte = (int)Math.Clamp(outA * 255f, 0f, 255f);

        dstRgba = ColorUtil.ToRgba(outAlphaByte, outR, outG, outB);
    }

    public void RestoreSettings()
    {
        if (savedBaseFov.HasValue)
        {
            capi.Settings.Int.Set("fieldOfView", savedBaseFov.Value, true);
            savedBaseFov = null;
        }

        if (savedBaseSensitivity.HasValue)
        {
            capi.Settings.Int.Set("mouseSensivity", savedBaseSensitivity.Value, true);
            savedBaseSensitivity = null;
        }

        lastAppliedFov = -1;
        lastAppliedSens = -1;
        zoomAlpha = 0f;
        isAiming = false;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;

        RestoreSettings();
        capi.Event.UnregisterRenderer(this, EnumRenderStage.Ortho);
        capi.Event.LeaveWorld -= RestoreSettings;
        vignetteTexture?.Dispose();
        vignetteTexture = null;
        darkBarTexture?.Dispose();
        darkBarTexture = null;

        if (ReferenceEquals(Instance, this))
        {
            Instance = null;
        }
    }
}
