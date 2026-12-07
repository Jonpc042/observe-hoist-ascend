using System;
using System.IO;
using System.Text;
using Mechanica.Blocks;
using Mechanica.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Mechanica.Entities;

/// <summary>
/// Persistent rideable hoist chassis shared by the Phase M2a Mineshaft Elevator Cage
/// and the Phase M2b Tier 1 Diving Bell. Implements IMountable and IMountableSeat with
/// standing EnumMountAngleMode.Unaffected and unblocked combat/tool mouse controls.
/// </summary>
public class EntityHoistCage : Entity, IMountable, IMountableSeat
{
    private const double FloorStandOffsetY = 0.14;
    private static readonly Vec3f StandingEyeOffset = new(0f, 1.58f, 0f);
    private static readonly AssetLocation SoundGlueRepair = new("game:sounds/player/gluerepair");
    private static readonly AssetLocation SoundSealComplete = new("game:sounds/player/seal");
    private static readonly AssetLocation SoundWaterBubble = new("game:sounds/effect/water-fill");
    private static readonly AssetLocation SoundAirHiss = new("game:sounds/effect/extinguish1");
    private static readonly AssetLocation SoundWoodHit = new("game:sounds/block/wood-tool");
    private static readonly AssetLocation SoundMetalHit = new("game:sounds/block/heavymetal-hit");

    private readonly EntityControls controls = new();
    private readonly EntityPos seatPos = new();

    private long mountedByEntityId;
    private string? mountedByPlayerUid;
    private long lastDismantleHitMs;
    private float serverBellAccum;
    private float leakAlertCooldown;
    private float periodicBubbleCooldown;
    private bool entityDespawning;

    public DivingBellAirState AirState { get; } = new();
    public EntityAgent? MountedBy { get; private set; }
    public sbyte SoloClimbDir { get; set; }

    public bool IsDivingBell => Code?.Path?.EndsWith("-divingbell", StringComparison.Ordinal) == true;

    public bool IsAttachedToCrane => WatchedAttributes.GetBool("craneAttached", false);

    public CraneHostId AttachedCraneHost => new CraneHostId[]
    {
        CraneHostId.FromTreeAttributes(WatchedAttributes)
    }[0];

    public BlockPos AttachedCranePos => AttachedCraneHost.ToBlockPos();

    public override bool ApplyGravity => false;
    public override bool IsInteractable => true;
    public override bool IsCreature => true;

    // IMountable & IMountableSeat
    public IMountableSeat[] Seats => new IMountableSeat[] { this };
    public EntityPos Position => SeatPosition;
    public double StepPitch => 0.0;
    public Entity? Controller => MountedBy;
    public Entity? OnEntity => this;
    public EntityControls? ControllingControls => MountedBy != null ? controls : null;
    public Entity? Entity => this;
    public Entity? Passenger => MountedBy;
    public IMountable MountSupplier => this;
    public bool CanControl => true;
    public EnumMountAngleMode AngleMode => EnumMountAngleMode.Unaffected;
    public AnimationMetaData? SuggestedAnimation => null;
    public bool SkipIdleAnimation => false;
    public float FpHandPitchFollow => 1f;
    Vec3f IMountableSeat.LocalEyePos => StandingEyeOffset;
    public Matrixf? RenderTransform => null;
    public EntityControls Controls => controls;
    public string SeatId { get => "hoist-floor-0"; set { } }
    public SeatConfig? Config { get => null; set { } }
    public long PassengerEntityIdForInit { get => mountedByEntityId; set => mountedByEntityId = value; }
    public bool DoTeleportOnUnmount { get; set; } = true;

    public EntityPos SeatPosition
    {
        get
        {
            seatPos.SetFrom(Pos);
            seatPos.Y += FloorStandOffsetY;
            return seatPos;
        }
    }

    public static IMountableSeat? GetMountable(IWorldAccessor world, TreeAttribute tree)
    {
        long id = tree.GetLong("entityId", 0);
        return id != 0 ? world.GetEntityById(id) as EntityHoistCage : null;
    }

    public override void Initialize(EntityProperties properties, ICoreAPI api, long InChunkIndex3d)
    {
        base.Initialize(properties, api, InChunkIndex3d);

        controls.OnAction = OnSeatControls;

        if (!WatchedAttributes.HasAttribute("bellAirSeconds"))
        {
            SyncBellWatchedAttributes(false);
        }
        else if (IsDivingBell)
        {
            AirState.FromTreeAttributes(WatchedAttributes);
        }

        if (MountedBy == null && (mountedByEntityId != 0 || mountedByPlayerUid != null))
        {
            EntityAgent? candidate = mountedByPlayerUid != null
                ? api.World.PlayerByUid(mountedByPlayerUid)?.Entity
                : api.World.GetEntityById(mountedByEntityId) as EntityAgent;

            if (candidate?.SidedProperties != null)
            {
                candidate.TryMount(this);
            }
        }
    }

    public override bool CanCollect(Entity byEntity) => false;

    public bool AnyMounted() => MountedBy != null;

    public BlockEntityTimberCrane? GetAttachedCrane()
    {
        return GetAttachedCraneHost() as BlockEntityTimberCrane;
    }

