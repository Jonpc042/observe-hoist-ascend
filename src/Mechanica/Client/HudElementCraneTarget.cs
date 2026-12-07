using Mechanica.Cargo;
using Mechanica.Core;
using Mechanica.Network;
using Mechanica.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace Mechanica.Client;

/// <summary>
/// Compact HUD status bar shown while seated on any crane (showing the targeted vehicle storage slot)
/// or while holding RMB to dolly-load/unload a Hand Cart.
/// </summary>
public sealed class HudElementCraneTarget : HudElement
{
    private GuiElementDynamicText? statusText;
    private long tickListenerId;
    private string lastText = string.Empty;
    private bool lastIsControlsHint;

    public static string? DollyProgressHudText { get; set; }

    public override bool Focusable => false;
    public override string? ToggleKeyCombinationCode => null;

    public HudElementCraneTarget(ICoreClientAPI capi) : base(capi)
    {
        Compose();
        tickListenerId = capi.Event.RegisterGameTickListener(OnClientTick, 100);
    }

    public override bool ShouldReceiveKeyboardEvents() => false;
    public override bool ShouldReceiveMouseEvents() => false;

    private void Compose()
    {
        ElementBounds textBounds = ElementBounds.Fixed(0, 0, 820, 32);
        ElementBounds dialogBounds = new ElementBounds
        {
            Alignment = EnumDialogArea.CenterBottom,
            BothSizing = ElementSizing.Fixed,
            fixedWidth = 820,
            fixedHeight = 32
        }.WithFixedAlignmentOffset(0, -138);

        CairoFont font = CairoFont.WhiteSmallText()
            .WithOrientation(EnumTextOrientation.Center)
            .WithStroke(new[] { 0.0, 0.0, 0.0, 0.85 }, 2.0);

        Composers["cranetargethud"] = capi.Gui
            .CreateCompo("Mechanica-cranetargethud", dialogBounds)
            .AddDynamicText(string.Empty, font, textBounds, "status")
            .Compose();

        statusText = Composers["cranetargethud"].GetDynamicText("status");
    }

    public static bool TryFindHoveredSlot(ICoreClientAPI capi, ICraneHost crane, out CarrierSlotTarget target)
    {
        target = default;
        if (capi.World == null || !crane.TryGetHookWorldPos(out double hx, out double hy, out double hz))
        {
            return false;
        }

        Vec3d probePos;
        bool? wantEmpty;
        string? requiredCat = null;

        if (!crane.State.HasAnyPayload)
        {
            probePos = new Vec3d(hx, hy - 0.5, hz);
            wantEmpty = false;
        }
        else if (crane.State.HasLatchedEntity)
        {
            probePos = new Vec3d(hx, CraneKinematics.ComputeLatchedCageBottomY(hy) + 0.5, hz);
            wantEmpty = true;
            requiredCat = "hoistcage";
        }
        else
        {
            probePos = new Vec3d(hx, CraneKinematics.ComputeCarriedPayloadCenterY(hy), hz);
            wantEmpty = true;
            requiredCat = CargoRegistry.GetCategoryCodeForPayload(capi.World, crane.State.Payload!);
        }

        long excludeEntityId = crane.HostId.Kind == CraneHostKind.EntitySlot ? crane.HostId.EntityId : 0;
        int excludeSlotIdx = crane.HostId.Kind == CraneHostKind.EntitySlot ? crane.HostId.SlotIndex : -1;

        return CarrierSlotService.FindNearestAttachableSlot(
            capi.World,
            probePos,
            0.95,
            1.45,
            wantEmpty,
            requiredCat,
            out target,
            excludeEntityId: excludeEntityId,
            excludeSlotIndex: excludeSlotIdx);
    }

    public static MeshRef CreateHighlightCubeMesh(ICoreClientAPI capi)
    {
        MeshData data = LineMeshUtil.GetCube(ColorUtil.WhiteArgb);
        data.Flags = new int[data.VerticesCount];
        for (int i = 0; i < data.Flags.Length; i++)
        {
            data.Flags[i] = 1 << 8;
        }
        return capi.Render.UploadMesh(data);
    }

