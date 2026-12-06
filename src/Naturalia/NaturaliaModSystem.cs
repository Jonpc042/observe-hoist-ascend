using System;
using Naturalia.Blocks;
using Naturalia.Client;
using Naturalia.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

#if DEBUG
using Naturalia.Testing;
#endif

namespace Naturalia;

public class NaturaliaModSystem : ModSystem
{
    private SpyglassZoomController? spyglassZoom;
    private HudElementSpyglassInfo? spyglassInfoHud;

    public override void Start(ICoreAPI api)
    {
        api.RegisterBlockBehaviorClass(ModConstants.LensGrindingBehaviorClass, typeof(BlockBehaviorLensGrinding));
        api.RegisterBlockClass(ModConstants.LensGrindingWheelBlockClass, typeof(BlockLensGrindingWheel));
        api.RegisterItemClass(ModConstants.BrassSpyglassItemClass, typeof(ItemBrassSpyglass));

        api.Logger.Notification("[{0}] Initialized on Vintage Story {1} ({2})",
            ModConstants.ModId,
            GameVersion.ShortGameVersion,
            api.Side);
    }

    public override void StartClientSide(ICoreClientAPI capi)
    {
        spyglassZoom = new SpyglassZoomController(capi);
        spyglassInfoHud = new HudElementSpyglassInfo(capi);
    }

    public override void StartServerSide(ICoreServerAPI sapi)
    {
#if DEBUG
        if (string.Equals(Environment.GetEnvironmentVariable(ModConstants.SmokeTestEnvVar), ModConstants.ModId, StringComparison.OrdinalIgnoreCase))
        {
            sapi.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () =>
            {
                NaturaliaSmokeTestSuite.Run(sapi);
            });
        }
#endif
    }

    public override void Dispose()
    {
        spyglassZoom?.Dispose();
        spyglassZoom = null;
        spyglassInfoHud?.Dispose();
        spyglassInfoHud = null;
        base.Dispose();
    }
}