    public ICraneHost? GetAttachedCraneHost()
    {
        if (!IsAttachedToCrane || World == null) return null;
        CraneHostId hostId = AttachedCraneHost;
        if (hostId.Kind == CraneHostKind.Block && World.BlockAccessor != null)
        {
            return World.BlockAccessor.GetBlockEntity(hostId.ToBlockPos()) as ICraneHost;
        }
        if (hostId.Kind == CraneHostKind.EntitySlot)
        {
            Entity? boat = World.GetEntityById(hostId.EntityId);
            if (boat != null)
            {
                foreach (var bh in boat.SidedProperties.Behaviors)
                {
                    if (bh is ISailboatDavitHostProvider provider)
                    {
                        return provider.GetDavitHost(hostId.SlotIndex);
                    }
                }
            }
        }
        return null;
    }

    public void AttachToCrane(BlockPos cranePos)
    {
        AttachToCrane(CraneHostId.ForBlock(cranePos));
    }

    public void AttachToCrane(CraneHostId hostId)
    {
        WatchedAttributes.SetBool("craneAttached", true);
        hostId.ToTreeAttributes(WatchedAttributes);
        SoloClimbDir = 0;
    }

    public void DetachFromCrane()
    {
        WatchedAttributes.SetBool("craneAttached", false);
        WatchedAttributes.SetInt("craneHostKind", (int)CraneHostKind.Block);
        WatchedAttributes.SetLong("craneEntityId", 0);
        WatchedAttributes.SetInt("craneSlotIndex", -1);
        SoloClimbDir = 0;
    }

    public void SyncFromCraneServer(double hookX, double hookY, double hookZ, float worldYaw)
    {
        double cageY = CraneKinematics.ComputeLatchedCageBottomY(hookY);
        Pos.SetPos(hookX, cageY, hookZ);
        Pos.Yaw = worldYaw;

        if (MountedBy != null)
        {
            MountedBy.Pos.SetPos(hookX, cageY + FloorStandOffsetY, hookZ);
        }

        AfterPhysicsTick?.Invoke();
    }

    public void SyncFromCraneClient(double hookX, double hookY, double hookZ, float worldYaw)
    {
        double cageY = CraneKinematics.ComputeLatchedCageBottomY(hookY);
        Pos.SetPos(hookX, cageY, hookZ);
        Pos.Yaw = worldYaw;
        AfterPhysicsTick?.Invoke();
    }

    public override void OnReceivedServerPos(bool isTeleport)
    {
        if (!IsAttachedToCrane)
        {
            base.OnReceivedServerPos(isTeleport);
            AfterPhysicsTick?.Invoke();
        }
    }

    public override void OnGameTick(float dt)
    {
        base.OnGameTick(dt);
        AfterPhysicsTick?.Invoke();

        if (World?.Side != EnumAppSide.Server || !Alive) return;

        if (MountedBy != null && (!MountedBy.Alive || MountedBy.MountedOn != this))
        {
            MountedBy = null;
            mountedByEntityId = 0;
            mountedByPlayerUid = null;
            SoloClimbDir = 0;
        }

        if (IsDivingBell)
        {
            bool didLiveLungRefill = false;
            if (MountedBy != null && MountedBy.Alive && AirState.IsSealed && AirState.AirSeconds > 0f && IsBellSubmerged())
            {
                var breathe = MountedBy.GetBehavior<EntityBehaviorBreathe>();
                if (breathe != null && breathe.Oxygen < breathe.MaxOxygen - 50f)
                {
                    didLiveLungRefill = true;
                    breathe.HasAir = false;
                    // +1.0x/sec offsets vanilla drain while HasAir=false, yielding 10x/sec net surface-rate refill
                    float rateAdjustedDt = dt * ((CraneConfig.DivingBellLungRefillRateSecPerSec + 1.0f) / CraneConfig.DivingBellLungRefillRateSecPerSec);
                    float transferred = AirState.ConsumeAirForLungRefill(
                        breathe.Oxygen,
                        breathe.MaxOxygen,
                        rateAdjustedDt,
                        out float newOxygen,
                        out DivingBellWarningLevel? crossed);

                    if (transferred > 0f)
                    {
                        breathe.Oxygen = newOxygen;
                    }

                    if (newOxygen >= breathe.MaxOxygen - 50f && AirState.AirSeconds > 0f)
                    {
                        breathe.Oxygen = breathe.MaxOxygen;
                        breathe.HasAir = true;
                    }

                    if (crossed.HasValue)
                    {
                        EmitWarningAlert(crossed.Value, (MountedBy as EntityPlayer)?.Player as IServerPlayer);
                    }

                    SyncBellWatchedAttributes(true);
                }
            }

            if (!didLiveLungRefill)
            {
                serverBellAccum += dt;
                if (serverBellAccum >= 0.5f)
                {
                    float stepDt = serverBellAccum;
                    serverBellAccum = 0f;
                    StepDivingBellServer(stepDt);
                }
            }
        }
    }

