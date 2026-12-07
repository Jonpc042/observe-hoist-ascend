using System;
using System.IO;
using System.Text;
using Mechanica.Cargo;
using Mechanica.Core;
using Mechanica.Network;
using Mechanica.Payload;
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
/// Two-wheeled single-slot timber Hand Cart (dray &amp; dolly).
/// - 1 central cargo slot (Chest, Storage Vessel, Crate, Barrel, Basket, Elevator Cage, Diving Bell)
/// - Pulling occupies hands, slows movement by 25%, halves jump height, and blocks 1.0m climbs (0.55m max)
/// - Supports 1.75s RMB dolly loading/unloading while pulling and quick lossless Shift+RMB disassembly
/// </summary>
public class EntityHandCart : Entity, IHandCartController
{
    private static readonly AssetLocation SoundWoodHit = new("game:sounds/block/wood-tool");
    private static readonly AssetLocation SoundLatch = new("game:sounds/effect/latch");

    private float wheelRotationRad;
    private double gravityVelY;
    private long lastDismantleHitMs;
    private long lastSnagNotifyMs;
    private double lastClientX;
    private double lastClientZ;
    private bool hasClientPos;
    private float clientWheelRotRad;
    private bool wasClientPulled;
    private float perishTickAccum;

    public long CartEntityId => EntityId;

    public long PullerEntityId
    {
        get => WatchedAttributes.GetLong("pullerEntityId", 0);
        private set => WatchedAttributes.SetLong("pullerEntityId", value);
    }

    public bool IsBeingPulled => PullerEntityId != 0;

    public override bool ApplyGravity => false;
    public override bool IsInteractable => true;
    public override bool IsCreature => true;

    public override void Initialize(EntityProperties properties, ICoreAPI api, long InChunkIndex3d)
    {
        base.Initialize(properties, api, InChunkIndex3d);
        hasClientPos = false;
        wasClientPulled = false;
        if (api.Side == EnumAppSide.Server && PullerEntityId != 0)
        {
            // Clear stale puller references across world reloads cleanly.
            PullerEntityId = 0;
        }
    }

    public override bool CanCollect(Entity byEntity) => false;

    public EntityBehaviorAttachable? GetAttachableBehavior() => GetBehavior<EntityBehaviorAttachable>();

    public ItemSlot? GetCargoSlot()
    {
        EntityBehaviorAttachable? attachable = GetAttachableBehavior();
        if (attachable == null || attachable.Inventory.Count == 0) return null;
        return attachable.Inventory[0];
    }

    public bool IsCargoEmpty => GetCargoSlot()?.Empty ?? true;

    public bool TryAttachPuller(EntityAgent puller, out string? errorCode)
    {
        errorCode = null;
        if (World == null || World.Side != EnumAppSide.Server || puller == null || !puller.Alive) return false;

        if (PullerEntityId != 0 && PullerEntityId != puller.EntityId)
        {
            Entity? existing = World.GetEntityById(PullerEntityId);
            if (existing != null && existing.Alive)
            {
                errorCode = "handcart-error-inuse";
                return false;
            }
            PullerEntityId = 0;
        }

        if (puller.MountedOn != null)
        {
            errorCode = "handcart-error-mounted";
            return false;
        }

        // Prevent pulling two carts simultaneously.
        Entity[] nearbyCarts = World.GetEntitiesAround(puller.Pos.XYZ, 6f, 4f,
            e => e is EntityHandCart hc && hc != this && hc.Alive && hc.PullerEntityId == puller.EntityId);
        if (nearbyCarts.Length > 0)
        {
            errorCode = "handcart-error-alreadypulling";
            return false;
        }

        PullerEntityId = puller.EntityId;
        ApplyPullerModifiers(puller);
        SyncStateToClients();
        World.PlaySoundAt(SoundLatch, this, null, true, 10f, 0.85f);
        return true;
    }

