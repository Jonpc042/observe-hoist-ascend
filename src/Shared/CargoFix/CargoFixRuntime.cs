using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

/// <summary>
/// Per-ICoreAPI coordinator for the shared CargoFix runtime.
/// Handles two-phase BCL-only candidate election, process-global Harmony ref-counting,
/// dynamic AssetsFinalize behavior attachment for opt-in tweaks, networking, and clean Dispose().
/// </summary>
internal sealed class CargoFixRuntime
{
    private ICoreAPI? api;
    private string hostModId = string.Empty;
    private bool isWinner;
    private bool acquiredHarmony;
    private long barrelTickListenerId;
    private StowedContainerInputHandler? inputHandler;
    private StowedCargoContentsRenderer? contentsRenderer;

    public CargoFixElectionResult Election { get; private set; }
    public CargoFixNetwork Network { get; }
    public StowedBarrelService Barrels { get; }
    public StowedContainerAnimationService Animations { get; }
    public bool IsWinner => isWinner;

    public CargoFixRuntime()
    {
        Network = new CargoFixNetwork(this);
        Barrels = new StowedBarrelService(this);
        Animations = new StowedContainerAnimationService(this);
    }

    public void StartPre(ICoreAPI api, string hostModId, CargoFixConfig config)
    {
        this.api = api;
        this.hostModId = hostModId;

        if (!api.ObjectCache.TryGetValue(CargoFixConstants.ObjectCacheCandidatesKey, out object? rawList)
            || rawList is not List<Dictionary<string, object>> list)
        {
            list = new List<Dictionary<string, object>>();
            api.ObjectCache[CargoFixConstants.ObjectCacheCandidatesKey] = list;
        }

        var candidate = new CargoFixCandidate(
            hostModId,
            CargoFixConstants.PatchVersion,
            CargoFixConstants.ProtocolVersion,
            config.EnableStowedCrateControlFixes,
            config.EnableStowedOpenCrateContentsRender,
            config.EnableBoatableBarrels,
            config.EnableStowedContainerInfoText,
            config.EnableStowedContainerAnimations,
            config.EnableRotatableStowedCargo);

        list.Add(CargoFixElection.ToBclDictionary(candidate));
    }

    public void Start(ICoreAPI api)
    {
        this.api = api;

        var candidates = new List<CargoFixCandidate>();
        if (api.ObjectCache.TryGetValue(CargoFixConstants.ObjectCacheCandidatesKey, out object? rawList)
            && rawList is List<Dictionary<string, object>> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                candidates.Add(CargoFixElection.FromBclDictionary(list[i]));
            }
        }

        if (candidates.Count == 0)
        {
            candidates.Add(new CargoFixCandidate(
                hostModId,
                CargoFixConstants.PatchVersion,
                CargoFixConstants.ProtocolVersion,
                true,
                true,
                false,
                true,
                true,
                false));
        }

        Election = CargoFixElection.ElectWinner(candidates);
        isWinner = string.Equals(Election.WinnerModId, hostModId, StringComparison.OrdinalIgnoreCase);

        if (!isWinner)
        {
            api.Logger.Notification(
                "[{0}] Yielding CargoFix ownership to '{1}' (v{2}).",
                hostModId,
                Election.WinnerModId,
                Election.WinningPatchVersion);
            return;
        }

        api.ObjectCache[CargoFixConstants.ObjectCacheActiveRuntimeKey] = BuildActiveRuntimeMap();
        RegisterLocalInstance(api);
        api.RegisterCollectibleBehaviorClass(
            CargoFixConstants.BoatableBarrelBehaviorName,
            typeof(CollectibleBehaviorBoatableBarrel));
        Network.InitializeCommon(api);

        acquiredHarmony = CargoFixHarmonyManager.Acquire(
            CargoFixConstants.HarmonyId,
            Election.WinningPatchVersion,
            h => CargoFixHarmonyPatches.Apply(h, api.Logger));

