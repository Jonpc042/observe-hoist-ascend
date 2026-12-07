using Mechanica.Cargo;
using Mechanica.Items;
using Mechanica.Payload;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Mechanica.Tests;

public class CargoArchitectureTests
{
    private sealed class CustomHeavyRigBlock : Block
    {
    }

    private sealed class CustomHeavyRigAdapter : ICargoAdapter
    {
        public string AdapterId => "test:heavyrig";
        public int Priority => 500;

        public bool CanHandleBlock(Block block, BlockEntity? be) => block is CustomHeavyRigBlock;
        public bool CanHandleStack(ItemStack stack) => stack?.Block is CustomHeavyRigBlock;

        public CargoDescriptor DescribeBlock(IWorldAccessor world, Block block, BlockEntity? be) => new(
            CargoKind.Equipment,
            CargoHandlingTier.HoistOnly,
            "crate",
            SlingVisualProfile.IrregularNet,
            RequiresTwoBlocksHigh: true,
            AllowsMountedUseWhileSuspended: false);

        public CargoDescriptor DescribeStack(IWorldAccessor world, ItemStack stack) => new(
            CargoKind.Equipment,
            CargoHandlingTier.HoistOnly,
            "crate",
            SlingVisualProfile.IrregularNet,
            RequiresTwoBlocksHigh: true,
            AllowsMountedUseWhileSuspended: false);

        public SlingVisualProfile GetSlingProfile(IWorldAccessor world, CranePayloadData payload) => SlingVisualProfile.IrregularNet;
        public string? GetCategoryCode(IWorldAccessor world, CranePayloadData payload) => "crate";
        public CranePayloadData? CaptureFromWorld(IWorldAccessor world, BlockPos pos, Block block, BlockEntity be, float pickupJibYaw) => null;
        public bool RestoreToWorld(IWorldAccessor world, ICoreServerAPI? sapi, BlockPos targetPos, Block block, BlockEntity placedBe, CranePayloadData payload, float jibYaw) => false;
        public ItemStack? ConvertPayloadToStowedStack(IWorldAccessor world, CranePayloadData payload) => null;
        public CranePayloadData? ConvertStowedStackToPayload(IWorldAccessor world, ItemStack stack, float pickupJibYaw) => null;
        public void EjectSuspended(IWorldAccessor world, Vec3d pos, CranePayloadData payload) { }
        public bool IsNonPocketable(IWorldAccessor world, ItemStack stack) => true;
    }

    [Fact]
    public void CargoRegistry_ScrubWorldCoordinates_RemovesPosXYZAndPreservesPayloadState()
    {
        var tree = new TreeAttribute();
        tree.SetInt("posx", 1024);
        tree.SetInt("posy", 64);
        tree.SetInt("posz", -512);
        tree.SetInt("sealed", 1);
        tree.SetString("label", "ore-crates");

        CargoRegistry.ScrubWorldCoordinates(tree);

        Assert.False(tree.HasAttribute("posx"));
        Assert.False(tree.HasAttribute("posy"));
        Assert.False(tree.HasAttribute("posz"));
        Assert.Equal(1, tree.GetInt("sealed"));
        Assert.Equal("ore-crates", tree.GetString("label"));
    }