    public void DetachPuller(bool sync)
    {
        long prevId = PullerEntityId;
        if (prevId != 0 && World != null)
        {
            if (World.GetEntityById(prevId) is EntityAgent prevPuller)
            {
                ClearPullerModifiers(prevPuller);
            }
        }

        PullerEntityId = 0;
        if (sync && World?.Side == EnumAppSide.Server)
        {
            SyncStateToClients();
        }
    }

    public static void ApplyPullerModifiers(EntityAgent puller)
    {
        if (puller is EntityPlayer ep)
        {
            ep.Stats.Set("walkspeed", HandCartPhysics.StatSourceId, HandCartPhysics.WalkSpeedModifier, false);
            ep.Stats.Set("jumpHeightMul", HandCartPhysics.StatSourceId, HandCartPhysics.JumpHeightMulStatDelta, false);
            ep.walkSpeed = ep.Stats.GetBlended("walkspeed");
        }

        var phys = puller.GetBehavior<EntityBehaviorControlledPhysics>();
        if (phys != null)
        {
            phys.StepHeight = HandCartPhysics.MaxCartStepHeight;
        }
    }

    public static void ClearPullerModifiers(EntityAgent puller)
    {
        if (puller is EntityPlayer ep)
        {
            ep.Stats.Remove("walkspeed", HandCartPhysics.StatSourceId);
            ep.Stats.Remove("jumpHeightMul", HandCartPhysics.StatSourceId);
            ep.walkSpeed = ep.Stats.GetBlended("walkspeed");
        }

        var phys = puller.GetBehavior<EntityBehaviorControlledPhysics>();
        if (phys != null)
        {
            phys.StepHeight = HandCartPhysics.DefaultPlayerStepHeight;
        }
    }

    public void ApplyClientSync(long pullerEntityId, float wheelRotRad)
    {
        wheelRotationRad = wheelRotRad;
        if (!hasClientPos)
        {
            clientWheelRotRad = wheelRotRad;
        }
        if (PullerEntityId != pullerEntityId)
        {
            if (PullerEntityId != 0 && World?.GetEntityById(PullerEntityId) is EntityAgent oldPuller)
            {
                ClearPullerModifiers(oldPuller);
            }
            PullerEntityId = pullerEntityId;
            if (pullerEntityId != 0 && World?.GetEntityById(pullerEntityId) is EntityAgent newPuller)
            {
                ApplyPullerModifiers(newPuller);
            }
        }
    }

    public override void OnGameTick(float dt)
    {
        base.OnGameTick(dt);
        if (World == null || !Alive) return;

        if (World.Side == EnumAppSide.Server)
        {
            perishTickAccum += dt;
            if (perishTickAccum >= CargoPerishService.CoarseAmbientTickSeconds)
            {
                perishTickAccum = 0f;
                CargoPerishService.TickHandCartCargoAmbient(this);
            }
            StepServerCart(dt);
        }
        else
        {
            StepClientAnimations();
        }

        AfterPhysicsTick?.Invoke();
    }

    private void StepClientAnimations()
    {
        if (!hasClientPos)
        {
            lastClientX = Pos.X;
            lastClientZ = Pos.Z;
            hasClientPos = true;
        }
        else
        {
            double dx = Pos.X - lastClientX;
            double dz = Pos.Z - lastClientZ;
            lastClientX = Pos.X;
            lastClientZ = Pos.Z;

            double forwardDot = dx * -Math.Sin(Pos.Yaw) + dz * -Math.Cos(Pos.Yaw);
            if (Math.Abs(forwardDot) > 1e-5)
            {
                clientWheelRotRad += (float)(forwardDot / HandCartPhysics.WheelRadiusBlocks);
            }
        }

        if (AnimManager == null) return;

        bool pulled = IsBeingPulled;
        if (pulled != wasClientPulled)
        {
            wasClientPulled = pulled;
            if (pulled)
            {
                AnimManager.StartAnimation("pulled");
            }
            else
            {
                AnimManager.StopAnimation("pulled");
            }
        }

        if (!AnimManager.IsAnimationActive("roll"))
        {
            AnimManager.StartAnimation("roll");
        }

        RunningAnimation? rollAnim = AnimManager.Animator?.GetAnimationState("roll");
        if (rollAnim != null)
        {
            rollAnim.EasingFactor = 1f;
            rollAnim.CurrentFrame = HandCartPhysics.ComputeWheelFrame(clientWheelRotRad, 36);
        }
    }

