using GalacticStoryCore.Payload;
using Vintagestory.API.Datastructures;

namespace GalacticStoryCore.Core;

/// <summary>
/// Authoritative pose and carried payload snapshot of a crane instance.
/// </summary>
public sealed class CraneState
{
    public float Yaw { get; set; }
    public float TrolleyOffset { get; set; } = CraneConfig.DefaultTrolleyOffset;
    public float CableDepth { get; set; } = CraneConfig.DefaultCableDepth;
    public CranePayloadData? Payload { get; set; }

    public bool HasPayload => Payload != null;

    public void ToTreeAttributes(ITreeAttribute tree)
    {
        tree.SetFloat("craneYaw", Yaw);
        tree.SetFloat("craneTrolley", TrolleyOffset);
        tree.SetFloat("craneCable", CableDepth);

        if (Payload != null)
        {
            var payloadTree = new TreeAttribute();
            Payload.ToTreeAttributes(payloadTree);
            tree["cranePayload"] = payloadTree;
        }
        else
        {
            tree.RemoveAttribute("cranePayload");
        }
    }

    public void FromTreeAttributes(ITreeAttribute tree)
    {
        Yaw = CraneKinematics.NormalizeYaw(tree.GetFloat("craneYaw", 0f));
        TrolleyOffset = CraneKinematics.ClampTrolley(tree.GetFloat("craneTrolley", CraneConfig.DefaultTrolleyOffset));
        CableDepth = CraneKinematics.ClampCableDepth(tree.GetFloat("craneCable", CraneConfig.DefaultCableDepth));

        if (tree.GetTreeAttribute("cranePayload") is ITreeAttribute payloadTree)
        {
            Payload = CranePayloadData.FromTreeAttributes(payloadTree);
        }
        else
        {
            Payload = null;
        }
    }
}