    /// <summary>
    /// Conservation of air: smoothly transfers depleted occupant lung oxygen from the sealed diving bell's air pocket.
    /// </summary>
    private float ReplenishRiderOxygenWithConservation(EntityAgent rider, float dt)
    {
        var breathe = rider.GetBehavior<EntityBehaviorBreathe>();
        if (breathe == null) return 0f;

        if (!IsDivingBell || !AirState.IsSealed || AirState.AirSeconds <= 0f)
        {
            if (IsBellSubmerged())
            {
                breathe.HasAir = false;
            }
            return 0f;
        }

        float transferredSec = 0f;
        if (breathe.Oxygen < breathe.MaxOxygen - 50f)
        {
            transferredSec = AirState.ConsumeAirForLungRefill(
                breathe.Oxygen,
                breathe.MaxOxygen,
                dt,
                out float newOxygen,
                out DivingBellWarningLevel? crossed);

            if (transferredSec > 0f)
            {
                breathe.Oxygen = newOxygen;
            }

            if (crossed.HasValue)
            {
                EmitWarningAlert(crossed.Value, (MountedBy as EntityPlayer)?.Player as IServerPlayer);
            }

            breathe.HasAir = newOxygen >= breathe.MaxOxygen - 50f && AirState.AirSeconds > 0f;
        }
        else
        {
            breathe.Oxygen = breathe.MaxOxygen;
            breathe.HasAir = AirState.AirSeconds > 0f;
        }

        return transferredSec;
    }

    /// <summary>
    /// Advances diving bell air consumption/refill, protects sealed riders via smooth lung-routed conservation of air,
    /// triggers 30% / 10% / 0% warnings, and syncs WatchedAttributes.
    /// </summary>
    public DivingBellTickResult StepDivingBellServer(float dt)
    {
        if (!IsDivingBell || World == null)
        {
            return default;
        }

        bool isSubmerged = IsBellSubmerged();
        int occupantCount = MountedBy != null && MountedBy.Alive ? 1 : 0;
        float prevAir = AirState.AirSeconds;

        DivingBellTickResult result = AirState.Step(dt, isSubmerged, occupantCount);

        if (leakAlertCooldown > 0f) leakAlertCooldown = Math.Max(0f, leakAlertCooldown - dt);
        if (periodicBubbleCooldown > 0f) periodicBubbleCooldown = Math.Max(0f, periodicBubbleCooldown - dt);

        IServerPlayer? riderPlayer = (MountedBy as EntityPlayer)?.Player as IServerPlayer;

        if (result.LeakingUnsealed && leakAlertCooldown <= 0f)
        {
            leakAlertCooldown = 3.5f;
            World.PlaySoundAt(SoundWaterBubble, this, null, true, 12f, 0.8f);
            riderPlayer?.SendIngameError("divingbell-unsealed", Lang.Get(ModConstants.ModId + ":divingbell-error-unsealed"));
        }

        if (result.NewlyCrossedWarning.HasValue)
        {
            EmitWarningAlert(result.NewlyCrossedWarning.Value, riderPlayer);
        }
        else if (isSubmerged && occupantCount > 0 && AirState.IsSealed && AirState.AirSeconds > 0f && periodicBubbleCooldown <= 0f)
        {
            if (AirState.LastTriggeredWarning == DivingBellWarningLevel.Critical10)
            {
                World.PlaySoundAt(SoundAirHiss, this, null, true, 10f, 0.45f);
                periodicBubbleCooldown = 2.5f;
            }
            else if (AirState.LastTriggeredWarning == DivingBellWarningLevel.Low30)
            {
                World.PlaySoundAt(SoundWaterBubble, this, null, true, 10f, 0.4f);
                periodicBubbleCooldown = 6.0f;
            }
        }

        if (MountedBy != null && MountedBy.Alive && isSubmerged)
        {
            if (result.ProtectsRider)
            {
                ReplenishRiderOxygenWithConservation(MountedBy, dt);
                result = result with { ProtectsRider = AirState.AirSeconds > 0f };
            }
            else
            {
                var breathe = MountedBy.GetBehavior<EntityBehaviorBreathe>();
                if (breathe != null) breathe.HasAir = false;
            }
        }

        if (Math.Abs(AirState.AirSeconds - prevAir) > 0.05f
            || result.NewlyCrossedWarning.HasValue
            || result.Refilled
            || WatchedAttributes.GetBool("bellSubmerged", false) != isSubmerged)
        {
            SyncBellWatchedAttributes(isSubmerged);
        }

        return result;
    }

    private void EmitWarningAlert(DivingBellWarningLevel level, IServerPlayer? riderPlayer)
    {
        if (World == null) return;

        switch (level)
        {
            case DivingBellWarningLevel.Low30:
                World.PlaySoundAt(SoundWaterBubble, this, null, true, 12f, 0.7f);
                World.PlaySoundAt(SoundAirHiss, this, null, true, 10f, 0.45f);
                riderPlayer?.SendIngameError("divingbell-warn-30", Lang.Get(ModConstants.ModId + ":divingbell-warn-30"));
                periodicBubbleCooldown = 6.0f;
                break;

            case DivingBellWarningLevel.Critical10:
                World.PlaySoundAt(SoundAirHiss, this, null, true, 12f, 0.75f);
                World.PlaySoundAt(SoundWaterBubble, this, null, true, 12f, 0.85f);
                riderPlayer?.SendIngameError("divingbell-warn-10", Lang.Get(ModConstants.ModId + ":divingbell-warn-10"));
                periodicBubbleCooldown = 2.5f;
                break;

            case DivingBellWarningLevel.Depleted:
                World.PlaySoundAt(SoundWaterBubble, this, null, true, 12f, 1.0f);
                riderPlayer?.SendIngameError("divingbell-warn-0", Lang.Get(ModConstants.ModId + ":divingbell-warn-0"));
                break;
        }
    }