    private void StepServerCart(float dt)
    {
        if (PullerEntityId != 0)
        {
            EntityAgent? puller = World.GetEntityById(PullerEntityId) as EntityAgent;
            if (puller == null || !puller.Alive || puller.MountedOn != null || puller.Swimming)
            {
                DetachPuller(true);
                return;
            }

            if (puller is EntityPlayer ep)
            {
                // Keep modifiers enforced while pulling.
                if (Math.Abs(ep.Stats.GetBlended("walkspeed") - 0.75f) > 0.05f)
                {
                    ApplyPullerModifiers(ep);
                }
                if (!ep.Controls.IsFlying && !ep.Controls.IsClimbing)
                {
                    ep.Pos.Motion.Y = HandCartPhysics.ClampPulledJumpMotionY(ep.Pos.Motion.Y);
                }
            }

            double dx = puller.Pos.X - Pos.X;
            double dz = puller.Pos.Z - Pos.Z;
            double dist = Math.Sqrt(dx * dx + dz * dz);
            double dy = Math.Abs(puller.Pos.InternalY - Pos.InternalY);

            if (dist > HandCartPhysics.MaxDrawbarStretch || dy > 2.2)
            {
                DetachPuller(true);
                return;
            }

            CartTrailerPose pose = HandCartPhysics.StepTrailerPose(puller.Pos.X, puller.Pos.Z, Pos.X, Pos.Z, Pos.Yaw);
            Pos.Yaw = pose.Yaw;

            TryMoveCartHorizontally(pose.X, pose.Z, dt, puller as EntityPlayer);
            wheelRotationRad = (wheelRotationRad + pose.WheelDeltaRad) % (MathF.PI * 2f);
        }
        else
        {
            ApplyCartGravity(dt);
        }
    }

    private void TryMoveCartHorizontally(double targetX, double targetZ, float dt, EntityPlayer? pullerPlayer)
    {
        IBlockAccessor ba = World.BlockAccessor;
        double curX = Pos.X;
        double curY = Pos.InternalY;
        double curZ = Pos.Z;

        double totalDx = targetX - curX;
        double totalDz = targetZ - curZ;
        double totalDist = Math.Sqrt(totalDx * totalDx + totalDz * totalDz);
        int substeps = Math.Max(1, (int)Math.Ceiling(totalDist / HandCartPhysics.MaxHorizontalSubstep));
        double stepDx = totalDx / substeps;
        double stepDz = totalDz / substeps;

        double simX = curX;
        double simY = curY;
        double simZ = curZ;
        bool movedAny = false;
        bool blockedByStep = false;

        for (int s = 0; s < substeps; s++)
        {
            double nextX = simX + stepDx;
            double nextZ = simZ + stepDz;

            if (CanCartOccupy(ba, nextX, simY, nextZ, out double newY))
            {
                simX = nextX;
                simY = newY;
                simZ = nextZ;
                movedAny = true;
                continue;
            }

            // Slide along X or Z independently if diagonal movement hits a wall or 1-block ledge.
            if (Math.Abs(stepDx) > 1e-6 && CanCartOccupy(ba, nextX, simY, simZ, out double slideXY))
            {
                simX = nextX;
                simY = slideXY;
                movedAny = true;
                continue;
            }

            if (Math.Abs(stepDz) > 1e-6 && CanCartOccupy(ba, simX, simY, nextZ, out double slideZY))
            {
                simY = slideZY;
                simZ = nextZ;
                movedAny = true;
                continue;
            }

            if (ProbeCartFloorTopY(ba, nextX, simY, nextZ) is double floorY && floorY - simY > HandCartPhysics.MaxCartStepHeight)
            {
                blockedByStep = true;
            }

            break;
        }

        if (movedAny)
        {
            Pos.SetPos(simX, simY, simZ);
            return;
        }

        if (blockedByStep && pullerPlayer?.Player is IServerPlayer splr && World.ElapsedMilliseconds - lastSnagNotifyMs > 2500)
        {
            lastSnagNotifyMs = World.ElapsedMilliseconds;
            splr.SendIngameError("handcart-blocked-ledge", Lang.Get(ModConstants.ModId + ":handcart-error-ledge"));
        }

        ApplyCartGravity(dt);
    }

