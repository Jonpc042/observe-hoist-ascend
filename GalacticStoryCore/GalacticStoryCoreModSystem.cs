using System;
using GalacticStoryCore.Blocks;
using GalacticStoryCore.Client;
using GalacticStoryCore.Entities;
using GalacticStoryCore.Items;
using GalacticStoryCore.Network;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

#if DEBUG
using GalacticStoryCore.Testing;
#endif

namespace GalacticStoryCore;

public class GalacticStoryCoreModSystem : ModSystem
{
    public CraneNetworkSystem CraneNetwork { get; } = new();
    private CraneInputHandler? clientInputHandler;
    private LaunchRailInputHandler? launchRailInputHandler;
    private HudElementDivingBell? divingBellHud;
    private SpyglassZoomController? spyglassZoom;
    private HudElementSpyglassInfo? spyglassInfoHud;

    public override void Start(ICoreAPI api)
    {
        api.RegisterBlockClass("GalacticStoryCore.TimberCrane", typeof(BlockTimberCrane));
        api.RegisterBlockEntityClass("GalacticStoryCore.TimberCrane", typeof(BlockEntityTimberCrane));
        api.RegisterBlockBehaviorClass(ModConstants.LensGrindingBehaviorClass, typeof(BlockBehaviorLensGrinding));
        api.RegisterBlockClass(ModConstants.LensGrindingWheelBlockClass, typeof(BlockLensGrindingWheel));
        api.RegisterBlockClass(ModConstants.LaunchRailBlockClass, typeof(BlockLaunchRail));
        api.RegisterBlockEntityClass(ModConstants.LaunchRailBlockEntityClass, typeof(BlockEntityLaunchRail));
        api.RegisterEntity(ModConstants.HoistCageEntityClass, typeof(EntityHoistCage));
        api.RegisterEntity(ModConstants.BlackPowderRocketEntityClass, typeof(EntityBlackPowderRocket));
        api.RegisterItemClass(ModConstants.HoistCageItemClass, typeof(ItemHoistCage));
        api.RegisterItemClass(ModConstants.BrassSpyglassItemClass, typeof(ItemBrassSpyglass));
        api.RegisterItemClass(ModConstants.BlackPowderRocketItemClass, typeof(ItemBlackPowderRocket));
        api.RegisterMountable(ModConstants.CraneMountableClass, BlockEntityTimberCrane.GetMountable);
        api.RegisterMountable(ModConstants.HoistCageMountableClass, EntityHoistCage.GetMountable);
        api.RegisterMountable(ModConstants.LaunchRailMountableClass, BlockEntityLaunchRail.GetMountable);

        CraneNetwork.InitializeCommon(api);

        api.Logger.Notification("[{0}] Initialized on Vintage Story {1} ({2})",
            ModConstants.ModId,
            GameVersion.ShortGameVersion,
            api.Side);
    }

    public override void StartClientSide(ICoreClientAPI capi)
    {
        clientInputHandler = new CraneInputHandler(capi, CraneNetwork);
        clientInputHandler.Register();
        launchRailInputHandler = new LaunchRailInputHandler(capi, CraneNetwork);
        launchRailInputHandler.Register();
        divingBellHud = new HudElementDivingBell(capi);
        spyglassZoom = new SpyglassZoomController(capi);
        spyglassInfoHud = new HudElementSpyglassInfo(capi);
    }

    public override void StartServerSide(ICoreServerAPI sapi)
    {
        sapi.Event.BreakBlock += (IServerPlayer byPlayer, BlockSelection blockSel, ref float dropQuantityMultiplier, ref EnumHandling handling) =>
        {
            if (blockSel?.Position == null) return;

            BlockEntityTimberCrane? crane = ResolveCraneController(sapi.World, blockSel.Position);
            if (crane != null && crane.State.HasAnyPayload)
            {
                handling = EnumHandling.PreventDefault;
                byPlayer?.SendIngameError("crane-loaded-break", Lang.Get(ModConstants.ModId + ":crane-error-loaded-break"));
            }
        };

#if DEBUG
        if (string.Equals(Environment.GetEnvironmentVariable(ModConstants.SmokeTestEnvVar), "1", StringComparison.Ordinal))
        {
            sapi.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () =>
            {
                CraneSmokeTestSuite.Run(sapi);
            });
        }
#endif
    }

    private static BlockEntityTimberCrane? ResolveCraneController(IWorldAccessor world, BlockPos pos)
    {
        if (world.BlockAccessor.GetBlockEntity(pos) is BlockEntityTimberCrane direct)
        {
            return direct;
        }

        if (world.BlockAccessor.GetBlock(pos) is BlockMultiblock mb)
        {
            BlockPos controllerPos = pos.AddCopy(mb.OffsetInv);
            return world.BlockAccessor.GetBlockEntity(controllerPos) as BlockEntityTimberCrane;
        }

        return null;
    }

    public override void Dispose()
    {
        clientInputHandler?.Dispose();
        clientInputHandler = null;
        launchRailInputHandler?.Dispose();
        launchRailInputHandler = null;
        divingBellHud?.Dispose();
        divingBellHud = null;
        spyglassZoom?.Dispose();
        spyglassZoom = null;
        spyglassInfoHud?.Dispose();
        spyglassInfoHud = null;
        base.Dispose();
    }
}