    public bool IsBellSubmerged()
    {
        if (World?.BlockAccessor == null) return false;

        var probePos = new BlockPos(
            (int)Math.Floor(Pos.X),
            (int)Math.Floor(Pos.InternalY + 1.4),
            (int)Math.Floor(Pos.Z),
            Pos.Dimension);

        if (!World.BlockAccessor.IsValidPos(probePos)) return false;

        Block fluidBlock = World.BlockAccessor.GetBlock(probePos, BlockLayersAccess.FluidOrSolid);
        return fluidBlock != null && fluidBlock.IsLiquid();
    }

    public override void OnInteract(EntityAgent byEntity, ItemSlot itemslot, Vec3d hitPosition, EnumInteractMode mode)
    {
        if (!Alive || byEntity == null || !byEntity.Alive || World == null)
        {
            return;
        }

        if (mode == EnumInteractMode.Attack)
        {
            HandlePlayerAttackDismantle(byEntity);
            return;
        }

        if (mode != EnumInteractMode.Interact)
        {
            return;
        }

        if (IsDivingBell && !AirState.IsSealed && itemslot != null && !itemslot.Empty)
        {
            if (TryInspectPitchGlue(World, itemslot, out bool isHot))
            {
                if (IsAttachedToCrane)
                {
                    if (byEntity is EntityPlayer epSusp && epSusp.Player is IServerPlayer spSusp)
                    {
                        spSusp.SendIngameError("hoist-attached-caulk", Lang.Get(ModConstants.ModId + ":hoist-error-attached-break"));
                    }
                    else if (World.Api is ICoreClientAPI capiSusp)
                    {
                        capiSusp.TriggerIngameError(this, "hoist-attached-caulk", Lang.Get(ModConstants.ModId + ":hoist-error-attached-break"));
                    }
                    return;
                }

                if (!isHot)
                {
                    if (byEntity is EntityPlayer epCold && epCold.Player is IServerPlayer spCold)
                    {
                        spCold.SendIngameError("divingbell-pitch-cold", Lang.Get(ModConstants.ModId + ":divingbell-error-pitchcold"));
                    }
                    else if (World.Api is ICoreClientAPI capiCold)
                    {
                        capiCold.TriggerIngameError(this, "divingbell-pitch-cold", Lang.Get(ModConstants.ModId + ":divingbell-error-pitchcold"));
                    }
                    return;
                }

                if (World.Side == EnumAppSide.Server)
                {
                    ApplyPitchSeal(byEntity, itemslot);
                }
                return;
            }
        }

        if (byEntity.Controls.ShiftKey && (itemslot == null || itemslot.Empty))
        {
            if (!IsDivingBell)
            {
                TryQuickLosslessDisassemble(byEntity);
            }
            return;
        }

        if (byEntity.MountedOn != this && CanMount(byEntity))
        {
            bool mounted = byEntity.TryMount(this);
            if (!mounted && World.Api is ICoreClientAPI capi)
            {
                capi.TriggerIngameError(this, "hoist-occupied", Lang.Get(ModConstants.ModId + ":hoist-error-occupied"));
            }
        }
    }

    /// <summary>
    /// Checks whether the held slot contains vanilla pitch glue (either in a meal container,
    /// liquid container like a bucket, or a raw liquid item stack) and whether it is hot.
    /// </summary>
    public static bool TryInspectPitchGlue(IWorldAccessor world, ItemSlot slot, out bool isHot)
    {
        isHot = false;
        if (slot == null || slot.Empty || slot.Itemstack?.Collectible == null) return false;

        ItemStack stack = slot.Itemstack;
        if (stack.Collectible is IBlockMealContainer mc)
        {
            ItemStack[] contents = mc.GetNonEmptyContents(world, stack);
            if (contents != null)
            {
                for (int i = 0; i < contents.Length; i++)
                {
                    ItemStack? content = contents[i];
                    if (content?.Collectible?.Code == null) continue;
                    if (MatchesPitchCode(content.Collectible.Code.Path, out isHot))
                    {
                        return mc.GetQuantityServings(world, stack) >= 0.99f;
                    }
                }
            }

            string? recipeCode = mc.GetRecipeCode(world, stack);
            if (!string.IsNullOrEmpty(recipeCode) && MatchesPitchCode(recipeCode, out isHot))
            {
                return mc.GetQuantityServings(world, stack) >= 0.99f;
            }
        }

        if (stack.Collectible is BlockLiquidContainerBase liquidContainer)
        {
            ItemStack? content = liquidContainer.GetContent(stack);
            if (content?.Collectible?.Code != null
                && content.StackSize >= 100
                && MatchesPitchCode(content.Collectible.Code.Path, out isHot))
            {
                return true;
            }
        }

        if (stack.Collectible.Code != null && MatchesPitchCode(stack.Collectible.Code.Path, out isHot))
        {
            return true;
        }

        return false;
    }