    private bool CanCartOccupy(IBlockAccessor ba, double x, double curY, double z, out double resolvedY)
    {
        resolvedY = curY;
        double? floorTopY = ProbeCartFloorTopY(ba, x, curY, z);
        CartStepResult step = HandCartPhysics.EvaluateCartStep(curY, floorTopY);
        if (!step.CanMove)
        {
            return false;
        }

        double candidateY = floorTopY.HasValue && floorTopY.Value >= curY - HandCartPhysics.MaxCartStepHeight
            ? step.TargetY
            : Math.Max(curY - 0.45, floorTopY ?? curY);

        var testPos = new Vec3d(x, candidateY + 0.02, z);
        if (World.CollisionTester.IsColliding(ba, CollisionBox, testPos, false))
        {
            return false;
        }

        resolvedY = candidateY;
        return true;
    }

    private double? ProbeCartFloorTopY(IBlockAccessor ba, double x, double curY, double z, double maxRise = 1.15)
    {
        const double edgeInset = 0.005;
        Cuboidf colBox = CollisionBox;
        double minX = x + colBox.X1 + edgeInset;
        double maxX = x + colBox.X2 - edgeInset;
        double minZ = z + colBox.Z1 + edgeInset;
        double maxZ = z + colBox.Z2 - edgeInset;

        if (minX >= maxX)
        {
            minX = x - 0.35;
            maxX = x + 0.35;
        }
        if (minZ >= maxZ)
        {
            minZ = z - 0.35;
            maxZ = z + 0.35;
        }

        int dim = Pos.Dimension;
        int minBx = (int)Math.Floor(minX);
        int maxBx = (int)Math.Floor(maxX);
        int minBz = (int)Math.Floor(minZ);
        int maxBz = (int)Math.Floor(maxZ);
        int baseY = (int)Math.Floor(curY);

        double? bestTop = null;
        var probe = new BlockPos(dim);

        for (int bx = minBx; bx <= maxBx; bx++)
        {
            for (int bz = minBz; bz <= maxBz; bz++)
            {
                for (int by = baseY + 1; by >= baseY - 2; by--)
                {
                    if (by < 0) continue;
                    probe.Set(bx, by, bz);
                    if (!ba.IsValidPos(probe)) continue;

                    Cuboidf[]? boxes = ba.GetBlock(probe).GetCollisionBoxes(ba, probe);
                    if (boxes == null || boxes.Length == 0) continue;

                    for (int i = 0; i < boxes.Length; i++)
                    {
                        Cuboidf box = boxes[i];
                        double boxX1 = bx + box.X1;
                        double boxX2 = bx + box.X2;
                        double boxZ1 = bz + box.Z1;
                        double boxZ2 = bz + box.Z2;
                        if (boxX2 <= minX || boxX1 >= maxX || boxZ2 <= minZ || boxZ1 >= maxZ)
                        {
                            continue;
                        }

                        double boxY1 = by + box.Y1;
                        double topY = by + box.Y2;
                        if (boxY1 >= curY + 0.95 || topY > curY + maxRise) continue;
                        if (!bestTop.HasValue || topY > bestTop.Value)
                        {
                            bestTop = topY;
                        }
                    }
                }
            }
        }

        return bestTop;
    }

