using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mechanica.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace Mechanica.Entities;

/// <summary>
/// Boat-style multi-stage in-world construction entity for the Hand Cart, Basic Elevator Cage,
/// and Tier 1 Diving Bell. Consumes hotbar ingredients stage-by-stage, reveals progressive shape
/// elements, exposes WorldInteraction HUD hints, and spawns the finished entity on completion.
/// </summary>
public class EntityMechanicaConstruction : Entity
{
    private static readonly AssetLocation SoundWoodHit = new("game:sounds/block/wood-tool");

    private ConstructionStage[] stages = Array.Empty<ConstructionStage>();
    private WorldInteraction[]? nextConstructWis;
    private string resultEntityCode = string.Empty;
    private string starterItemCode = string.Empty;
    private bool losslessDeconstruct;
    private int dismantleHits;
    private long lastDismantleHitMs;

    public int CurrentStage
    {
        get => WatchedAttributes.GetInt("currentStage", 0);
        set
        {
            WatchedAttributes.SetInt("currentStage", value);
            WatchedAttributes.MarkPathDirty("currentStage");
        }
    }

    public int TotalStages => stages.Length;
    public bool IsLossless => losslessDeconstruct;
    public bool IsHandCartConstruction => Code?.Path == "construction-handcart";

    public override bool ApplyGravity => true;
    public override bool IsInteractable => true;

    public override void Initialize(EntityProperties properties, ICoreAPI api, long InChunkIndex3d)
    {
        WatchedAttributes.RegisterModifiedListener("currentStage", OnStageChanged);
        base.Initialize(properties, api, InChunkIndex3d);

        stages = properties.Attributes?["stages"]?.AsObject<ConstructionStage[]>() ?? Array.Empty<ConstructionStage>();
        resultEntityCode = properties.Attributes?["resultEntityCode"]?.AsString() ?? string.Empty;
        starterItemCode = properties.Attributes?["starterItemCode"]?.AsString() ?? string.Empty;
        losslessDeconstruct = properties.Attributes?["losslessDeconstruct"]?.AsBool(false) ?? false;

        GenerateNextInteractionHelp();
    }

    private void OnStageChanged()
    {
        MarkShapeModified();
        GenerateNextInteractionHelp();
    }

    public override void OnTesselation(ref Shape entityShape, string shapePathForLogging)
    {
        var visible = new HashSet<string>();
        int cstage = Math.Clamp(CurrentStage, 0, Math.Max(0, stages.Length - 1));
        for (int i = 0; i <= cstage && i < stages.Length; i++)
        {
            ConstructionStage st = stages[i];
            if (st.AddElements != null)
            {
                foreach (string ele in st.AddElements)
                {
                    visible.Add(ele + "/*");
                }
            }
            if (st.RemoveElements != null)
            {
                foreach (string ele in st.RemoveElements)
                {
                    visible.Remove(ele + "/*");
                }
            }
        }

        if (Properties.Client.Renderer is EntityShapeRenderer esr)
        {
            esr.OverrideSelectiveElements = visible.ToArray();
        }

        base.OnTesselation(ref entityShape, shapePathForLogging);
    }

    public override bool ReceiveDamage(DamageSource damageSource, float damage)
    {
        if (World == null || !Alive) return false;
        if (damageSource?.SourceEntity is not EntityPlayer byPlayer) return false;
        return HandleAttackDismantle(byPlayer);
    }

