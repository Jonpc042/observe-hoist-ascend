using System;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

/// <summary>
/// Vanilla-matching barrel GUI for barrels stowed inside any Carrier's Cargo Slots.
/// </summary>
internal sealed class GuiDialogStowedBarrel : GuiDialogGeneric
{
    private readonly CargoFixRuntime runtime;
    private readonly Entity entity;
    private readonly int slotIndex;
    private readonly StowedBarrelService.StowedBarrelSession session;
    private EnumPosFlag screenPos;
    private ElementBounds? inputSlotBounds;
    private long checkDistListenerId;
    private bool registeredWearablesListener;
    private bool ignoringSlotReload;

    public long EntityId => entity.EntityId;
    public int SlotIndex => slotIndex;

    public override double DrawOrder => 0.2;
    public override bool UnregisterOnClose => true;

    public GuiDialogStowedBarrel(
        ICoreClientAPI capi,
        CargoFixRuntime runtime,
        Entity entity,
        int slotIndex,
        ItemStack initialStack)
        : base(Lang.Get("Barrel"), capi)
    {
        this.runtime = runtime;
        this.entity = entity;
        this.slotIndex = slotIndex;
        session = StowedBarrelService.CreateAndLoadSession(capi, entity.EntityId, slotIndex, initialStack, capi.World?.Player);
    }

    private void SetupDialog()
    {
        ElementBounds barrelBoundsLeft = ElementBounds.Fixed(0, 30, 150, 200);
        ElementBounds barrelBoundsRight = ElementBounds.Fixed(170, 30, 150, 200);

        inputSlotBounds = ElementStdBounds.SlotGrid(EnumDialogArea.None, 0, 30, 1, 1);
        inputSlotBounds.fixedHeight += 10;

        ElementBounds fullnessMeterBounds = ElementBounds.Fixed(100, 30, 40, 200);
        ElementBounds bgBounds = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
        bgBounds.BothSizing = ElementSizing.FitToChildren;
        bgBounds.WithChildren(barrelBoundsLeft, barrelBoundsRight);

        ElementBounds dialogBounds = ElementStdBounds.AutosizedMainDialog
            .WithFixedAlignmentOffset(IsRight(screenPos) ? -GuiStyle.DialogToScreenPadding : GuiStyle.DialogToScreenPadding, 0)
            .WithAlignment(IsRight(screenPos) ? EnumDialogArea.RightMiddle : EnumDialogArea.LeftMiddle);

        SingleComposer = capi.Gui
            .CreateCompo($"oha-cargofix-stowedbarrel-{entity.EntityId}-{slotIndex}", dialogBounds)
            .AddShadedDialogBG(bgBounds)
            .AddDialogTitleBar(DialogTitle, OnTitleBarClose)
            .BeginChildElements(bgBounds)
                .AddItemSlotGrid(session.Inventory, SendInvPacket, 1, new[] { 0 }, inputSlotBounds, "inputSlot")
                .AddSmallButton(Lang.Get("barrel-seal"), OnSealClick, ElementBounds.Fixed(0, 100, 80, 25), EnumButtonStyle.Normal)
                .AddInset(fullnessMeterBounds.ForkBoundingParent(2, 2, 2, 2), 2)
                .AddDynamicCustomDraw(fullnessMeterBounds, FullnessMeterDraw, "liquidBar")
                .AddDynamicText(GetContentsText(), CairoFont.WhiteDetailText(), barrelBoundsRight, "contentText")
            .EndChildElements()
            .Compose();
    }

