using GalacticStoryCore.Payload;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace GalacticStoryCore.Core;

/// <summary>
/// Host abstraction separating crane simulation, payload transfer, and rendering
/// from the concrete world host (grid BlockEntity in M1, boat/rail entities in M2+).
/// </summary>
public interface ICraneHost
{
    BlockPos AnchorPos { get; }
    Vec3d AnchorWorldPos { get; }
    IWorldAccessor? World { get; }
    CraneState State { get; }
    CraneInputState ActiveInput { get; }
    Entity? Controller { get; }

    void SyncState();
    bool TryToggleLatch(IServerPlayer? player, out string? feedbackCode);
}
