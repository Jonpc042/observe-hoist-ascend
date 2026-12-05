using ProtoBuf;

namespace GalacticStoryCore.Network;

[ProtoContract]
public sealed class LaunchRailAimPacket
{
    [ProtoMember(1)]
    public int PosX { get; set; }

    [ProtoMember(2)]
    public int PosY { get; set; }

    [ProtoMember(3)]
    public int PosZ { get; set; }

    [ProtoMember(4)]
    public float YawDegrees { get; set; }

    [ProtoMember(5)]
    public float PitchDegrees { get; set; }

    [ProtoMember(6)]
    public bool LockFinal { get; set; }
}