    private string GetContentsText()
    {
        string contents = Lang.Get("Contents:");
        InventoryGeneric inv = session.Inventory;

        if (inv[0].Empty && inv[1].Empty)
        {
            contents += "\n" + Lang.Get("nobarrelcontents");
            return contents;
        }

        if (!inv[1].Empty && inv[1].Itemstack != null)
        {
            ItemStack stack = inv[1].Itemstack;
            WaterTightContainableProps? props = BlockLiquidContainerBase.GetContainableProps(stack);
            if (props != null)
            {
                string incontainername = Lang.Get(stack.Collectible.Code.Domain + ":incontainer-" + stack.Class.ToString().ToLowerInvariant() + "-" + stack.Collectible.Code.Path);
                contents += "\n" + Lang.Get(props.MaxStackSize > 0 ? "barrelcontents-items" : "barrelcontents-liquid", stack.StackSize / props.ItemsPerLitre, incontainername);
            }
            else
            {
                contents += "\n" + Lang.Get("barrelcontents-items", stack.StackSize, stack.GetName());
            }
        }

        if (!inv[0].Empty && inv[0].Itemstack != null)
        {
            ItemStack stack = inv[0].Itemstack;
            contents += "\n" + Lang.Get("barrelcontents-items", stack.StackSize, stack.GetName());
        }

        if (session.CurrentRecipe != null && session.CurrentRecipe.Output?.ResolvedItemstack != null)
        {
            ItemStack outStack = session.CurrentRecipe.Output.ResolvedItemstack;
            WaterTightContainableProps? props = BlockLiquidContainerBase.GetContainableProps(outStack);
            string timeText = session.CurrentRecipe.SealHours > 24
                ? Lang.Get("{0} days", Math.Round(session.CurrentRecipe.SealHours / capi.World.Calendar.HoursPerDay, 1))
                : Lang.Get("{0} hours", session.CurrentRecipe.SealHours);

            if (props != null)
            {
                string incontainername = Lang.Get(outStack.Collectible.Code.Domain + ":incontainer-" + outStack.Class.ToString().ToLowerInvariant() + "-" + outStack.Collectible.Code.Path);
                float litres = session.CurrentOutSize / props.ItemsPerLitre;
                contents += "\n\n" + Lang.Get("Will turn into {0} litres of {1} after {2} of sealing.", litres, incontainername, timeText);
            }
            else
            {
                contents += "\n\n" + Lang.Get("Will turn into {0}x {1} after {2} of sealing.", session.CurrentOutSize, outStack.GetName(), timeText);
            }
        }

        return contents;
    }

    public void UpdateContents()
    {
        if (SingleComposer == null) return;
        SingleComposer.GetCustomDraw("liquidBar")?.Redraw();
        SingleComposer.GetDynamicText("contentText")?.SetNewText(GetContentsText());
    }

    private void FullnessMeterDraw(Context ctx, ImageSurface surface, ElementBounds currentBounds)
    {
        ItemSlot liquidSlot = session.Inventory[1];
        if (liquidSlot.Empty || liquidSlot.Itemstack == null) return;

        float itemsPerLitre = 1f;
        int capacity = session.CapacityLitres;

        WaterTightContainableProps? props = BlockLiquidContainerBase.GetContainableProps(liquidSlot.Itemstack);
        if (props != null)
        {
            itemsPerLitre = props.ItemsPerLitre;
            capacity = Math.Max(capacity, props.MaxStackSize);
        }

        float fullnessRelative = Math.Clamp(liquidSlot.StackSize / itemsPerLitre / Math.Max(1, capacity), 0f, 1f);
        double offY = (1.0 - fullnessRelative) * currentBounds.InnerHeight;
        ctx.Rectangle(0, offY, currentBounds.InnerWidth, currentBounds.InnerHeight - offY);

        CompositeTexture? tex = props?.Texture
            ?? liquidSlot.Itemstack.Collectible.Attributes?["inContainerTexture"].AsObject<CompositeTexture>(null, liquidSlot.Itemstack.Collectible.Code.Domain);
        if (tex?.Base != null)
        {
            ctx.Save();
            Matrix m = ctx.Matrix;
            m.Scale(GuiElement.scaled(3), GuiElement.scaled(3));
            ctx.Matrix = m;

            AssetLocation loc = tex.Base.Clone().WithPathAppendixOnce(".png");
            GuiElement.fillWithPattern(capi, ctx, loc, true, false, tex.Alpha);
            ctx.Restore();
        }
    }

    private int BasePacketOffset => StowedBarrelService.PacketOffsetBase + slotIndex * StowedBarrelService.PacketStridePerSlot;