    private void ApplyCartGravity(float dt)
    {
        if (World?.BlockAccessor == null) return;
        double? floorTopY = ProbeCartFloorTopY(World.BlockAccessor, Pos.X, Pos.InternalY, Pos.Z, maxRise: 0.05);
        if (floorTopY.HasValue && Pos.InternalY <= floorTopY.Value + 0.02)
        {
            if (Pos.InternalY < floorTopY.Value)
            {
                Pos.Y = floorTopY.Value;
            }
            gravityVelY = 0;
            OnGround = true;
            return;
        }

        OnGround = false;
        gravityVelY = Math.Max(-18.0, gravityVelY - 24.0 * dt);
        double nextY = Pos.InternalY + gravityVelY * dt;
        if (floorTopY.HasValue && nextY <= floorTopY.Value)
        {
            nextY = floorTopY.Value;
            gravityVelY = 0;
            OnGround = true;
        }
        Pos.Y = nextY;
    }

    public override void OnInteract(EntityAgent byEntity, ItemSlot handslot, Vec3d hitPosition, EnumInteractMode mode)
    {
        if (!Alive || World == null || byEntity == null) return;

        if (mode == EnumInteractMode.Attack)
        {
            HandleAttackDismantle(byEntity);
            return;
        }

        if (mode != EnumInteractMode.Interact) return;

        int selBox = (byEntity as EntityPlayer)?.EntitySelection?.SelectionBoxIndex ?? 0;

        // First let EntityBehaviorAttachable handle Ctrl+RMB attach/detach or non-empty slot GUI interaction.
        EnumHandling handled = EnumHandling.PassThrough;
        foreach (EntityBehavior behavior in SidedProperties.Behaviors)
        {
            behavior.OnInteract(byEntity, handslot, hitPosition, mode, ref handled);
            if (handled == EnumHandling.PreventDefault || handled == EnumHandling.PreventSubsequent)
            {
                return;
            }
        }

        if (World.Side != EnumAppSide.Server) return;

        // Only right-clicking the Handles selection box grabs/releases the cart handles
        // so basket/crate interactions can never collide with pulling.
        if (selBox == 2 && !byEntity.Controls.ShiftKey && !byEntity.Controls.CtrlKey)
        {
            if (PullerEntityId == byEntity.EntityId)
            {
                DetachPuller(true);
                return;
            }

            if (!TryAttachPuller(byEntity, out string? errorCode) && !string.IsNullOrEmpty(errorCode))
            {
                ((byEntity as EntityPlayer)?.Player as IServerPlayer)?.SendIngameError(errorCode, Lang.Get(ModConstants.ModId + ":" + errorCode));
            }
        }
    }