    public override void OnInteract(EntityAgent byEntity, ItemSlot handslot, Vec3d hitPosition, EnumInteractMode mode)
    {
        base.OnInteract(byEntity, handslot, hitPosition, mode);
        if (!Alive || World == null || byEntity == null) return;

        if (mode == EnumInteractMode.Attack)
        {
            HandleAttackDismantle(byEntity);
            return;
        }

        if (mode != EnumInteractMode.Interact) return;
        if (World.Side == EnumAppSide.Client) return;

        IPlayer? player = (byEntity as EntityPlayer)?.Player;
        if (player != null && !World.Claims.TryAccess(player, Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak))
        {
            (player as IServerPlayer)?.SendIngameError("construction-claim", Lang.Get(ModConstants.ModId + ":crane-error-claim"));
            return;
        }

        if (CurrentStage == 0
            && (handslot == null || handslot.Empty)
            && byEntity.Controls.ShiftKey
            && !byEntity.Controls.CtrlKey
            && !byEntity.Controls.Sprint)
        {
            // Hand Cart construction cancellation / stage reversal is driven by hold-to-disassemble in HandCartInputHandler.
            if (IsHandCartConstruction)
            {
                return;
            }

            if (player?.WorldData?.CurrentGameMode != EnumGameMode.Creative && !string.IsNullOrEmpty(starterItemCode))
            {
                Item? starter = World.GetItem(new AssetLocation(starterItemCode));
                if (starter != null)
                {
                    var stack = new ItemStack(starter, 1);
                    if (!byEntity.TryGiveItemStack(stack))
                    {
                        World.SpawnItemEntity(stack, Pos.XYZ);
                    }
                }
            }
            Die(EnumDespawnReason.Removed);
            return;
        }

        if (!TryAdvanceStage(byEntity)) return;

        if (CurrentStage >= stages.Length - 1)
        {
            SpawnFinishedEntity(player);
        }
    }

    /// <summary>
    /// Attempts to consume ingredients from <paramref name="byEntity"/>'s hotbar for the next stage
    /// (or instant-advance in Creative with Ctrl held). Exposed publicly for Tier 2 headless testing.
    /// </summary>
    public bool TryAdvanceStage(EntityAgent byEntity)
    {
        IPlayer? plr = (byEntity as EntityPlayer)?.Player;
        if (plr == null) return false;

        bool skipCost = plr.WorldData?.CurrentGameMode == EnumGameMode.Creative
            && (byEntity.Controls.CtrlKey || byEntity.Controls.Sprint);
        IInventory? hotbar = plr.InventoryManager?.GetHotbarInventory();
        return TryAdvanceStageWithInventory(hotbar, plr, skipCost);
    }

    /// <summary>
    /// Consumes ingredients for the next construction stage from <paramref name="hotbar"/>
    /// (used both by live player interactions and Tier 2 headless server tests).
    /// </summary>
    public bool TryAdvanceStageWithInventory(IInventory? hotbar, IPlayer? plr = null, bool skipCost = false)
    {
        if (World == null || World.Side != EnumAppSide.Server) return false;
        if (CurrentStage >= stages.Length - 1) return false;

        ConstructionStage nextStage = stages[CurrentStage + 1];

        var takeFrom = new List<(ItemSlot Slot, int Qty, string Code, bool IsBlock)>();
        var required = new List<ConstructionIngredient>();
        if (nextStage.RequireStacks != null)
        {
            for (int i = 0; i < nextStage.RequireStacks.Length; i++)
            {
                required.Add(nextStage.RequireStacks[i].Clone());
            }
        }

        if (!skipCost && required.Count > 0 && hotbar != null)
        {
            foreach (ItemSlot slot in hotbar)
            {
                if (slot.Empty) continue;
                if (required.Count == 0) break;

                for (int i = 0; i < required.Count; i++)
                {
                    ConstructionIngredient ingred = required[i];
                    ingred.Resolve(World, "Mechanica construction stage " + (CurrentStage + 1));

                    if (ingred.SatisfiesAsIngredient(slot.Itemstack, false))
                    {
                        int amountToTake = Math.Min(ingred.Quantity, slot.Itemstack.StackSize);
                        string itemCode = slot.Itemstack.Collectible.Code.ToString();
                        bool isBlock = slot.Itemstack.Class == EnumItemClass.Block;
                        takeFrom.Add((slot, amountToTake, itemCode, isBlock));

                        ingred.Quantity -= amountToTake;
                        if (ingred.Quantity <= 0)
                        {
                            required.RemoveAt(i);
                            i--;
                        }
                    }
                }
            }
        }

        if (!skipCost && required.Count > 0)
        {
            ConstructionIngredient missing = required[0];
            missing.Resolve(World, "Mechanica missing stack");
            string name = missing.MatchingType != EnumRecipeMatchType.Exact
                ? Lang.GetL((plr as IServerPlayer)?.LanguageCode ?? "en", missing.Name ?? "material")
                : (missing.ResolvedItemStack?.GetName() ?? missing.Code?.ToShortString() ?? "material");
            (plr as IServerPlayer)?.SendIngameError("missingstack", null, missing.Quantity, name);
            return false;
        }

        if (!skipCost)
        {
            bool soundPlayed = false;
            var invested = GetInvestedMaterialsList();
            for (int i = 0; i < takeFrom.Count; i++)
            {
                var (slot, qty, code, isBlock) = takeFrom[i];
                if (!soundPlayed)
                {
                    AssetLocation sound = slot.Itemstack?.Block?.Sounds?.Place.Location ?? new AssetLocation("game:sounds/player/build");
                    World.PlaySoundAt(sound, this, null, true, 16f);
                    soundPlayed = true;
                }

                if (code.Contains("metalplate-", StringComparison.OrdinalIgnoreCase))
                {
                    Attributes.SetString("chosenMetalPlate", code);
                }

                if (code.Contains("plank-", StringComparison.OrdinalIgnoreCase))
                {
                    Attributes.SetString("chosenPlank", code);
                }

                invested.Add(new SalvageDropSpec(code, isBlock, qty, ConstructionRules.IsHardwareOrHeroCode(code)));
                slot.TakeOut(qty);
                slot.MarkDirty();
            }
            SaveInvestedMaterialsList(invested);
        }
        else
        {
            World.PlaySoundAt(new AssetLocation("game:sounds/player/build"), this, null, true, 16f);
        }

        CurrentStage++;
        MarkShapeModified();
        GenerateNextInteractionHelp();
        return true;
    }

