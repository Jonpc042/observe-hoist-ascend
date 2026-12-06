using System;
using Astronautica.Blocks;
using Astronautica.Client;
using Astronautica.Entities;
using Astronautica.Items;
using Astronautica.Network;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

#if DEBUG
using Astronautica.Testing;
#endif

namespace Astronautica;

public class AstronauticaModSystem : ModSystem
{
    public RocketNetworkSystem RocketNetwork { get; } = new();
    private LaunchRailInputHandler? launchRailInputHandler;

    public override void Start(ICoreAPI api)
    {
        api.RegisterBlockClass(ModConstants.LaunchRailBlockClass, typeof(BlockLaunchRail));
        api.RegisterBlockEntityClass(ModConstants.LaunchRailBlockEntityClass, typeof(BlockEntityLaunchRail));
        api.RegisterEntity(ModConstants.BlackPowderRocketEntityClass, typeof(EntityBlackPowderRocket));
        api.RegisterItemClass(ModConstants.BlackPowderRocketItemClass, typeof(ItemBlackPowderRocket));
        api.RegisterMountable(ModConstants.LaunchRailMountableClass, BlockEntityLaunchRail.GetMountable);

        RocketNetwork.InitializeCommon(api);

        api.Logger.Notification("[{0}] Initialized on Vintage Story {1} ({2})",
            ModConstants.ModId,
            GameVersion.ShortGameVersion,
            api.Side);
    }

    public override void StartClientSide(ICoreClientAPI capi)
    {
        launchRailInputHandler = new LaunchRailInputHandler(capi, RocketNetwork);
        launchRailInputHandler.Register();
    }

    public override void StartServerSide(ICoreServerAPI sapi)
    {
#if DEBUG
        if (string.Equals(Environment.GetEnvironmentVariable(ModConstants.SmokeTestEnvVar), ModConstants.ModId, StringComparison.OrdinalIgnoreCase))
        {
            sapi.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () =>
            {
                AstronauticaSmokeTestSuite.Run(sapi);
            });
        }
#endif
    }

    public override void Dispose()
    {
        launchRailInputHandler?.Dispose();
        launchRailInputHandler = null;
        base.Dispose();
    }
}