    public static void RenderTargetSlotHighlight(
        ICoreClientAPI capi,
        ICraneHost crane,
        MeshRef? cubeMesh,
        Matrixf scratchMat)
    {
        if (cubeMesh == null || capi.HideGuis) return;
        if (CraneNetworkSystem.ResolveMountedCraneHost(capi.World?.Player?.Entity?.MountedOn) != crane) return;
        if (!TryFindHoveredSlot(capi, crane, out CarrierSlotTarget target)) return;

        var eplr = capi.World!.Player.Entity;
        if (CarrierSlotService.TryBuildSlotModelMatrix(target.Carrier, eplr, target.AttachmentPointCode, scratchMat))
        {
            var slotMat = scratchMat.Clone();
            scratchMat
                .Identity()
                .Set(capi.Render.CameraMatrixOrigin)
                .Mul(slotMat)
                .Translate(0.5f, 0.5f, 0.5f)
                .Scale(0.54f, 0.54f, 0.54f);
        }
        else
        {
            Vec3d center = target.WorldCenter;

            scratchMat
                .Identity()
                .Set(capi.Render.CameraMatrixOrigin)
                .Translate(center.X - eplr.CameraPos.X, center.Y - eplr.CameraPos.Y, center.Z - eplr.CameraPos.Z)
                .RotateY(target.Carrier.Pos.Yaw)
                .Scale(0.54f, 0.54f, 0.54f);
        }

        IShaderProgram prog = capi.Shader.GetProgram((int)EnumShaderProgram.Wireframe);
        prog.Use();
        capi.Render.LineWidth = 2.0f;
        capi.Render.GLEnableDepthTest();
        capi.Render.GLDepthMask(false);
        capi.Render.GlToggleBlend(true);

        prog.Uniform("origin", new Vec3f(0, 0, 0));
        prog.UniformMatrix("projectionMatrix", capi.Render.CurrentProjectionMatrix);
        prog.UniformMatrix("modelViewMatrix", scratchMat.Values);
        prog.Uniform("colorIn", new Vec4f(0.95f, 0.88f, 0.38f, 0.9f));

        capi.Render.RenderMesh(cubeMesh);
        prog.Stop();

        capi.Render.LineWidth = 1.6f;
        capi.Render.GLDepthMask(true);
    }

    private void OnClientTick(float dt)
    {
        string text = string.Empty;
        bool isControlsHint = false;

        ICraneHost? crane = CraneNetworkSystem.ResolveMountedCraneHost(capi.World?.Player?.Entity?.MountedOn);
        if (crane != null && TryFindHoveredSlot(capi, crane, out CarrierSlotTarget target))
        {
            text = CarrierSlotService.DescribeSlotTarget(capi.World!, target);
        }
        else if (!string.IsNullOrEmpty(DollyProgressHudText))
        {
            text = DollyProgressHudText!;
        }
        else if (crane != null)
        {
            text = Lang.Get(ModConstants.ModId + ":crane-hud-controls");
            isControlsHint = true;
        }

        if (string.IsNullOrEmpty(text))
        {
            if (IsOpened())
            {
                TryClose();
                lastText = string.Empty;
                lastIsControlsHint = false;
            }
            return;
        }

        if (!IsOpened())
        {
            TryOpen();
        }

        if (statusText != null && (text != lastText || isControlsHint != lastIsControlsHint))
        {
            lastText = text;
            lastIsControlsHint = isControlsHint;
            statusText.Font.Color = isControlsHint
                ? new[] { 0.88, 0.90, 0.94, 0.92 }
                : new[] { 0.95, 0.92, 0.65, 1.0 };
            statusText.SetNewText(text);
        }
    }

    public override void Dispose()
    {
        if (tickListenerId != 0)
        {
            capi.Event.UnregisterGameTickListener(tickListenerId);
            tickListenerId = 0;
        }

        base.Dispose();
    }
}