    private static bool MatchesPitchCode(string pathOrCode, out bool isHot)
    {
        if (pathOrCode.EndsWith("glueportion-pitch-hot", StringComparison.Ordinal))
        {
            isHot = true;
            return true;
        }

        if (pathOrCode.EndsWith("glueportion-pitch-cold", StringComparison.Ordinal))
        {
            isHot = false;
            return true;
        }

        isHot = false;
        return false;
    }

    /// <summary>
    /// Applies one serving of hot pitch glue from <paramref name="slot"/> to caulk the diving bell seams.
    /// Exposed publicly for server-side smoke verification.
    /// </summary>
    public bool ApplyPitchSeal(EntityAgent byEntity, ItemSlot slot)
    {
        if (World == null || World.Side != EnumAppSide.Server || !IsDivingBell || AirState.IsSealed || IsAttachedToCrane)
        {
            return false;
        }

        if (!TryInspectPitchGlue(World, slot, out bool isHot) || !isHot)
        {
            return false;
        }

        IPlayer? player = (byEntity as EntityPlayer)?.Player;
        bool isCreative = player?.WorldData?.CurrentGameMode == EnumGameMode.Creative;

        if (!isCreative)
        {
            ItemStack? stack = slot.Itemstack;
            if (stack == null) return false;

            if (stack.Collectible is IBlockMealContainer mc)
            {
                float servingsLeft = mc.GetQuantityServings(World, stack) - 1f;
                mc.SetQuantityServings(World, stack, servingsLeft);
                if (servingsLeft <= 0.001f)
                {
                    string? emptyCode = stack.Collectible.Attributes?["emptiedBlockCode"]?.AsString();
                    if (!string.IsNullOrEmpty(emptyCode))
                    {
                        Block? emptyPot = World.GetBlock(new AssetLocation(emptyCode));
                        if (emptyPot != null)
                        {
                            slot.Itemstack = new ItemStack(emptyPot);
                        }
                    }
                }
                slot.MarkDirty();
            }
            else if (stack.Collectible is BlockLiquidContainerBase liquidContainer)
            {
                liquidContainer.TryTakeContent(stack, 100);
                slot.MarkDirty();
            }
            else
            {
                slot.TakeOut(1);
                slot.MarkDirty();
            }
        }

        float stepAmount = (1f / CraneConfig.DivingBellSealsRequired) + 0.0001f;
        if (!AirState.ApplySealProgress(stepAmount))
        {
            return false;
        }

        SyncBellWatchedAttributes(IsBellSubmerged());

        World.PlaySoundAt(SoundGlueRepair, this, null, true, 10f, 1f);
        if (AirState.IsSealed)
        {
            World.PlaySoundAt(SoundSealComplete, this, null, true, 10f, 0.9f);
        }

        if (player is IServerPlayer splr)
        {
            if (AirState.IsSealed)
            {
                splr.SendLocalisedMessage(GlobalConstants.GeneralChatGroup, ModConstants.ModId + ":divingbell-caulk-sealed");
            }
            else
            {
                int pct = (int)MathF.Round(AirState.SealProgress * 100f);
                splr.SendLocalisedMessage(GlobalConstants.GeneralChatGroup, ModConstants.ModId + ":divingbell-caulk-progress", pct);
            }
        }

        return true;
    }

    public override bool ReceiveDamage(DamageSource damageSource, float damage)
    {
        if (World == null || !Alive) return false;
        if (damageSource?.SourceEntity is not EntityPlayer byPlayer) return false;

        return HandlePlayerAttackDismantle(byPlayer);
    }

    /// <summary>
    /// Handles player left-click / attack dismantling.
    /// Creative breaks immediately (dropping nothing and clearing any crane latch);
    /// Survival requires unlatching from the crane first and breaks in 3 hits, dropping its item.
    /// </summary>
    public bool HandlePlayerAttackDismantle(EntityAgent byEntity)
    {
        if (World == null || !Alive) return false;
        if (byEntity is not EntityPlayer byPlayer) return false;

        IPlayer? player = byPlayer.Player;
        if (player != null && !World.Claims.TryAccess(player, Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak))
        {
            return false;
        }

        if (AnyMounted())
        {
            if (World.Side == EnumAppSide.Server)
            {
                World.PlaySoundAt(IsDivingBell ? SoundMetalHit : SoundWoodHit, this, null, true, 10f, 0.5f);
                (player as IServerPlayer)?.SendIngameError("hoist-occupied-break", Lang.Get(ModConstants.ModId + ":hoist-error-occupied-break"));
            }
            return false;
        }

        bool isCreative = player?.WorldData?.CurrentGameMode == EnumGameMode.Creative;
        if (!isCreative && IsAttachedToCrane)
        {
            if (World.Side == EnumAppSide.Server)
            {
                World.PlaySoundAt(IsDivingBell ? SoundMetalHit : SoundWoodHit, this, null, true, 10f, 0.5f);
                (player as IServerPlayer)?.SendIngameError("hoist-attached-break", Lang.Get(ModConstants.ModId + ":hoist-error-attached-break"));
            }
            return false;
        }

        long nowMs = World.ElapsedMilliseconds;
        if (!isCreative && nowMs - lastDismantleHitMs < 250)
        {
            return false;
        }
        lastDismantleHitMs = nowMs;

        if (World.Side != EnumAppSide.Server)
        {
            return true;
        }

        World.PlaySoundAt(IsDivingBell ? SoundMetalHit : SoundWoodHit, this, null, true, 12f, 0.85f);

        if (isCreative)
        {
            GetAttachedCraneHost()?.ClearLatchedEntity(EntityId);
            DetachFromCrane();
            Die(EnumDespawnReason.Removed);
            return true;
        }

        if (World.Side == EnumAppSide.Server)
        {
            string hintKey = IsDivingBell ? "hoist-error-use-saw" : "hoist-error-use-shift-rmb";
            (player as IServerPlayer)?.SendIngameError(hintKey, Lang.Get(ModConstants.ModId + ":" + hintKey));
        }

        return false;
    }

