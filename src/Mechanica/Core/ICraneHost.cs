using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace Mechanica.Core;

/// <summary>
/// Host abstraction separating crane simulation, payload transfer, and rendering
/// from the concrete world host (grid BlockEntity in M1, sailboat davits in M3+).
/// </summary>
public interface ICraneHost
{
    CraneHostId HostId { get; }
    CraneEnvelopeConfig Envelope { get; }
    BlockPos AnchorPos { get; }
    Vec3d AnchorWorldPos { get; }
    float BaseWorldYaw { get; }
    IWorldAccessor? World { get; }
    CraneState State { get; }
    CraneInputState ActiveInput { get; }
    Entity? Controller { get; }
    EntityControls Controls { get; }
    bool IsCounterweighted { get; }

    void SyncState();
    bool ApplyTrolleyScrollDelta(float scrollDelta);
    bool TryToggleLatch(IServerPlayer? player, out string? feedbackCode);
    void ClearLatchedEntity(long entityId);
    bool TryGetHookWorldPos(out double x, out double y, out double z);
}

/// <summary>
/// Implemented by EntityBehaviorSailboatDavit so network, input, and hoist rigs can resolve
/// slot-mounted sailboat davit cranes cleanly through ICraneHost.
/// </summary>
public interface ISailboatDavitHostProvider
{
    ICraneHost? GetDavitHost(int slotIndex);
    ICraneHost? GetDavitHostForSeat(IMountableSeat? seat);
}

/// <summary>
/// Implemented by EntityHandCart so network/client handlers can interact cleanly before Phase 4.
/// </summary>
public interface IHandCartController
{
    long CartEntityId { get; }
    long PullerEntityId { get; }
    bool TryAttachPuller(EntityAgent puller, out string? errorCode);
    void DetachPuller(bool sync);
    bool TryDollyAction(IServerPlayer? player, bool isLoad, bool hasBlockTarget, BlockPos? blockPos, long targetEntityId, out string? errorCode);
    void ApplyClientSync(long pullerEntityId, float wheelRotationRad);
}