        api.Logger.Notification(
            "[{0}] Elected CargoFix owner (v{1}, crateFixes={2}, crateRender={3}, infoText={4}, anims={5}, boatableBarrels={6}, rotatableCargo={7}).",
            hostModId,
            Election.WinningPatchVersion,
            Election.EnableStowedCrateControlFixes,
            Election.EnableStowedOpenCrateContentsRender,
            Election.EnableStowedContainerInfoText,
            Election.EnableStowedContainerAnimations,
            Election.EnableBoatableBarrels,
            Election.EnableRotatableStowedCargo);
    }

    public void AssetsFinalize(ICoreAPI api)
    {
        if (!isWinner || !Election.EnableBoatableBarrels) return;

        AttachBoatableBarrelBehavior(api);
        PatchVanillaSailboatBarrelSlots(api);
    }

    public void StartClientSide(ICoreClientAPI capi)
    {
        if (!isWinner) return;

        Animations.InitializeClient(capi);
        capi.Event.OnEntityDespawn += OnClientEntityDespawn;
        inputHandler = new StowedContainerInputHandler(capi, this);
        inputHandler.Register();
        contentsRenderer = new StowedCargoContentsRenderer(capi, this);
    }

    public void StartServerSide(ICoreServerAPI sapi)
    {
        if (!isWinner) return;

        sapi.Event.PlayerNowPlaying += OnPlayerNowPlaying;
        sapi.Event.PlayerDisconnect += OnPlayerDisconnect;
        sapi.Event.OnEntityDespawn += OnServerEntityDespawn;

        if (Election.EnableBoatableBarrels)
        {
            barrelTickListenerId = sapi.Event.RegisterGameTickListener(_ => TickLoadedCarrierBarrels(sapi), 3000);
        }
    }

    private void OnPlayerNowPlaying(IServerPlayer byPlayer)
    {
        if (isWinner && byPlayer != null)
        {
            Network.SendConfigSyncToPlayer(byPlayer, Election);
            Animations.SendOpenStatesToPlayer(byPlayer);
        }
    }

    public void ApplyServerSyncedConfig(CargoFixConfigSyncPacket packet)
    {
        if (!isWinner || api is not ICoreClientAPI || packet == null) return;

        Election = CargoFixElection.ApplyServerSync(
            Election,
            packet.EnableStowedCrateControlFixes,
            packet.EnableBoatableBarrels,
            packet.EnableRotatableStowedCargo);

        if (api.ObjectCache.TryGetValue(CargoFixConstants.ObjectCacheActiveRuntimeKey, out object? rawMap)
            && rawMap is Dictionary<string, object> map)
        {
            map["enableCrateFixes"] = Election.EnableStowedCrateControlFixes;
            map["enableBoatableBarrels"] = Election.EnableBoatableBarrels;
            map["enableRotatableStowedCargo"] = Election.EnableRotatableStowedCargo;
        }

        if (Election.EnableBoatableBarrels)
        {
            AttachBoatableBarrelBehavior(api);
            PatchVanillaSailboatBarrelSlots(api);
        }

        api.Logger.Notification(
            "[{0}] Applied server CargoFix config sync (crateFixes={1}, boatableBarrels={2}, rotatableCargo={3}).",
            hostModId,
            Election.EnableStowedCrateControlFixes,
            Election.EnableBoatableBarrels,
            Election.EnableRotatableStowedCargo);
    }

    private void OnPlayerDisconnect(IServerPlayer byPlayer)
    {
        if (byPlayer == null) return;

        Animations.OnServerPlayerDisconnect(byPlayer.PlayerUID);
        if (Election.EnableBoatableBarrels)
        {
            Barrels.CloseSessionsForPlayer(byPlayer);
        }
    }

    private void OnClientEntityDespawn(Entity entity, EntityDespawnData despawn)
    {
        Animations.OnClientEntityDespawn(entity);
    }

    private void OnServerEntityDespawn(Entity entity, EntityDespawnData despawn)
    {
        Animations.OnServerEntityDespawn(entity);
    }

    private void TickLoadedCarrierBarrels(ICoreServerAPI sapi)
    {
        if (sapi.World?.LoadedEntities == null) return;
        foreach (Entity entity in sapi.World.LoadedEntities.Values)
        {
            if (entity == null || !entity.Alive || entity is EntityPlayer) continue;
            if (!entity.HasBehavior<EntityBehaviorAttachable>()) continue;
            Barrels.TickVehicleBarrels(entity);
        }
    }

    private void AttachBoatableBarrelBehavior(ICoreAPI api)
    {
        Block? barrel = api.World?.GetBlock(new AssetLocation("game:barrel"));
        if (barrel == null || barrel.Id == 0)
        {
            api.Logger.Warning("[{0}] Could not locate game:barrel to attach BoatableBarrel behavior.", hostModId);
            return;
        }

        for (int i = 0; i < barrel.CollectibleBehaviors.Length; i++)
        {
            if (barrel.CollectibleBehaviors[i] is CollectibleBehaviorBoatableBarrel)
            {
                return;
            }
        }

        var bh = new CollectibleBehaviorBoatableBarrel(barrel, this);
        bh.Initialize(new JsonObject(new JObject()));
        bh.OnLoaded(api);
        barrel.CollectibleBehaviors = barrel.CollectibleBehaviors.Append(bh);
    }

    private void PatchVanillaSailboatBarrelSlots(ICoreAPI api)
    {
        if (api.World?.EntityTypes == null) return;

        int patchedCount = 0;
        foreach (EntityProperties props in api.World.EntityTypes)
        {
            if (props?.Code == null) continue;
            if (props.Code.Domain != "game" || !props.Code.Path.StartsWith("boat-sailed", StringComparison.Ordinal))
            {
                continue;
            }

            bool modified = false;
            modified |= AddBarrelCategoryToSidedBehaviors(props.Server?.BehaviorsAsJsonObj);
            modified |= AddBarrelCategoryToSidedBehaviors(props.Client?.BehaviorsAsJsonObj);
            if (modified) patchedCount++;
        }

        api.Logger.Notification("[{0}] Configured BoatableBarrel Cargo Slots on {1} boat-sailed entity variant(s).", hostModId, patchedCount);
    }

    private static bool AddBarrelCategoryToSidedBehaviors(JsonObject[]? behaviors)
    {
        if (behaviors == null) return false;
        bool modified = false;

        for (int i = 0; i < behaviors.Length; i++)
        {
            string? code = behaviors[i]["code"].AsString();
            if (code != "rideableaccessories" && code != "attachable") continue;

            if (behaviors[i].Token?["wearableSlots"] is not JArray slotsArr) continue;

            for (int si = 0; si < slotsArr.Count; si++)
            {
                if (slotsArr[si] is not JObject slotObj) continue;
                if (slotObj["forCategoryCodes"] is not JArray cats) continue;

                bool supportsCrateOrChest = false;
                bool alreadyHasBarrel = false;
                for (int ci = 0; ci < cats.Count; ci++)
                {
                    string? cat = cats[ci]?.Value<string>();
                    if (cat == "crate" || cat == "chest") supportsCrateOrChest = true;
                    if (cat == "barrel") alreadyHasBarrel = true;
                }

                if (supportsCrateOrChest && !alreadyHasBarrel)
                {
                    cats.Add("barrel");
                    modified = true;
                }
            }
        }

        return modified;
    }

    private Dictionary<string, object> BuildActiveRuntimeMap()
    {
        return new Dictionary<string, object>
        {
            ["winnerModId"] = Election.WinnerModId,
            ["patchVersion"] = Election.WinningPatchVersion,
            ["protocolVersion"] = Election.WinningProtocolVersion,
            ["enableCrateFixes"] = Election.EnableStowedCrateControlFixes,
            ["enableCrateRender"] = Election.EnableStowedOpenCrateContentsRender,
            ["enableBoatableBarrels"] = Election.EnableBoatableBarrels,
            ["enableContainerInfoText"] = Election.EnableStowedContainerInfoText,
            ["enableContainerAnimations"] = Election.EnableStowedContainerAnimations,
            ["enableRotatableStowedCargo"] = Election.EnableRotatableStowedCargo,
            ["isCrateStackEmpty"] = new System.Func<ItemStack?, bool>(StowedCrateService.IsCrateStackEmpty),
            ["tryTransferCrateItems"] = new System.Func<ICoreServerAPI, Entity, int, ItemSlot?, IPlayer?, bool, bool, ItemSlot?, bool>(StowedCrateService.TryTransferCrateItems),
            ["tryGetStowedInteractionHelp"] = new System.Func<IClientWorldAccessor, ItemSlot, bool, WorldInteraction[]?>((w, s, inc) =>
                StowedCrateService.TryGetStowedInteractionHelp(w, s, inc, Election.EnableBoatableBarrels)),
            ["closeBarrelSessions"] = new System.Func<IWorldAccessor?, Entity?, int, bool>((w, e, idx) =>
            {
                Barrels.CloseSessionsForSlot(w, e, idx);
                return true;
            }),
            ["tickBarrelSlot"] = new System.Func<IWorldAccessor, Entity, int, ItemSlot, bool, bool>((w, e, idx, slot, save) =>
                Barrels.TickBarrelSlot(w, e, idx, slot, save)),
            ["hasBarrelContentsOrSealed"] = new System.Func<ItemStack?, bool>(CollectibleBehaviorBoatableBarrel.HasStoredContentsOrSealed),
            ["appendBarrelInfoText"] = new Action<ICoreAPI?, IWorldAccessor?, ItemStack?, StringBuilder>(StowedBarrelService.AppendBarrelInfoText),
            ["getBarrelTreeBytes"] = new System.Func<ItemStack?, byte[]?>(StowedBarrelService.GetBarrelTreeBytes),
            ["ejectStowedBarrelOnDeath"] = new Action<IWorldAccessor, ItemSlot, Entity>(StowedBarrelService.EjectStowedBarrelOnCarrierDeath),
            ["saveBarrelTreeToStack"] = new Action<ItemStack, byte[], bool>((stack, bytes, isSealed) =>
            {
                stack.Attributes.SetBytes(CargoFixConstants.BarrelTreeAttributeKey, bytes);
                stack.Attributes.RemoveAttribute(CargoFixConstants.LegacyBarrelTreeAttributeKey);
                stack.Attributes.SetBool("sealed", isSealed);
            }),
            ["tryHandleBarrelLiquidWithSlot"] = new System.Func<ICoreServerAPI, Entity, int, ItemSlot?, EntityAgent, IPlayer?, bool, bool, bool>(
                (sapi, ent, idx, hotbar, agent, plr, shift, ctrl) =>
                    Barrels.TryHandleLiquidWithSlot(sapi, ent, idx, hotbar, agent, plr, shift, ctrl)),
            ["tickVehicleBarrels"] = new Action<Entity>(Barrels.TickVehicleBarrels),
            ["sendStowedCrateInteract"] = new Action<long, int, bool, bool>((entityId, slotIdx, put, bulk) =>
                Network.SendStowedCrateInteractToServer(new StowedCrateInteractPacket
                {
                    EntityId = entityId,
                    SlotIndex = slotIdx,
                    Put = put,
                    Bulk = bulk
                }))
        };
    }

    public static bool TryGetActiveElection(ICoreAPI? api, out CargoFixElectionResult election)
    {
        election = default;
        if (api?.ObjectCache == null) return false;
        if (!api.ObjectCache.TryGetValue(CargoFixConstants.ObjectCacheActiveRuntimeKey, out object? obj)
            || obj is not Dictionary<string, object> map)
        {
            return false;
        }

        string winner = map.TryGetValue("winnerModId", out object? w) && w is string ws ? ws : string.Empty;
        int patchVer = map.TryGetValue("patchVersion", out object? pv) && pv is int pvi ? pvi : 0;
        int protoVer = map.TryGetValue("protocolVersion", out object? pr) && pr is int pri ? pri : 1;
        bool crateFix = map.TryGetValue("enableCrateFixes", out object? cf) && cf is bool cfb && cfb;
        bool crateRender = map.TryGetValue("enableCrateRender", out object? cr) && cr is bool crb && crb;
        bool barrels = map.TryGetValue("enableBoatableBarrels", out object? bb) && bb is bool bbb && bbb;
        bool infoText = !map.TryGetValue("enableContainerInfoText", out object? it) || (it is bool itb && itb);
        bool animations = !map.TryGetValue("enableContainerAnimations", out object? ca) || (ca is bool cab && cab);
        bool rotatableCargo = map.TryGetValue("enableRotatableStowedCargo", out object? rc) && rc is bool rcb && rcb;

        election = new CargoFixElectionResult(winner, patchVer, protoVer, crateFix, crateRender, barrels, infoText, animations, rotatableCargo);
        return true;
    }

    public static CargoFixRuntime? GetActiveRuntime(ICoreAPI? api)
    {
        // Note: Only returns the CargoFixRuntime instance compiled in THIS assembly if it was the winner.
        // Cross-assembly callers use the BCL delegates in ObjectCacheActiveRuntimeKey.
        if (api?.ObjectCache == null) return null;
        if (api.ObjectCache.TryGetValue("oha.cargofix.instance." + typeof(CargoFixRuntime).Namespace, out object? obj))
        {
            return obj as CargoFixRuntime;
        }
        return null;
    }

    public void RegisterLocalInstance(ICoreAPI api)
    {
        if (isWinner)
        {
            api.ObjectCache["oha.cargofix.instance." + typeof(CargoFixRuntime).Namespace] = this;
        }
    }

    public void Dispose()
    {
        inputHandler?.Dispose();
        inputHandler = null;
        contentsRenderer?.Dispose();
        contentsRenderer = null;

        if (api is ICoreClientAPI capi && isWinner)
        {
            capi.Event.OnEntityDespawn -= OnClientEntityDespawn;
        }

        if (api is ICoreServerAPI sapi)
        {
            if (barrelTickListenerId != 0)
            {
                sapi.Event.UnregisterGameTickListener(barrelTickListenerId);
                barrelTickListenerId = 0;
            }
            if (isWinner)
            {
                sapi.Event.PlayerNowPlaying -= OnPlayerNowPlaying;
                sapi.Event.PlayerDisconnect -= OnPlayerDisconnect;
                sapi.Event.OnEntityDespawn -= OnServerEntityDespawn;
            }
        }

        Animations.ClearAll();
        Barrels.ClearAllSessions();

        if (isWinner && api != null)
        {
            api.ObjectCache.Remove(CargoFixConstants.ObjectCacheActiveRuntimeKey);
            api.ObjectCache.Remove("oha.cargofix.instance." + typeof(CargoFixRuntime).Namespace);
        }

        if (acquiredHarmony)
        {
            CargoFixHarmonyManager.Release(CargoFixConstants.HarmonyId);
            acquiredHarmony = false;
        }

        isWinner = false;
        api = null;
    }
}