    public bool TryQuickLosslessDisassemble(EntityAgent byEntity)
    {
        if (World == null || !Alive || IsDivingBell || byEntity is not EntityPlayer byPlayer) return false;
        IPlayer? player = byPlayer.Player;

        if (player != null && !World.Claims.TryAccess(player, Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak))
        {
            return false;
        }

        if (AnyMounted())
        {
            if (World.Side == EnumAppSide.Server)
            {
                (player as IServerPlayer)?.SendIngameError("hoist-occupied-break", Lang.Get(ModConstants.ModId + ":hoist-error-occupied-break"));
            }
            return false;
        }

        if (IsAttachedToCrane)
        {
            if (World.Side == EnumAppSide.Server)
            {
                (player as IServerPlayer)?.SendIngameError("hoist-attached-break", Lang.Get(ModConstants.ModId + ":hoist-error-attached-break"));
            }
            return false;
        }

        if (World.Side != EnumAppSide.Server) return true;

        if (player?.WorldData?.CurrentGameMode != EnumGameMode.Creative)
        {
            string? metalCode = Attributes.GetString("mechanicaMetalPlate");
            var drops = ConstructionRules.GetFinishedElevatorLosslessDrops(metalCode);
            foreach (var (code, isBlock, qty) in drops)
            {
                CollectibleObject? coll = isBlock ? World.GetBlock(new AssetLocation(code)) : World.GetItem(new AssetLocation(code));
                if (coll == null) continue;
                var stack = new ItemStack(coll, qty);
                if (!byEntity.TryGiveItemStack(stack))
                {
                    World.SpawnItemEntity(stack, Pos.XYZ);
                }
            }
        }

        World.PlaySoundAt(SoundWoodHit, this, null, true, 12f, 0.9f);
        Die(EnumDespawnReason.Removed);
        return true;
    }

    private void OnSeatControls(EnumEntityAction action, bool on, ref EnumHandling handled)
    {
        if (action == EnumEntityAction.Sneak && on)
        {
            MountedBy?.TryUnmount();
            controls.StopAllMovement();
            SoloClimbDir = 0;
            handled = EnumHandling.PassThrough;
        }
    }

    public void MountableToTreeAttributes(TreeAttribute tree)
    {
        tree.SetString("className", ModConstants.HoistCageMountableClass);
        tree.SetLong("entityId", EntityId);
    }

    public bool CanMount(EntityAgent entityAgent) => !AnyMounted();

    public bool CanUnmount(EntityAgent entityAgent) => true;

    public void DidMount(EntityAgent entityAgent)
    {
        if (MountedBy != null && MountedBy != entityAgent)
        {
            entityAgent.TryUnmount();
            return;
        }

        if (MountedBy == entityAgent) return;

        MountedBy = entityAgent;
        mountedByEntityId = entityAgent.EntityId;
        mountedByPlayerUid = (entityAgent as EntityPlayer)?.PlayerUID;
        SoloClimbDir = 0;
        WatchedAttributes.SetLong("passengerEntityId", mountedByEntityId);
    }

    public void DidUnmount(EntityAgent entityAgent)
    {
        MountedBy = null;
        mountedByEntityId = 0;
        mountedByPlayerUid = null;
        SoloClimbDir = 0;
        WatchedAttributes.SetLong("passengerEntityId", 0);

        if (!entityDespawning && DoTeleportOnUnmount && World?.Side == EnumAppSide.Server)
        {
            TeleportToAdjacentSafeSpot(entityAgent);
        }
    }

    private void TeleportToAdjacentSafeSpot(EntityAgent entityAgent)
    {
        if (World == null) return;
        Vec3d target = FindSafeDismountPosition(entityAgent);
        entityAgent.TeleportTo(target);
    }

