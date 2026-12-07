using System;
using CargoFix.Runtime;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

#if DEBUG
using CargoFix.Testing;
#endif

namespace CargoFix;

public sealed class CargoFixModSystem : ModSystem
{
    private const string SmokeTestEnvVar = "VS_SMOKE_TEST_TARGET";
    private const string ConfigFileName = "cargofix.json";

    private readonly CargoFixRuntime runtime = new();

    public override double ExecuteOrder() => 0.05;

    public override void StartPre(ICoreAPI api)
    {
        CargoFixConfig? config = null;
        try
        {
            config = api.LoadModConfig<CargoFixConfig>(ConfigFileName);
        }
        catch (Exception ex)
        {
            api.Logger.Warning("[cargofix] Failed to load {0}, restoring defaults: {1}", ConfigFileName, ex.Message);
        }

        if (config == null)
        {
            config = CargoFixConfig.CreateStandaloneDefault();
            try
            {
                api.StoreModConfig(config, ConfigFileName);
            }
            catch (Exception ex)
            {
                api.Logger.Warning("[cargofix] Could not write default {0}: {1}", ConfigFileName, ex.Message);
            }
        }

        runtime.StartPre(api, CargoFixConstants.StandaloneModId, config);
    }

    public override void Start(ICoreAPI api)
    {
        runtime.Start(api);
    }

    public override void AssetsFinalize(ICoreAPI api)
    {
        runtime.AssetsFinalize(api);
    }

    public override void StartClientSide(ICoreClientAPI capi)
    {
        runtime.StartClientSide(capi);
    }

    public override void StartServerSide(ICoreServerAPI sapi)
    {
        runtime.StartServerSide(sapi);

#if DEBUG
        if (string.Equals(Environment.GetEnvironmentVariable(SmokeTestEnvVar), CargoFixConstants.StandaloneModId, StringComparison.OrdinalIgnoreCase))
        {
            sapi.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () =>
            {
                CargoFixSmokeTestSuite.Run(sapi);
            });
        }
#endif
    }

    public override void Dispose()
    {
        runtime.Dispose();
        base.Dispose();
    }
}
