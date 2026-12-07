using System;
using Mechanica.Blocks;
using Mechanica.Client;
using Mechanica.EmbeddedCargoFix;
using Mechanica.Entities;
using Mechanica.Items;
using Mechanica.Network;
using Mechanica.Payload;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

#if DEBUG
using Mechanica.Testing;
#endif

namespace Mechanica;

public class MechanicaModSystem : ModSystem
{
    private readonly CargoFixRuntime cargoFixRuntime = new();

    public CraneNetworkSystem CraneNetwork { get; } = new();
    private ICoreAPI? loadedApi;
    private CraneInputHandler? clientInputHandler;
    private HandCartInputHandler? handCartInputHandler;
    private HudElementDivingBell? divingBellHud;
    private HudElementCraneTarget? craneTargetHud;

    public override double ExecuteOrder() => 0.10;

    public override void StartPre(ICoreAPI api)
    {
        loadedApi = api;
        cargoFixRuntime.StartPre(api, ModConstants.ModId, CargoFixConfig.CreateMechanicaDefault());
    }

    public override void Start(ICoreAPI api)
    {
        loadedApi = api;
        cargoFixRuntime.Start(api);

        api.RegisterBlockClass(ModConstants.TimberCraneBlockClass, typeof(BlockTimberCrane));
        api.RegisterBlockEntityClass(ModConstants.TimberCraneBlockEntityClass, typeof(BlockEntityTimberCrane));
        api.RegisterBlockClass(ModConstants.TimberCraneSiteBlockClass, typeof(BlockTimberCraneSite));
        api.RegisterBlockEntityClass(ModConstants.TimberCraneSiteBlockEntityClass, typeof(BlockEntityTimberCraneSite));

        api.RegisterEntity(ModConstants.HoistCageEntityClass, typeof(EntityHoistCage));
        api.RegisterEntity(ModConstants.ConstructionEntityClass, typeof(EntityMechanicaConstruction));
        api.RegisterEntity(ModConstants.HandCartEntityClass, typeof(EntityHandCart));

        api.RegisterItemClass(ModConstants.HoistCageItemClass, typeof(ItemHoistCage));
        api.RegisterItemClass(ModConstants.ConstructionStarterItemClass, typeof(ItemConstructionStarter));
        api.RegisterItemClass(ModConstants.SailboatDavitItemClass, typeof(ItemSailboatDavit));

        api.RegisterCollectibleBehaviorClass(ModConstants.DavitSawBehaviorName, typeof(CollectibleBehaviorDavitSaw));
        api.RegisterEntityBehaviorClass(ModConstants.SailboatDavitBehaviorName, typeof(EntityBehaviorSailboatDavit));

        api.RegisterMountable(ModConstants.CraneMountableClass, BlockEntityTimberCrane.GetMountable);
        api.RegisterMountable(ModConstants.HoistCageMountableClass, EntityHoistCage.GetMountable);

        CraneNetwork.InitializeCommon(api);
        MechanicaBoatHarmonyPatches.Acquire(api);

        CargoFixBridge.RegisterInputSuppressor(api, (player, targetEntity, _) =>
        {
            if (CraneNetworkSystem.ResolveMountedCraneHost(player.MountedOn) != null)
            {
                return true;
            }

            if (targetEntity is EntityHandCart cart)
            {
                if (cart.IsBeingPulled && cart.PullerEntityId == player.EntityId)
                {
                    return true;
                }

                ItemSlot? activeHotbar = (api as ICoreClientAPI)?.World?.Player?.InventoryManager?.ActiveHotbarSlot;
                bool handEmpty = activeHotbar == null || activeHotbar.Empty;
                if (!cart.IsBeingPulled
                    && player.Controls.CtrlKey
                    && handEmpty
                    && EntityHandCart.IsNonPocketableCargo(cart.GetCargoSlot()))
                {
                    return true;
                }
            }

            return false;
        });

        api.Logger.Notification("[{0}] Initialized on Vintage Story {1} ({2})",
            ModConstants.ModId,
            GameVersion.ShortGameVersion,
            api.Side);
    }

    public override void AssetsFinalize(ICoreAPI api)
    {
        cargoFixRuntime.AssetsFinalize(api);
    }

    public override void StartClientSide(ICoreClientAPI capi)
    {
        cargoFixRuntime.StartClientSide(capi);
        clientInputHandler = new CraneInputHandler(capi, CraneNetwork);
        clientInputHandler.Register();
        handCartInputHandler = new HandCartInputHandler(capi, CraneNetwork);
        handCartInputHandler.Register();
        divingBellHud = new HudElementDivingBell(capi);
        craneTargetHud = new HudElementCraneTarget(capi);
    }

    public override void StartServerSide(ICoreServerAPI sapi)
    {
        cargoFixRuntime.StartServerSide(sapi);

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

        sapi.Event.PlayerDisconnect += (IServerPlayer byPlayer) =>
        {
            CleanupPlayerHandCartState(sapi.World, byPlayer?.Entity);
        };

        sapi.Event.OnEntityDeath += (Entity entity, DamageSource _) =>
        {
            if (entity is EntityPlayer ep)
            {
                CleanupPlayerHandCartState(sapi.World, ep);
            }
        };

#if DEBUG
        if (string.Equals(Environment.GetEnvironmentVariable(ModConstants.SmokeTestEnvVar), ModConstants.ModId, StringComparison.OrdinalIgnoreCase))
        {
            sapi.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () =>
            {
                MechanicaSmokeTestSuite.Run(sapi);
            });
        }
#endif
    }

    private static void CleanupPlayerHandCartState(IWorldAccessor world, EntityAgent? playerEntity)
    {
        if (playerEntity == null) return;

        EntityHandCart.ClearPullerModifiers(playerEntity);

        Entity[] nearby = world.GetEntitiesAround(
            playerEntity.Pos.XYZ,
            8f,
            4f,
            e => e is EntityHandCart hc && hc.Alive && hc.PullerEntityId == playerEntity.EntityId);

        for (int i = 0; i < nearby.Length; i++)
        {
            if (nearby[i] is EntityHandCart cart)
            {
                cart.DetachPuller(true);
            }
        }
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
        handCartInputHandler?.Dispose();
        handCartInputHandler = null;
        divingBellHud?.Dispose();
        divingBellHud = null;
        craneTargetHud?.Dispose();
        craneTargetHud = null;

        MechanicaBoatHarmonyPatches.Release(loadedApi);
        cargoFixRuntime.Dispose();
        loadedApi = null;
        base.Dispose();
    }
}
