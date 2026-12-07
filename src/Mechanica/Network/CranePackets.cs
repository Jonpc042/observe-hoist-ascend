using ProtoBuf;

namespace Mechanica.Network;

[ProtoContract]
public sealed class CraneControlPacket
{
    [ProtoMember(1)]
    public int PosX { get; set; }

    [ProtoMember(2)]
    public int PosY { get; set; }

    [ProtoMember(3)]
    public int PosZ { get; set; }

    [ProtoMember(4)]
    public int RotateDir { get; set; }

    [ProtoMember(5)]
    public int TrolleyDir { get; set; }

    [ProtoMember(6)]
    public int CableDir { get; set; }

    [ProtoMember(7)]
    public bool ToggleLatch { get; set; }

    [ProtoMember(8)]
    public float TrolleyScrollDelta { get; set; }

    [ProtoMember(9)]
    public byte HostKind { get; set; }

    [ProtoMember(10)]
    public long HostEntityId { get; set; }

    [ProtoMember(11)]
    public int HostSlotIndex { get; set; }
}

[ProtoContract]
public sealed class CraneStatePacket
{
    [ProtoMember(1)]
    public int PosX { get; set; }

    [ProtoMember(2)]
    public int PosY { get; set; }

    [ProtoMember(3)]
    public int PosZ { get; set; }

    [ProtoMember(4)]
    public float Yaw { get; set; }

    [ProtoMember(5)]
    public float TrolleyOffset { get; set; }

    [ProtoMember(6)]
    public float CableDepth { get; set; }

    [ProtoMember(7)]
    public bool HasPayload { get; set; }

    [ProtoMember(8)]
    public string? PayloadBlockCode { get; set; }

    [ProtoMember(9)]
    public byte[]? PayloadAttributes { get; set; }

    [ProtoMember(10)]
    public float PayloadOriginalMeshAngle { get; set; }

    [ProtoMember(11)]
    public float PayloadPickupJibYaw { get; set; }

    [ProtoMember(12)]
    public string? CounterweightCode { get; set; }

    [ProtoMember(13)]
    public long LatchedEntityId { get; set; }

    [ProtoMember(14)]
    public float LatchedEntityOriginalYaw { get; set; }

    [ProtoMember(15)]
    public float LatchedEntityPickupJibYaw { get; set; }

    [ProtoMember(16)]
    public byte HostKind { get; set; }

    [ProtoMember(17)]
    public long HostEntityId { get; set; }

    [ProtoMember(18)]
    public int HostSlotIndex { get; set; }
}

[ProtoContract]
public sealed class HoistCageControlPacket
{
    [ProtoMember(1)]
    public long EntityId { get; set; }

    [ProtoMember(2)]
    public int ClimbDir { get; set; }
}

[ProtoContract]
public sealed class HandCartPullPacket
{
    [ProtoMember(1)]
    public long CartEntityId { get; set; }

    [ProtoMember(2)]
    public bool Detach { get; set; }
}

[ProtoContract]
public sealed class HandCartDollyPacket
{
    [ProtoMember(1)]
    public long CartEntityId { get; set; }

    [ProtoMember(2)]
    public bool IsLoad { get; set; }

    [ProtoMember(3)]
    public bool HasBlockTarget { get; set; }

    [ProtoMember(4)]
    public int TargetX { get; set; }

    [ProtoMember(5)]
    public int TargetY { get; set; }

    [ProtoMember(6)]
    public int TargetZ { get; set; }

    [ProtoMember(7)]
    public long TargetEntityId { get; set; }
}

[ProtoContract]
public sealed class HandCartStatePacket
{
    [ProtoMember(1)]
    public long CartEntityId { get; set; }

    [ProtoMember(2)]
    public long PullerEntityId { get; set; }

    [ProtoMember(3)]
    public float WheelRotationRad { get; set; }
}

[ProtoContract]
public sealed class HandCartDisassemblePacket
{
    [ProtoMember(1)]
    public long EntityId { get; set; }
}