    public Entity? SpawnFinishedEntity(IPlayer? builder = null)
    {
        if (World == null || World.Side != EnumAppSide.Server || string.IsNullOrEmpty(resultEntityCode)) return null;

        EntityProperties? type = World.GetEntityType(new AssetLocation(resultEntityCode));
        if (type == null)
        {
            World.Logger.Error("[{0}] EntityMechanicaConstruction: Missing resultEntityCode '{1}'", ModConstants.ModId, resultEntityCode);
            return null;
        }

        Entity? result = World.ClassRegistry.CreateEntity(type);
        if (result == null) return null;

        result.Pos.SetFrom(Pos);
        result.PositionBeforeFalling.Set(Pos.X, Pos.Y, Pos.Z);
        result.Attributes.SetString("origin", "playerplaced");

        string? metalCode = Attributes.GetString("chosenMetalPlate");
        if (!string.IsNullOrEmpty(metalCode))
        {
            result.Attributes.SetString("mechanicaMetalPlate", metalCode);
        }

        string? plankCode = Attributes.GetString("chosenPlank");
        if (!string.IsNullOrEmpty(plankCode))
        {
            result.Attributes.SetString("mechanicaPlankCode", plankCode);
        }

        if (builder != null)
        {
            result.WatchedAttributes.SetString("createdByPlayername", builder.PlayerName);
            result.WatchedAttributes.SetString("createdByPlayerUID", builder.PlayerUID);
        }

        World.SpawnEntity(result);
        World.PlaySoundAt(new AssetLocation("game:sounds/player/build"), result, null, true, 16f, 0.9f);
        Die(EnumDespawnReason.Removed);
        return result;
    }