    [Fact]
    public void CargoRegistry_IdentifiesFixturesSeparatelyFromCargo()
    {
        var emptySlot = new DummySlot(null);
        Assert.Equal(SlotContentRole.Empty, CargoRegistry.ClassifySlot(emptySlot));

        var davitItem = new ItemSailboatDavit { Code = new AssetLocation("mechanica:sailboatdavit-stage2") };
        var davitStack = new ItemStack(davitItem);
        Assert.True(CargoRegistry.IsFixture(davitStack));
        Assert.Equal(SlotContentRole.Fixture, CargoRegistry.ClassifySlot(new DummySlot(davitStack)));
        Assert.False(CargoRegistry.IsCraneExtractableSlotStack(davitStack));

        var attrFixtureBlock = new Block
        {
            Code = new AssetLocation("test:lantern"),
            Attributes = new JsonObject(Newtonsoft.Json.Linq.JToken.Parse("{\"mechanicaFixture\": true}"))
        };
        var attrFixtureStack = new ItemStack(attrFixtureBlock);
        Assert.True(CargoRegistry.IsFixture(attrFixtureStack));
        Assert.Equal(SlotContentRole.Fixture, CargoRegistry.ClassifySlot(new DummySlot(attrFixtureStack)));

        var crateBlock = new BlockCrate { Code = new AssetLocation("game:crate") };
        var crateStack = new ItemStack(crateBlock);
        Assert.False(CargoRegistry.IsFixture(crateStack));
        Assert.Equal(SlotContentRole.Cargo, CargoRegistry.ClassifySlot(new DummySlot(crateStack)));
        Assert.True(CargoRegistry.IsCraneExtractableSlotStack(crateStack));
    }

    [Fact]
    public void CargoRegistry_FindsAdaptersForContainersAndRejectsMultiblockTrunks()
    {
        var crate = new BlockCrate { BlockId = 10, Code = new AssetLocation("game:crate") };
        var barrel = new BlockBarrel { BlockId = 11, Code = new AssetLocation("game:barrel") };
        var chest = new BlockGenericTypedContainer { BlockId = 12, Code = new AssetLocation("game:chest-east") };
        var trunk = new BlockGenericTypedContainerTrunk { BlockId = 13, Code = new AssetLocation("game:trunk-east") };
        var unknown = new Block { BlockId = 14, Code = new AssetLocation("game:cobblestone") };

        Assert.NotNull(CargoRegistry.FindBlockAdapter(crate, null));
        Assert.NotNull(CargoRegistry.FindBlockAdapter(barrel, null));
        Assert.NotNull(CargoRegistry.FindBlockAdapter(chest, null));
        Assert.Null(CargoRegistry.FindBlockAdapter(trunk, null));
        Assert.Null(CargoRegistry.FindBlockAdapter(unknown, null));
    }

    [Fact]
    public void CargoRegistry_SupportsJsonAttributeAndCustomAdapterExtensibilityWithHandlingTiers()
    {
        var jsonTier2Block = new Block
        {
            BlockId = 201,
            Code = new AssetLocation("modx:rocketry-core"),
            Attributes = new JsonObject(Newtonsoft.Json.Linq.JToken.Parse(
                "{\"mechanicaCargo\": { \"kind\": \"Equipment\", \"handlingTier\": 2, \"slingProfile\": \"IrregularNet\", \"categoryCode\": \"crate\" }}"))
        };

        ICargoAdapter? attrAdapter = CargoRegistry.FindBlockAdapter(jsonTier2Block, null);
        Assert.NotNull(attrAdapter);

        // Register a higher-priority custom adapter and confirm HoistOnly Tier 2 gating.
        CargoRegistry.RegisterAdapter(new CustomHeavyRigAdapter());
        var heavyBlock = new CustomHeavyRigBlock { BlockId = 202, Code = new AssetLocation("modx:heavy-rig") };
        ICargoAdapter? custom = CargoRegistry.FindBlockAdapter(heavyBlock, null);
        Assert.NotNull(custom);
        Assert.Equal("test:heavyrig", custom!.AdapterId);

        CargoDescriptor desc = custom.DescribeStack(null!, new ItemStack(heavyBlock));
        Assert.Equal(CargoHandlingTier.HoistOnly, desc.Tier);
        Assert.Equal(SlingVisualProfile.IrregularNet, desc.SlingProfile);
        Assert.True(desc.RequiresTwoBlocksHigh);
        Assert.Equal(SlotContentRole.Cargo, CargoRegistry.ClassifySlot(new DummySlot(new ItemStack(heavyBlock))));
    }
}