    public bool TryRevertToConstructionStage(
        EntityAgent? byEntity,
        out EntityMechanicaConstruction? spawnedSite,
        out string? errorCode)
    {
        spawnedSite = null;
        errorCode = null;
        if (World == null || !Alive) return false;
        IPlayer? player = (byEntity as EntityPlayer)?.Player;

        if (player != null && !World.Claims.TryAccess(player, Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak))
        {
            errorCode = "crane-error-claim";
            return false;
        }

        if (IsBeingPulled)
        {
            errorCode = "handcart-error-inuse";
            return false;
        }

        if (!IsCargoEmpty)
        {
            errorCode = "handcart-error-notempty";
            return false;
        }

        if (World.Side != EnumAppSide.Server) return true;

        EntityProperties? siteType = World.GetEntityType(new AssetLocation(ModConstants.ModId, "construction-handcart"));
        if (siteType == null)
        {
            errorCode = CranePayloadService.ErrorInvalidPayload;
            return false;
        }

        if (World.ClassRegistry.CreateEntity(siteType) is not EntityMechanicaConstruction site)
        {
            errorCode = CranePayloadService.ErrorInvalidPayload;
            return false;
        }

        string plankCode = Attributes.GetString("mechanicaPlankCode", "game:plank-oak");
        site.Pos.SetFrom(Pos);
        site.PositionBeforeFalling.Set(Pos.X, Pos.Y, Pos.Z);
        site.Attributes.SetString("origin", "playerplaced");
        World.SpawnEntity(site);
        site.InitializeRevertedHandCartStage(1, plankCode);

        if (player?.WorldData?.CurrentGameMode != EnumGameMode.Creative)
        {
            foreach (var (code, isBlock, qty) in ConstructionRules.GetHandCartStageDrops(2, plankCode))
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
        Die(EnumDespawnReason.Removed);
        spawnedSite = site;
        return true;
    }

    public bool TryQuickLosslessDisassemble(EntityAgent byEntity)
    {
        if (World == null || !Alive || byEntity is not EntityPlayer byPlayer) return false;
        IPlayer? player = byPlayer.Player;

        if (player != null && !World.Claims.TryAccess(player, Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak))
        {
            return false;
        }

        if (IsBeingPulled)
        {
            if (World.Side == EnumAppSide.Server)
            {
                (player as IServerPlayer)?.SendIngameError("handcart-inuse", Lang.Get(ModConstants.ModId + ":handcart-error-inuse"));
            }
            return false;
        }

        if (!IsCargoEmpty)
        {
            if (World.Side == EnumAppSide.Server)
            {
                (player as IServerPlayer)?.SendIngameError("handcart-notempty", Lang.Get(ModConstants.ModId + ":handcart-error-notempty"));
            }
            return false;
        }

        if (World.Side != EnumAppSide.Server) return true;

        if (player?.WorldData?.CurrentGameMode != EnumGameMode.Creative)
        {
            foreach (var (code, isBlock, qty) in ConstructionRules.GetFinishedHandCartLosslessDrops())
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

    private void HandleAttackDismantle(EntityAgent byEntity)
    {
        if (World == null || !Alive || byEntity is not EntityPlayer byPlayer) return;
        IPlayer? player = byPlayer.Player;

        if (player != null && !World.Claims.TryAccess(player, Pos.AsBlockPos, EnumBlockAccessFlags.BuildOrBreak))
        {
            return;
        }

        bool isCreative = player?.WorldData?.CurrentGameMode == EnumGameMode.Creative;
        long nowMs = World.ElapsedMilliseconds;
        if (!isCreative && nowMs - lastDismantleHitMs < 250) return;
        lastDismantleHitMs = nowMs;

        if (World.Side != EnumAppSide.Server) return;

        if (isCreative)
        {
            DetachPuller(false);
            CargoTransferService.EjectAllCarrierCargo(World, this);
            Die(EnumDespawnReason.Removed);
            return;
        }

        (player as IServerPlayer)?.SendIngameError("handcart-use-shift-rmb", Lang.Get(ModConstants.ModId + ":handcart-error-use-shift-rmb"));
    }

    /// <summary>
    /// Resolves the intended ground placement cell from a BlockSelection, placing directly into
    /// replaceable ground cover (tall grass, flowers, snow layers) instead of floating 1 block above it.
    /// </summary>
    public static BlockPos ResolveUnloadBlockPos(IBlockAccessor ba, BlockSelection bs)
    {
        if (!bs.DidOffset)
        {
            Block hitBlock = ba.GetBlock(bs.Position);
            BlockPos belowPos = bs.Position.DownCopy();
            if (!hitBlock.IsLiquid()
                && hitBlock.Replaceable >= 6000
                && ba.IsValidPos(belowPos)
                && ba.GetBlock(belowPos).SideSolid[BlockFacing.UP.Index])
            {
                return bs.Position.Copy();
            }
        }

        return bs.DidOffset ? bs.Position.Copy() : bs.Position.AddCopy(bs.Face);
    }

    public static bool CanUnloadAtBlockPos(IWorldAccessor world, BlockPos placePos, bool requiresTwoBlocksHigh)
    {
        if (world?.BlockAccessor == null || placePos == null) return false;
        IBlockAccessor ba = world.BlockAccessor;
        if (!ba.IsValidPos(placePos) || placePos.InternalY <= 0) return false;

        BlockPos belowPos = placePos.DownCopy();
        if (!ba.IsValidPos(belowPos) || !ba.GetBlock(belowPos).SideSolid[BlockFacing.UP.Index]) return false;

        Block existing = ba.GetBlock(placePos);
        if (existing.IsLiquid() || (existing.Id != 0 && existing.Replaceable < 6000)) return false;

        if (requiresTwoBlocksHigh)
        {
            BlockPos abovePos = placePos.UpCopy();
            if (!ba.IsValidPos(abovePos)) return false;
            Block above = ba.GetBlock(abovePos);
            if (above.IsLiquid() || (above.Id != 0 && above.Replaceable < 6000)) return false;
        }

        return true;
    }

    /// <summary>
    /// Finds the best valid ground cell adjacent to a parked or pulled cart for unloading cargo.
    /// </summary>
    public static BlockPos? FindBestAdjacentUnloadPos(
        IWorldAccessor world,
        EntityHandCart cart,
        Vec3d? preferTowardPos,
        bool requiresTwoBlocksHigh)
    {
        if (world == null || cart == null) return null;

        BlockPos origin = cart.Pos.AsBlockPos;
        BlockPos? pullerPos = null;
        if (cart.PullerEntityId != 0 && world.GetEntityById(cart.PullerEntityId) is Entity puller)
        {
            pullerPos = puller.Pos.AsBlockPos;
        }

        Vec3d prefer = preferTowardPos ?? cart.Pos.XYZ;
        BlockPos? best = null;
        double bestScore = double.MaxValue;

        int[] dyOrder = { 0, -1, 1 };
        for (int yi = 0; yi < dyOrder.Length; yi++)
        {
            int dy = dyOrder[yi];
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    if (dx == 0 && dz == 0 && dy == 0) continue;
                    var cand = new BlockPos(origin.X + dx, origin.InternalY + dy, origin.Z + dz, origin.dimension);
                    if (!CanUnloadAtBlockPos(world, cand, requiresTwoBlocksHigh)) continue;

                    double cx = cand.X + 0.5;
                    double cy = cand.InternalY + 0.5;
                    double cz = cand.Z + 0.5;
                    if (!HandCartPhysics.IsWithinDollyUnloadRange(cart.Pos.X, cart.Pos.InternalY, cart.Pos.Z, cx, cy, cz))
                    {
                        continue;
                    }

                    double score = prefer.DistanceTo(cx, cy, cz) + Math.Abs(dy) * 0.6;
                    if (pullerPos != null && cand.X == pullerPos.X && cand.Z == pullerPos.Z)
                    {
                        score += 5.0;
                    }
                    if (dx == 0 && dz == 0)
                    {
                        score += 3.0;
                    }

                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = cand;
                    }
                }
            }
        }

        return best;
    }