    private bool HandleAttackDismantle(EntityAgent byEntity)
    {
        if (World == null || !Alive || byEntity is not EntityPlayer byPlayer) return false;
        IPlayer? player = byPlayer.Player;

        if (player != null && !World.Claims.TryAccess(player, Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak))
        {
            return false;
        }

        bool isCreative = player?.WorldData?.CurrentGameMode == EnumGameMode.Creative;
        long nowMs = World.ElapsedMilliseconds;
        if (!isCreative && nowMs - lastDismantleHitMs < 250) return false;
        lastDismantleHitMs = nowMs;

        if (World.Side != EnumAppSide.Server) return true;

        World.PlaySoundAt(SoundWoodHit, this, null, true, 12f, 0.9f);
        if (isCreative)
        {
            Die(EnumDespawnReason.Removed);
            return true;
        }

        dismantleHits++;
        if (CurrentStage == 0 || dismantleHits >= 2)
        {
            DropSalvageItems(byEntity);
            Die(EnumDespawnReason.Removed);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Initializes a construction site spawned in reverse from a finished Hand Cart
    /// at <paramref name="stage"/> (typically Stage 1: axle + cart bed).
    /// </summary>
    public void InitializeRevertedHandCartStage(int stage, string? plankCode)
    {
        int clampedStage = Math.Clamp(stage, 0, Math.Max(0, stages.Length - 1));
        CurrentStage = clampedStage;

        string resolvedPlank = string.IsNullOrEmpty(plankCode) ? "game:plank-oak" : plankCode!;
        Attributes.SetString("chosenPlank", resolvedPlank);

        var invested = new List<SalvageDropSpec>();
        for (int s = 1; s <= clampedStage; s++)
        {
            foreach (var (code, isBlock, qty) in ConstructionRules.GetHandCartStageDrops(s, resolvedPlank))
            {
                invested.Add(new SalvageDropSpec(code, isBlock, qty, ConstructionRules.IsHardwareOrHeroCode(code)));
            }
        }
        SaveInvestedMaterialsList(invested);

        MarkShapeModified();
        GenerateNextInteractionHelp();
    }

    /// <summary>
    /// Reverts a Hand Cart construction site by one stage (Stage 1 -> Stage 0, or Stage 0 -> reclaimed starter item)
    /// and returns that stage's invested materials losslessly.
    /// </summary>
    public bool TryRevertOneStage(EntityAgent? byEntity, out string? errorCode)
    {
        errorCode = null;
        if (World == null || !Alive || World.Side != EnumAppSide.Server || !IsHandCartConstruction) return false;

        IPlayer? player = (byEntity as EntityPlayer)?.Player;
        if (player != null && !World.Claims.TryAccess(player, Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak))
        {
            errorCode = "crane-error-claim";
            return false;
        }

        string plankCode = Attributes.GetString("chosenPlank", "game:plank-oak");
        int stage = CurrentStage;
        if (player?.WorldData?.CurrentGameMode != EnumGameMode.Creative)
        {
            foreach (var (code, isBlock, qty) in ConstructionRules.GetHandCartStageDrops(stage, plankCode))
            {
                CollectibleObject? coll = isBlock
                    ? World.GetBlock(new AssetLocation(code))
                    : World.GetItem(new AssetLocation(code));
                if (coll == null) continue;

                var stack = new ItemStack(coll, qty);
                if (byEntity == null || !byEntity.TryGiveItemStack(stack))
                {
                    World.SpawnItemEntity(stack, Pos.XYZ);
                }
            }
        }

        World.PlaySoundAt(SoundWoodHit, this, null, true, 12f, 0.9f);

        if (stage >= 1)
        {
            int newStage = stage - 1;
            CurrentStage = newStage;

            var invested = new List<SalvageDropSpec>();
            for (int s = 1; s <= newStage; s++)
            {
                foreach (var (code, isBlock, qty) in ConstructionRules.GetHandCartStageDrops(s, plankCode))
                {
                    invested.Add(new SalvageDropSpec(code, isBlock, qty, ConstructionRules.IsHardwareOrHeroCode(code)));
                }
            }
            SaveInvestedMaterialsList(invested);

            MarkShapeModified();
            GenerateNextInteractionHelp();
        }
        else
        {
            Die(EnumDespawnReason.Removed);
        }

        return true;
    }

    private void DropSalvageItems(EntityAgent? receiver)
    {
        if (World == null) return;

        var invested = GetInvestedMaterialsList();
        if (!string.IsNullOrEmpty(starterItemCode))
        {
            invested.Add(new SalvageDropSpec(starterItemCode, false, 1, true));
        }

        var drops = ConstructionRules.ComputeSalvageDrops(invested, losslessDeconstruct);
        foreach (var (code, isBlock, qty) in drops)
        {
            CollectibleObject? coll = isBlock
                ? World.GetBlock(new AssetLocation(code))
                : World.GetItem(new AssetLocation(code));
            if (coll == null) continue;

            var stack = new ItemStack(coll, qty);
            if (receiver == null || !receiver.TryGiveItemStack(stack))
            {
                World.SpawnItemEntity(stack, Pos.XYZ);
            }
        }
    }

    private List<SalvageDropSpec> GetInvestedMaterialsList()
    {
        var list = new List<SalvageDropSpec>();
        int count = Attributes.GetInt("investedCount", 0);
        for (int i = 0; i < count; i++)
        {
            string? code = Attributes.GetString("invCode" + i);
            int qty = Attributes.GetInt("invQty" + i, 0);
            bool isBlock = Attributes.GetBool("invBlk" + i, false);
            if (!string.IsNullOrEmpty(code) && qty > 0)
            {
                list.Add(new SalvageDropSpec(code!, isBlock, qty, ConstructionRules.IsHardwareOrHeroCode(code)));
            }
        }
        return list;
    }

    private void SaveInvestedMaterialsList(List<SalvageDropSpec> list)
    {
        Attributes.SetInt("investedCount", list.Count);
        for (int i = 0; i < list.Count; i++)
        {
            Attributes.SetString("invCode" + i, list[i].Code);
            Attributes.SetInt("invQty" + i, list[i].Quantity);
            Attributes.SetBool("invBlk" + i, list[i].IsBlock);
        }
    }

    private void GenerateNextInteractionHelp()
    {
        if (World == null || CurrentStage + 1 >= stages.Length)
        {
            nextConstructWis = null;
            return;
        }

        ConstructionStage stage = stages[CurrentStage + 1];
        if (stage.RequireStacks == null || stage.RequireStacks.Length == 0)
        {
            nextConstructWis = null;
            return;
        }

        var wis = new List<WorldInteraction>();
        foreach (ConstructionIngredient ingred in stage.RequireStacks)
        {
            ConstructionIngredient clone = ingred.Clone();
            if (!clone.Resolve(World, "Mechanica construction hint for " + Code)) continue;

            var stacksList = new List<ItemStack>();
            foreach (CollectibleObject obj in World.Collectibles)
            {
                var stack = new ItemStack(obj);
                if (clone.SatisfiesAsIngredient(stack, false))
                {
                    stack.StackSize = clone.Quantity;
                    stacksList.Add(stack);
                    if (stacksList.Count >= 12) break;
                }
            }

            ItemStack[] stacks = stacksList.ToArray();
            wis.Add(new WorldInteraction
            {
                ActionLangCode = stage.ActionLangCode,
                Itemstacks = stacks,
                GetMatchingStacks = (wi, bs, es) => stacks,
                MouseButton = EnumMouseButton.Right
            });
        }

        nextConstructWis = wis.ToArray();
    }

    public override WorldInteraction[] GetInteractionHelp(IClientWorldAccessor world, EntitySelection es, IClientPlayer player)
    {
        WorldInteraction[] wis = base.GetInteractionHelp(world, es, player);
        if (nextConstructWis != null)
        {
            wis = wis.Append(nextConstructWis);
        }

        if (IsHandCartConstruction)
        {
            wis = wis.Append(new WorldInteraction
            {
                HotKeyCode = "sneak",
                RequireFreeHand = true,
                MouseButton = EnumMouseButton.Right,
                ActionLangCode = CurrentStage >= 1
                    ? ModConstants.ModId + ":entityhelp-construction-disassemble"
                    : ModConstants.ModId + ":entityhelp-construction-reclaim-hold"
            });
        }
        else if (CurrentStage == 0)
        {
            wis = wis.Append(new WorldInteraction
            {
                HotKeyCode = "sneak",
                RequireFreeHand = true,
                MouseButton = EnumMouseButton.Right,
                ActionLangCode = ModConstants.ModId + ":entityhelp-construction-cancel"
            });
        }

        if (player?.WorldData?.CurrentGameMode == EnumGameMode.Creative && CurrentStage + 1 < stages.Length)
        {
            wis = wis.Append(new WorldInteraction
            {
                HotKeyCode = "ctrl",
                MouseButton = EnumMouseButton.Right,
                ActionLangCode = ModConstants.ModId + ":entityhelp-construction-creative"
            });
        }

        return wis;
    }

    public override string GetInfoText()
    {
        string baseInfo = base.GetInfoText();
        int total = Math.Max(1, stages.Length - 1);
        return $"{baseInfo}\n{Lang.Get(ModConstants.ModId + ":construction-stage-info", CurrentStage, total)}";
    }
}
