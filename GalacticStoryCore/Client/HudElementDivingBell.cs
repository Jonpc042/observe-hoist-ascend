using System;
using GalacticStoryCore.Core;
using GalacticStoryCore.Entities;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace GalacticStoryCore.Client;

/// <summary>
/// Minimal HUD status bar displayed only while the player is riding inside a Tier 1 Diving Bell.
/// Shows seal state or remaining breathable air time, shifting color at 30% and 10%.
/// </summary>
public sealed class HudElementDivingBell : HudElement
{
    private GuiElementDynamicText? statusText;
    private long tickListenerId;
    private string lastText = string.Empty;

    public override bool Focusable => false;
    public override string? ToggleKeyCombinationCode => null;

    public HudElementDivingBell(ICoreClientAPI capi) : base(capi)
    {
        Compose();
        tickListenerId = capi.Event.RegisterGameTickListener(OnClientTick, 200);
    }

    public override bool ShouldReceiveKeyboardEvents() => false;
    public override bool ShouldReceiveMouseEvents() => false;

    private void Compose()
    {
        ElementBounds textBounds = ElementBounds.Fixed(0, 0, 440, 28);
        ElementBounds dialogBounds = new ElementBounds
        {
            Alignment = EnumDialogArea.CenterBottom,
            BothSizing = ElementSizing.Fixed,
            fixedWidth = 440,
            fixedHeight = 28
        }.WithFixedAlignmentOffset(0, -108);

        CairoFont font = CairoFont.WhiteSmallText()
            .WithOrientation(EnumTextOrientation.Center)
            .WithStroke(new[] { 0.0, 0.0, 0.0, 0.85 }, 2.0);

        Composers["divingbellhud"] = capi.Gui
            .CreateCompo("galacticstorycore-divingbellhud", dialogBounds)
            .AddDynamicText(string.Empty, font, textBounds, "status")
            .Compose();

        statusText = Composers["divingbellhud"].GetDynamicText("status");
    }

    private void OnClientTick(float dt)
    {
        if (capi.World?.Player?.Entity?.MountedOn is not EntityHoistCage cage || !cage.IsDivingBell)
        {
            if (IsOpened())
            {
                TryClose();
                lastText = string.Empty;
            }
            return;
        }

        if (!IsOpened())
        {
            TryOpen();
        }

        cage.AirState.FromTreeAttributes(cage.WatchedAttributes);
        string text;
        double[] color;

        if (!cage.AirState.IsSealed)
        {
            int sealPct = (int)MathF.Round(cage.AirState.SealProgress * 100f);
            text = Lang.Get(ModConstants.ModId + ":divingbell-hud-unsealed", sealPct);
            color = new[] { 1.0, 0.55, 0.35, 1.0 };
        }
        else
        {
            int airPct = (int)MathF.Round(cage.AirState.AirRatio * 100f);
            int totalSec = (int)MathF.Ceiling(cage.AirState.AirSeconds);
            text = Lang.Get(ModConstants.ModId + ":divingbell-hud-air", airPct, totalSec / 60, totalSec % 60);

            if (cage.AirState.AirRatio <= CraneConfig.DivingBellWarnCriticalRatio)
            {
                color = new[] { 1.0, 0.25, 0.25, 1.0 };
            }
            else if (cage.AirState.AirRatio <= CraneConfig.DivingBellWarnLowRatio)
            {
                color = new[] { 1.0, 0.78, 0.25, 1.0 };
            }
            else
            {
                color = new[] { 0.72, 0.94, 1.0, 1.0 };
            }
        }

        if (statusText != null && text != lastText)
        {
            lastText = text;
            statusText.Font.Color = color;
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
