using System;
using GalacticStoryCore.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace GalacticStoryCore.Client;

/// <summary>
/// Displays an extended 50-meter block/entity info tooltip at the top of the screen while
/// peering through the Brass Spyglass, matching vanilla HudElementBlockAndEntityInfo formatting.
/// Only active when targeting beyond normal vanilla reach so close-range HUDs are never duplicated.
/// </summary>
public sealed class HudElementSpyglassInfo : HudElement
{
    private long tickListenerId;
    private long lastComposeMs;
    private string currentTitle = string.Empty;
    private string currentDetail = string.Empty;
    private GuiComposer? composer;

    public override bool Focusable => false;
    public override string? ToggleKeyCombinationCode => null;
    public override double DrawOrder => 0.9;

    public HudElementSpyglassInfo(ICoreClientAPI capi) : base(capi)
    {
        tickListenerId = capi.Event.RegisterGameTickListener(OnClientTick, 50);
        capi.Event.LeaveWorld += CloseAndReset;
    }

    public override bool ShouldReceiveKeyboardEvents() => false;
    public override bool ShouldReceiveMouseEvents() => false;

    public override void OnRenderGUI(float deltaTime)
    {
        // Draw above the spyglass circular bezel vignette (rendered at z = 50 in Ortho).
        capi.Render.GlPushMatrix();
        capi.Render.GlTranslate(0, 0, 200);
        base.OnRenderGUI(deltaTime);
        capi.Render.GlPopMatrix();
    }

    private void OnClientTick(float dt)
    {
        if (SpyglassZoomController.Instance?.IsZoomOverlayActive != true
            || capi.IsGamePaused
            || capi.HideGuis
            || !capi.Settings.Bool.Get("showBlockInfoHud", true)
            || capi.World?.Player?.Entity is not EntityPlayer playerEntity)
        {
            CloseAndReset();
            return;
        }

        // Let vanilla HudElementBlockAndEntityInfo handle targets already within normal picking range.
        if (capi.World.Player.CurrentEntitySelection != null || capi.World.Player.CurrentBlockSelection != null)
        {
            CloseAndReset();
            return;
        }

        Vec3d eyePos = playerEntity.Pos.XYZ.Add(playerEntity.LocalEyePos);
        bool renderMeta = capi.Settings.Bool.Get("renderMetaBlocks", false);

        BlockFilter bfilter = (pos, block) =>
            block == null
            || renderMeta
            || block.RenderPass != EnumChunkRenderPass.Meta
            || block.GetInterface<IMetaBlock>(capi.World, pos)?.IsSelectable(pos) == true;

        EntityFilter efilter = entity =>
            entity.IsInteractable && entity.EntityId != playerEntity.EntityId;

        BlockSelection? blockSel = null;
        EntitySelection? entitySel = null;
        capi.World.RayTraceForSelection(
            eyePos,
            playerEntity.Pos.Pitch,
            playerEntity.Pos.Yaw,
            SpyglassMath.SpyglassInfoRangeBlocks,
            ref blockSel,
            ref entitySel,
            bfilter,
            efilter);

        string title = string.Empty;
        string detail = string.Empty;

        if (entitySel?.Entity != null)
        {
            title = entitySel.Entity.GetName() ?? ("Unknown Entity code " + entitySel.Entity.Code);
            detail = entitySel.Entity.GetInfoText() ?? string.Empty;
        }
        else if (blockSel?.Position != null)
        {
            BlockPos targetPos = blockSel.DidOffset
                ? blockSel.Position.AddCopy(blockSel.Face.Opposite)
                : blockSel.Position.Copy();
            Block block = capi.World.BlockAccessor.GetBlock(targetPos);
            if (block == null || block.BlockId == 0)
            {
                CloseAndReset();
                return;
            }

            if (block.Code == null)
            {
                title = $"Unknown block ID {block.BlockId}";
                detail = string.Empty;
            }
            else
            {
                title = block.GetPlacedBlockName(capi.World, targetPos) ?? "Unknown";
                detail = block.GetPlacedBlockInfo(capi.World, targetPos, capi.World.Player) ?? string.Empty;
            }
        }
        else
        {
            CloseAndReset();
            return;
        }

        long elapsedMs = capi.World.ElapsedMilliseconds;
        bool textChanged = !string.Equals(title, currentTitle, StringComparison.Ordinal)
            || !string.Equals(detail, currentDetail, StringComparison.Ordinal);

        if (textChanged || (!IsOpened() && elapsedMs - lastComposeMs >= 0))
        {
            ComposeInfoHud(title, detail);
            lastComposeMs = elapsedMs;
        }

        if (!IsOpened())
        {
            TryOpen();
        }
    }

    private void ComposeInfoHud(string title, string detail)
    {
        currentTitle = title;
        currentDetail = detail;

        ElementBounds textBounds = ElementBounds.Fixed(EnumDialogArea.None, 0, 0, 500, 24);
        ElementBounds detailBounds = textBounds.BelowCopy(0, 10);
        detailBounds.Alignment = EnumDialogArea.None;

        ElementBounds overlayBounds = new ElementBounds
        {
            BothSizing = ElementSizing.FitToChildren
        }.WithFixedPadding(5, 5);

        ElementBounds dialogBounds = ElementStdBounds.AutosizedMainDialog
            .WithAlignment(EnumDialogArea.CenterTop)
            .WithFixedAlignmentOffset(0, GuiStyle.DialogToScreenPadding);

        composer?.Dispose();
        composer = capi.Gui.CreateCompo("galacticstorycore-spyglassinfohud", dialogBounds);
        Composers["spyglassinfohud"] = composer;

        composer
            .AddGameOverlay(overlayBounds)
            .BeginChildElements(overlayBounds)
                .AddStaticTextAutoBoxSize(title, CairoFont.WhiteSmallishText(), EnumTextOrientation.Left, textBounds)
                .AddRichtext(detail, CairoFont.WhiteDetailText(), detailBounds, "rt")
            .EndChildElements();

        GuiElementRichtext rt = composer.GetRichtext("rt");
        if (detail.Length == 0)
        {
            detailBounds.fixedY = 0;
            detailBounds.fixedHeight = 0;
        }

        rt.BeforeCalcBounds();
        detailBounds.fixedWidth = Math.Min(500, rt.MaxLineWidth / RuntimeEnv.GUIScale + 1);
        composer.Compose(true);
    }

    private void CloseAndReset()
    {
        if (IsOpened())
        {
            TryClose();
        }

        currentTitle = string.Empty;
        currentDetail = string.Empty;
    }

    public override void Dispose()
    {
        if (tickListenerId != 0)
        {
            capi.Event.UnregisterGameTickListener(tickListenerId);
            tickListenerId = 0;
        }

        capi.Event.LeaveWorld -= CloseAndReset;
        ClearComposers();
        composer = null;
        base.Dispose();
    }
}