    public static bool IsNonPocketableCargo(ItemSlot? slot)
    {
        return CargoRegistry.IsNonPocketableCargo(slot?.Inventory?.Api?.World, slot);
    }

    /// <summary>
    /// Server-validated atomic dolly load/unload action executed after holding RMB (~1.5s) while pulling the cart
    /// or holding Ctrl+RMB beside a parked cart.
    /// </summary>
    public bool TryDollyAction(
        IServerPlayer? player,
        bool isLoad,
        bool hasBlockTarget,
        BlockPos? blockPos,
        long targetEntityId,
        out string? errorCode)
    {
        return CargoTransferService.TryDollyTransfer(
            this,
            player,
            isLoad,
            hasBlockTarget,
            blockPos,
            targetEntityId,
            out errorCode);
    }

    private void SyncStateToClients()
    {
        Api?.ModLoader.GetModSystem<MechanicaModSystem>()?.CraneNetwork.BroadcastHandCartState(new HandCartStatePacket
        {
            CartEntityId = EntityId,
            PullerEntityId = PullerEntityId,
            WheelRotationRad = wheelRotationRad
        });
    }

    public override void OnEntityDespawn(EntityDespawnData despawn)
    {
        DetachPuller(false);
        if (World?.Side == EnumAppSide.Server && despawn?.Reason == EnumDespawnReason.Death)
        {
            CargoTransferService.EjectAllCarrierCargo(World, this);
        }
        base.OnEntityDespawn(despawn);
    }