    /// <summary>
    /// Finds a safe adjacent landing position for a dismounting rider.
    /// Elevator cages search +/-3 blocks in the rider's look direction (1.75b fallback);
    /// Diving bells drop directly centered below when submerged with open water underneath,
    /// or use a tighter +/-2 block box when resting on solid seabed or ground.
    /// </summary>
    public Vec3d FindSafeDismountPosition(EntityAgent entityAgent)
    {
        if (World == null)
        {
            return new Vec3d(Pos.X, Pos.InternalY + 0.15, Pos.Z);
        }

        IBlockAccessor ba = World.BlockAccessor;
        BlockPos baseBlock = Pos.AsBlockPos;
        int dim = baseBlock.dimension;

        Vec3f view = entityAgent.Pos.GetViewVector();
        (double lookX, double lookZ) = CraneKinematics.ComputeHorizontalLookDir(view.X, view.Z, entityAgent.Pos.Yaw);
        bool isBell = IsDivingBell;
        bool submergedBell = isBell && IsBellSubmerged();
        bool preferDry = !submergedBell;

        if (submergedBell)
        {
            ReadOnlySpan<double> directYOffsets = stackalloc double[] { -CraneConfig.DivingBellExitDownOffset, -1.15 };
            for (int i = 0; i < directYOffsets.Length; i++)
            {
                Vec3d directBelow = new(Pos.X, Pos.InternalY + directYOffsets[i], Pos.Z);
                if (!World.CollisionTester.IsColliding(ba, entityAgent.CollisionBox, directBelow, false))
                {
                    return directBelow;
                }
            }
        }

        int horizRange = isBell ? 2 : 3;
        double maxHorizDist = isBell ? 2.25 : 3.25;
        int searchBaseY = isBell ? baseBlock.InternalY - 1 : baseBlock.InternalY;
        double scoreOriginY = isBell ? Pos.InternalY - 1.0 : Pos.InternalY;
        int dyMin = isBell ? -1 : -2;
        int dyMax = isBell ? 1 : 2;

        Vec3d? bestGround = null;
        double bestScore = double.MaxValue;
        var probePos = new BlockPos(dim);

        for (int dx = -horizRange; dx <= horizRange; dx++)
        {
            for (int dz = -horizRange; dz <= horizRange; dz++)
            {
                if (!isBell && dx == 0 && dz == 0) continue;

                double candX = baseBlock.X + dx + 0.5;
                double candZ = baseBlock.Z + dz + 0.5;
                double horizDistSq = (candX - Pos.X) * (candX - Pos.X) + (candZ - Pos.Z) * (candZ - Pos.Z);
                if (horizDistSq > maxHorizDist * maxHorizDist) continue;

                for (int dy = dyMin; dy <= dyMax; dy++)
                {
                    int cy = searchBaseY + dy;
                    if (isBell && dx == 0 && dz == 0 && cy >= baseBlock.InternalY) continue;

                    probePos.Set(baseBlock.X + dx, cy - 1, baseBlock.Z + dz);
                    if (!ba.IsValidPos(probePos)) continue;

                    Block below = ba.GetMostSolidBlock(probePos);
                    if (!below.SideSolid[BlockFacing.UP.Index]) continue;

                    double candY = cy + 0.05;
                    Vec3d candidate = new(candX, candY, candZ);
                    if (World.CollisionTester.IsColliding(ba, entityAgent.CollisionBox, candidate, false)) continue;

                    probePos.Set(baseBlock.X + dx, cy, baseBlock.Z + dz);
                    bool isFluid = ba.GetBlock(probePos, BlockLayersAccess.Fluid).IsLiquid();

                    double score = CraneKinematics.ScoreDismountCandidate(
                        Pos.X, scoreOriginY, Pos.Z,
                        candX, candY, candZ,
                        lookX, lookZ,
                        isFluid,
                        preferDry);

                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestGround = candidate;
                    }
                }
            }
        }

        if (bestGround != null)
        {
            return bestGround;
        }

        if (isBell)
        {
            // No safe ledge nearby: exit directly centered below the bell rim.
            ReadOnlySpan<double> bellDropOffsets = stackalloc double[] { -CraneConfig.DivingBellExitDownOffset, -1.0, 0.15 };
            for (int i = 0; i < bellDropOffsets.Length; i++)
            {
                Vec3d cand = new(Pos.X, Pos.InternalY + bellDropOffsets[i], Pos.Z);
                if (!World.CollisionTester.IsColliding(ba, entityAgent.CollisionBox, cand, false))
                {
                    return cand;
                }
            }
            return entityAgent.Pos.XYZ;
        }

        // Elevator cage mid-air fallback: step clear outward at 1.75b biased toward look direction.
        ReadOnlySpan<double> angleOffsetsDeg = stackalloc double[] { 0, 45, -45, 90, -90, 135, -135, 180 };
        for (int ai = 0; ai < angleOffsetsDeg.Length; ai++)
        {
            double rad = angleOffsetsDeg[ai] * (Math.PI / 180.0);
            double cos = Math.Cos(rad);
            double sin = Math.Sin(rad);
            double dirX = lookX * cos - lookZ * sin;
            double dirZ = lookX * sin + lookZ * cos;

            Vec3d cand = new(
                Pos.X + dirX * CraneConfig.ElevatorFallbackExitOffset,
                Pos.InternalY + 0.1,
                Pos.Z + dirZ * CraneConfig.ElevatorFallbackExitOffset);
            if (!World.CollisionTester.IsColliding(ba, entityAgent.CollisionBox, cand, false))
            {
                return cand;
            }
        }

