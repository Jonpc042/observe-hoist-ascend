using System;
using System.Collections.Generic;
using System.Text;
using Mechanica.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace Mechanica.Blocks;

/// <summary>
/// BlockEntity managing the 4-stage in-world assembly of a Tier 1 Timber Derrick Crane.
/// Stage 0: Foundation -> Stage 1: Mast Logs &amp; Planks -> Stage 2: Jib &amp; Metal Plates -> Stage 3: Trolley &amp; Rope.
/// </summary>
public class BlockEntityTimberCraneSite : BlockEntity
{
    private static readonly string[] StagePartNames = { "Stage0", "Stage1", "Stage2", "Stage3" };

    public int Stage { get; private set; }
    public string ChosenMetalPlateCode { get; private set; } = "game:metalplate-tinbronze";

    private int investedLogs;
    private int investedPlanks;
    private int investedMetalPlates;
    private int investedRope;

    public bool TryAdvanceStage(IPlayer player)
    {
        if (Api == null || Api.Side != EnumAppSide.Server || player?.Entity == null) return false;
        if (!Api.World.Claims.TryAccess(player, Pos, EnumBlockAccessFlags.BuildOrBreak))
        {
            (player as IServerPlayer)?.SendIngameError("crane-claim", Lang.Get(ModConstants.ModId + ":crane-error-claim"));
            return false;
        }

        bool creativeInstant = player.WorldData?.CurrentGameMode == EnumGameMode.Creative
            && (player.Entity.Controls.CtrlKey || player.Entity.Controls.Sprint);
        return TryAdvanceStageWithInventory(player.InventoryManager?.GetHotbarInventory(), player, creativeInstant);
    }

    public bool TryAdvanceStageWithInventory(IInventory? hotbar, IPlayer? player = null, bool creativeInstant = false)
    {
        if (Api == null || Api.Side != EnumAppSide.Server) return false;
        var requirements = GetNextStageRequirements(Stage);
        if (requirements.Count == 0) return false;

        var takeFrom = new List<(ItemSlot Slot, int Qty, string Code)>();
        if (!creativeInstant && hotbar != null)
        {
            foreach (var req in requirements)
            {
                int needed = req.Quantity;
                foreach (ItemSlot slot in hotbar)
                {
                    if (slot.Empty || needed <= 0) continue;
                    if (!MatchesRequirement(slot.Itemstack, req.Kind)) continue;

                    int take = Math.Min(needed, slot.Itemstack.StackSize);
                    takeFrom.Add((slot, take, slot.Itemstack.Collectible.Code.ToString()));
                    needed -= take;
                }

                if (needed > 0)
                {
                    (player as IServerPlayer)?.SendIngameError("missingstack", null, needed, Lang.Get(ModConstants.ModId + ":" + req.MissingLangKey));
                    return false;
                }
            }
        }

        if (!creativeInstant)
        {
            foreach (var (slot, qty, code) in takeFrom)
            {
                if (code.Contains("log-placed-", StringComparison.Ordinal)) investedLogs += qty;
                else if (code.Contains("plank-", StringComparison.Ordinal)) investedPlanks += qty;
                else if (code.Contains("metalplate-", StringComparison.Ordinal))
                {
                    investedMetalPlates += qty;
                    ChosenMetalPlateCode = code;
                }
                else if (code.Contains("rope", StringComparison.Ordinal)) investedRope += qty;

                slot.TakeOut(qty);
                slot.MarkDirty();
            }
        }

        Stage++;
        Api.World.PlaySoundAt(new AssetLocation("game:sounds/player/build"), Pos, 0, null, true, 16f);

        if (Stage >= 3)
        {
            CompleteCraneAssembly();
            return true;
        }

        MarkDirty(true);
        return true;
    }

    private void CompleteCraneAssembly()
    {
        if (Api?.World == null) return;

        string dir = Block?.Variant?["horizontalorientation"] ?? "north";
        Block? craneBlock = Api.World.GetBlock(new AssetLocation(ModConstants.ModId, $"timbercrane-{dir}"));
        if (craneBlock == null || craneBlock.Id == 0) return;

        string metalCode = ChosenMetalPlateCode;
        IBlockAccessor ba = Api.World.BlockAccessor;
        ba.SetBlock(craneBlock.Id, Pos);

        // Always invoke OnBlockPlaced so the 1x4x1 multiblock fillers are instantiated reliably.
        if (ba.GetBlock(Pos.UpCopy(3)) is not Vintagestory.GameContent.BlockMultiblock)
        {
            craneBlock.OnBlockPlaced(Api.World, Pos);
        }

        if (ba.GetBlockEntity(Pos) is BlockEntityTimberCrane craneBe)
        {
            craneBe.MetalPlateCode = metalCode;
            craneBe.MarkDirty(true);
        }

        ba.TriggerNeighbourBlockUpdate(Pos);
    }