    public override WorldInteraction[] GetInteractionHelp(IClientWorldAccessor world, EntitySelection es, IClientPlayer player)
    {
        var list = new System.Collections.Generic.List<WorldInteraction>();
        WorldInteraction[]? baseWis = base.GetInteractionHelp(world, es, player);
        int selBox = es?.SelectionBoxIndex ?? 0;
        ItemSlot? cargo = GetCargoSlot();
        bool nonPocketable = IsNonPocketableCargo(cargo);

        if (baseWis != null)
        {
            for (int i = 0; i < baseWis.Length; i++)
            {
                WorldInteraction wi = baseWis[i];
                if (selBox == 1 && nonPocketable && wi.ActionLangCode == "attachableentity-detach")
                {
                    continue;
                }
                list.Add(wi);
            }
        }

        if (selBox == 2)
        {
            list.Add(new WorldInteraction
            {
                ActionLangCode = IsBeingPulled
                    ? ModConstants.ModId + ":entityhelp-handcart-release"
                    : ModConstants.ModId + ":entityhelp-handcart-pull",
                MouseButton = EnumMouseButton.Right
            });

            if (!IsBeingPulled && IsCargoEmpty)
            {
                list.Add(new WorldInteraction
                {
                    ActionLangCode = ModConstants.ModId + ":entityhelp-handcart-disassemble",
                    HotKeyCode = "sneak",
                    RequireFreeHand = true,
                    MouseButton = EnumMouseButton.Right
                });
            }
        }
        else if (selBox == 1)
        {
            if (cargo != null && !cargo.Empty)
            {
                WorldInteraction[]? stowedWis = CargoFixBridge.TryGetStowedInteractionHelp(
                    world,
                    cargo,
                    includeDetachWhenEmpty: false);
                if (stowedWis != null)
                {
                    list.AddRange(stowedWis);
                }
            }

            if (!IsBeingPulled && nonPocketable)
            {
                list.Add(new WorldInteraction
                {
                    ActionLangCode = ModConstants.ModId + ":entityhelp-handcart-unload-parked",
                    HotKeyCode = "ctrl",
                    RequireFreeHand = true,
                    MouseButton = EnumMouseButton.Right
                });
            }
            else if (!IsBeingPulled && IsCargoEmpty)
            {
                list.Add(new WorldInteraction
                {
                    ActionLangCode = ModConstants.ModId + ":entityhelp-handcart-disassemble",
                    HotKeyCode = "sneak",
                    RequireFreeHand = true,
                    MouseButton = EnumMouseButton.Right
                });
            }
        }
        else
        {
            if (!IsBeingPulled && IsCargoEmpty)
            {
                list.Add(new WorldInteraction
                {
                    ActionLangCode = ModConstants.ModId + ":entityhelp-handcart-disassemble",
                    HotKeyCode = "sneak",
                    RequireFreeHand = true,
                    MouseButton = EnumMouseButton.Right
                });
            }
        }

        return list.ToArray();
    }

    public override string GetInfoText()
    {
        var sb = new StringBuilder(base.GetInfoText());
        int selBox = (Api as ICoreClientAPI)?.World?.Player?.CurrentEntitySelection?.SelectionBoxIndex ?? 0;
        ItemSlot? cargo = GetCargoSlot();
        if (selBox != 2 && cargo != null && !cargo.Empty)
        {
            sb.AppendLine(Lang.Get(ModConstants.ModId + ":crane-info-carrying", cargo.Itemstack.GetName()));
            if (cargo.Itemstack.Block is BlockBarrel)
            {
                CargoFixBridge.AppendBarrelInfoText(Api, World, cargo.Itemstack, sb);
            }
        }
        return sb.ToString();
    }
}