        Vec3d centerFallback = new(Pos.X, Pos.InternalY + 0.15, Pos.Z);
        if (!World.CollisionTester.IsColliding(ba, entityAgent.CollisionBox, centerFallback, false))
        {
            return centerFallback;
        }

        return entityAgent.Pos.XYZ;
    }

    public override void OnEntityDespawn(EntityDespawnData despawn)
    {
        entityDespawning = true;
        MountedBy?.TryUnmount();
        if (World?.Side == EnumAppSide.Server && IsAttachedToCrane)
        {
            GetAttachedCraneHost()?.ClearLatchedEntity(EntityId);
        }
        base.OnEntityDespawn(despawn);
    }

    public override void ToBytes(BinaryWriter writer, bool forClient)
    {
        Attributes.SetLong("mountedByEntityId", mountedByEntityId);
        if (mountedByPlayerUid != null)
        {
            Attributes.SetString("mountedByPlayerUid", mountedByPlayerUid);
        }
        else
        {
            Attributes.RemoveAttribute("mountedByPlayerUid");
        }

        if (IsDivingBell)
        {
            AirState.ToTreeAttributes(Attributes);
            SyncBellWatchedAttributes(IsBellSubmerged());
        }

        base.ToBytes(writer, forClient);
    }

    public override void FromBytes(BinaryReader reader, bool isSync)
    {
        base.FromBytes(reader, isSync);

        if (!isSync)
        {
            mountedByEntityId = Attributes.GetLong("mountedByEntityId", 0);
            mountedByPlayerUid = Attributes.GetString("mountedByPlayerUid");
            if (IsDivingBell)
            {
                AirState.FromTreeAttributes(Attributes);
                SyncBellWatchedAttributes(false);
            }
        }
        else
        {
            mountedByEntityId = WatchedAttributes.GetLong("passengerEntityId", mountedByEntityId);
            if (IsDivingBell)
            {
                AirState.FromTreeAttributes(WatchedAttributes);
            }
        }
    }

    public override string GetInfoText()
    {
        var sb = new StringBuilder();
        string baseInfo = base.GetInfoText();
        if (!string.IsNullOrEmpty(baseInfo))
        {
            sb.Append(baseInfo);
        }

        if (IsDivingBell)
        {
            AirState.FromTreeAttributes(WatchedAttributes);
            if (!AirState.IsSealed)
            {
                int sealPct = (int)MathF.Round(AirState.SealProgress * 100f);
                sb.AppendLine(Lang.Get(ModConstants.ModId + ":divingbell-info-unsealed", sealPct));
            }
            else
            {
                int airPct = (int)MathF.Round(AirState.AirRatio * 100f);
                int totalSec = (int)MathF.Ceiling(AirState.AirSeconds);
                sb.AppendLine(Lang.Get(ModConstants.ModId + ":divingbell-info-sealed", airPct, totalSec / 60, totalSec % 60));
            }
        }

        sb.AppendLine(Lang.Get(ModConstants.ModId + ":hoist-info-controls"));
        if (!IsAttachedToCrane)
        {
            sb.AppendLine(Lang.Get(ModConstants.ModId + ":hoist-info-unattached"));
        }

        return sb.ToString();
    }

    public override WorldInteraction[] GetInteractionHelp(IClientWorldAccessor world, EntitySelection es, IClientPlayer player)
    {
        var list = new System.Collections.Generic.List<WorldInteraction>
        {
            new()
            {
                ActionLangCode = ModConstants.ModId + ":entityhelp-hoist-enter",
                MouseButton = EnumMouseButton.Right
            }
        };

        if (IsDivingBell && WatchedAttributes.GetFloat("bellSealProgress", 0f) < 0.999f)
        {
            list.Add(new WorldInteraction
            {
                ActionLangCode = ModConstants.ModId + ":entityhelp-divingbell-caulk",
                MouseButton = EnumMouseButton.Right
            });
        }

        if (!AnyMounted() && !IsAttachedToCrane)
        {
            list.Add(new WorldInteraction
            {
                ActionLangCode = IsDivingBell
                    ? ModConstants.ModId + ":entityhelp-divingbell-saw"
                    : ModConstants.ModId + ":entityhelp-elevator-disassemble",
                HotKeyCode = IsDivingBell ? null : "sneak",
                RequireFreeHand = !IsDivingBell,
                MouseButton = EnumMouseButton.Right
            });
        }

        return list.ToArray();
    }

    public void RestoreAirState(ITreeAttribute attrs)
    {
        if (!IsDivingBell || attrs == null) return;
        AirState.FromTreeAttributes(attrs);
        SyncBellWatchedAttributes(IsBellSubmerged());
    }

    private void SyncBellWatchedAttributes(bool isSubmerged)
    {
        AirState.ToTreeAttributes(WatchedAttributes);
        WatchedAttributes.SetBool("bellSubmerged", isSubmerged);
    }
}