    private bool OnSealClick()
    {
        if (session.Sealed) return true;
        StowedBarrelService.EvaluateRecipes(capi, session, allowCraft: false, forPlayer: capi.World?.Player);
        if (!session.CanSeal) return true;

        session.Sealed = true;
        capi.Network.SendEntityPacket(entity.EntityId, BasePacketOffset + StowedBarrelService.LocalPacketSeal);
        capi.World.PlaySoundAt(new AssetLocation("game:sounds/player/seal"), entity, null, true, 16f, 0.4f);
        TryClose();
        return true;
    }

    private void SendInvPacket(object packet)
    {
        capi.Network.SendEntityPacketWithOffset(entity.EntityId, BasePacketOffset, packet);
    }

    private void OnTitleBarClose()
    {
        TryClose();
    }

    private void OnSlotModified(int _)
    {
        if (ignoringSlotReload) return;
        StowedBarrelService.EvaluateRecipes(capi, session, allowCraft: false, forPlayer: capi.World?.Player);
        UpdateContents();
    }

    private void OnWearablesChanged()
    {
        if (!IsOpened() || !entity.Alive)
        {
            TryClose();
            return;
        }

        EntityBehaviorAttachable? attachable = entity.GetBehavior<EntityBehaviorAttachable>();
        if (attachable == null || slotIndex < 0 || slotIndex >= attachable.Inventory.Count)
        {
            TryClose();
            return;
        }

        ItemSlot slot = attachable.Inventory[slotIndex];
        if (slot.Empty || slot.Itemstack?.Block is not BlockBarrel)
        {
            TryClose();
            return;
        }

        ignoringSlotReload = true;
        try
        {
            StowedBarrelService.LoadFromStack(capi, slot.Itemstack, session, capi.World?.Player);
        }
        finally
        {
            ignoringSlotReload = false;
        }

        if (session.Sealed)
        {
            TryClose();
            return;
        }

        UpdateContents();
    }

    private void OnDistanceCheckTick(float _)
    {
        EntityPlayer? player = capi.World?.Player?.Entity;
        if (!entity.Alive || player == null || entity.Pos.XYZ.DistanceTo(player.Pos.XYZ) > 6.5)
        {
            TryClose();
            return;
        }

        EntityBehaviorAttachable? attachable = entity.GetBehavior<EntityBehaviorAttachable>();
        ItemSlot? slot = attachable != null && slotIndex >= 0 && slotIndex < attachable.Inventory.Count
            ? attachable.Inventory[slotIndex]
            : null;
        if (slot == null || slot.Empty || slot.Itemstack?.Block is not BlockBarrel || slot.Itemstack.Attributes.GetBool("sealed"))
        {
            TryClose();
        }
    }

    public override void OnGuiOpened()
    {
        base.OnGuiOpened();

        screenPos = GetFreePos("smallblockgui");
        OccupyPos("smallblockgui", screenPos);
        SetupDialog();

        capi.World.Player.InventoryManager.OpenInventory(session.Inventory);
        capi.Network.SendEntityPacket(entity.EntityId, BasePacketOffset + StowedBarrelService.LocalPacketOpen);

        session.Inventory.SlotModified += OnSlotModified;
        if (!registeredWearablesListener)
        {
            entity.WatchedAttributes.RegisterModifiedListener("wearablesInv", OnWearablesChanged);
            registeredWearablesListener = true;
        }
        checkDistListenerId = capi.Event.RegisterGameTickListener(OnDistanceCheckTick, 250);
    }

    public override void OnGuiClosed()
    {
        if (checkDistListenerId != 0)
        {
            capi.Event.UnregisterGameTickListener(checkDistListenerId);
            checkDistListenerId = 0;
        }
        session.Inventory.SlotModified -= OnSlotModified;
        if (registeredWearablesListener)
        {
            entity.WatchedAttributes.UnregisterListener(OnWearablesChanged);
            registeredWearablesListener = false;
        }

        SingleComposer?.GetSlotGrid("inputSlot")?.OnGuiClosed(capi);
        object? closePkt = capi.World?.Player?.InventoryManager?.CloseInventory(session.Inventory);
        if (closePkt != null) capi.Network.SendPacketClient(closePkt);
        capi.Network.SendEntityPacket(entity.EntityId, BasePacketOffset + StowedBarrelService.LocalPacketClose);

        base.OnGuiClosed();
        FreePos("smallblockgui", screenPos);
        _ = runtime;
    }
}