    public ItemStack[] BuildSalvageDrops(IWorldAccessor world)
    {
        var list = new List<SalvageDropSpec>
        {
            new(ModConstants.ModId + ":constructionstarter-cranefoundation", false, 1, true)
        };
        if (investedLogs > 0) list.Add(new SalvageDropSpec("game:log-placed-oak-ud", true, investedLogs, false));
        if (investedPlanks > 0) list.Add(new SalvageDropSpec("game:plank-oak", false, investedPlanks, false));
        if (investedMetalPlates > 0) list.Add(new SalvageDropSpec(ChosenMetalPlateCode, false, investedMetalPlates, true));
        if (investedRope > 0) list.Add(new SalvageDropSpec("game:rope", false, investedRope, false));

        var drops = ConstructionRules.ComputeSalvageDrops(list, lossless: false);
        var stacks = new List<ItemStack>(drops.Count);
        foreach (var (code, isBlock, qty) in drops)
        {
            CollectibleObject? coll = isBlock ? world.GetBlock(new AssetLocation(code)) : world.GetItem(new AssetLocation(code));
            if (coll != null) stacks.Add(new ItemStack(coll, qty));
        }
        return stacks.ToArray();
    }

    public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tesselator)
    {
        if (Api is ICoreClientAPI capi && Block != null)
        {
            Shape? baseShape = capi.Assets.TryGet(new AssetLocation(ModConstants.ModId, "shapes/block/crane/site.json"))?.ToObject<Shape>();
            if (baseShape != null)
            {
                var visible = new string[Math.Clamp(Stage + 1, 1, StagePartNames.Length)];
                for (int i = 0; i < visible.Length; i++)
                {
                    visible[i] = StagePartNames[i] + "/*";
                }

                float rotY = (Block.Variant?["horizontalorientation"]) switch
                {
                    "east" => 270f,
                    "south" => 180f,
                    "west" => 90f,
                    _ => 0f
                };

                tesselator.TesselateShape(Block, baseShape, out MeshData mesh, new Vec3f(0, rotY, 0), quantityElements: 0, selectiveElements: visible);
                mesher.AddMeshData(mesh);
                return true;
            }
        }

        return base.OnTesselation(mesher, tesselator);
    }

    private enum ReqKind { Log, Plank, MetalPlate, Rope }

    private static List<(ReqKind Kind, int Quantity, string MissingLangKey)> GetNextStageRequirements(int currentStage)
    {
        return currentStage switch
        {
            0 => new() { (ReqKind.Log, 2, "cranesite-req-logs"), (ReqKind.Plank, 4, "cranesite-req-planks") },
            1 => new() { (ReqKind.Plank, 4, "cranesite-req-planks"), (ReqKind.MetalPlate, 2, "cranesite-req-metalplates") },
            2 => new() { (ReqKind.Rope, 4, "cranesite-req-rope") },
            _ => new()
        };
    }

    private static bool MatchesRequirement(ItemStack stack, ReqKind kind)
    {
        string path = stack?.Collectible?.Code?.Path ?? string.Empty;
        string domain = stack?.Collectible?.Code?.Domain ?? string.Empty;
        if (domain != "game") return false;

        return kind switch
        {
            ReqKind.Log => path.StartsWith("log-placed-", StringComparison.Ordinal) && path.EndsWith("-ud", StringComparison.Ordinal),
            ReqKind.Plank => path.StartsWith("plank-", StringComparison.Ordinal),
            ReqKind.MetalPlate => path.StartsWith("metalplate-tinbronze", StringComparison.Ordinal)
                || path.StartsWith("metalplate-bismuthbronze", StringComparison.Ordinal)
                || path.StartsWith("metalplate-blackbronze", StringComparison.Ordinal)
                || path.StartsWith("metalplate-iron", StringComparison.Ordinal)
                || path.StartsWith("metalplate-meteoriciron", StringComparison.Ordinal)
                || path.StartsWith("metalplate-steel", StringComparison.Ordinal),
            ReqKind.Rope => path == "rope",
            _ => false
        };
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        tree.SetInt("stage", Stage);
        tree.SetString("metalCode", ChosenMetalPlateCode);
        tree.SetInt("invLogs", investedLogs);
        tree.SetInt("invPlanks", investedPlanks);
        tree.SetInt("invPlates", investedMetalPlates);
        tree.SetInt("invRope", investedRope);
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
    {
        base.FromTreeAttributes(tree, worldForResolving);
        Stage = Math.Clamp(tree.GetInt("stage", 0), 0, 3);
        ChosenMetalPlateCode = tree.GetString("metalCode", "game:metalplate-tinbronze");
        investedLogs = tree.GetInt("invLogs", 0);
        investedPlanks = tree.GetInt("invPlanks", 0);
        investedMetalPlates = tree.GetInt("invPlates", 0);
        investedRope = tree.GetInt("invRope", 0);
    }

    public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
    {
        base.GetBlockInfo(forPlayer, dsc);
        dsc.AppendLine(Lang.Get(ModConstants.ModId + ":construction-stage-info", Stage, 3));
        string nextKey = Stage switch
        {
            0 => ModConstants.ModId + ":cranesite-next-1",
            1 => ModConstants.ModId + ":cranesite-next-2",
            _ => ModConstants.ModId + ":cranesite-next-3"
        };
        dsc.AppendLine(Lang.Get(nextKey));
    }
}
