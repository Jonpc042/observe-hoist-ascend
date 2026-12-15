using ProtoBuf;

#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

// Wire protocol for channel "oha:cargofix".
// Registration order and [ProtoMember] tags are strictly append-only for version-skew safety.

[ProtoContract]
internal sealed class StowedCrateInteractPacket
{
    [ProtoMember(1)]
    public long EntityId { get; set; }

    [ProtoMember(2)]
    public int SlotIndex { get; set; }

    [ProtoMember(3)]
    public bool Put { get; set; }

    [ProtoMember(4)]
    public bool Bulk { get; set; }
}

[ProtoContract]
internal sealed class StowedBarrelLiquidPacket
{
    [ProtoMember(1)]
    public long EntityId { get; set; }

    [ProtoMember(2)]
    public int SlotIndex { get; set; }

    [ProtoMember(3)]
    public bool ShiftKey { get; set; }

    [ProtoMember(4)]
    public bool CtrlKey { get; set; }
}

[ProtoContract]
internal sealed class StowedBarrelGuiPacket
{
    [ProtoMember(1)]
    public long EntityId { get; set; }

    [ProtoMember(2)]
    public int SlotIndex { get; set; }

    [ProtoMember(3)]
    public bool Open { get; set; }
}

[ProtoContract]
internal sealed class CargoFixConfigSyncPacket
{
    [ProtoMember(1)]
    public bool EnableStowedCrateControlFixes { get; set; }

    [ProtoMember(2)]
    public bool EnableStowedOpenCrateContentsRender { get; set; }

    [ProtoMember(3)]
    public bool EnableBoatableBarrels { get; set; }

    [ProtoMember(4)]
    public bool EnableRotatableStowedCargo { get; set; }
}

[ProtoContract]
internal sealed class StowedContainerLidPacket
{
    [ProtoMember(1)]
    public long EntityId { get; set; }

    [ProtoMember(2)]
    public int SlotIndex { get; set; }

    [ProtoMember(3)]
    public int ViewerCount { get; set; }
}
