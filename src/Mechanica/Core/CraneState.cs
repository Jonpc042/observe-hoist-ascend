using Mechanica.Payload;
using Vintagestory.API.Datastructures;

namespace Mechanica.Core;

/// <summary>
/// Authoritative pose and carried payload snapshot of a crane instance.
/// </summary>
public sealed class CraneState
{
    public float Yaw { get; set; }
    public float TrolleyOffset { get; set; } = CraneConfig.DefaultTrolleyOffset;
    public float CableDepth { get; set; } = CraneConfig.DefaultCableDepth;
    public CranePayloadData? Payload { get; set; }

    public string? CounterweightCode { get; set; }
    public bool HasCounterweight => !string.IsNullOrEmpty(CounterweightCode);

    public long LatchedEntityId { get; set; }
    public bool HasLatchedEntity => LatchedEntityId != 0;
    public float LatchedEntityOriginalYaw { get; set; }
    public float LatchedEntityPickupJibYaw { get; set; }

    public bool HasPayload => Payload != null;
    public bool HasAnyPayload => HasPayload || HasLatchedEntity;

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

        if (!string.IsNullOrEmpty(CounterweightCode))
        {
            tree.SetString("craneCounterweight", CounterweightCode);
        }
        else
        {
            tree.RemoveAttribute("craneCounterweight");
        }

        tree.SetLong("craneLatchedEntityId", LatchedEntityId);
        tree.SetFloat("craneLatchedOrigYaw", LatchedEntityOriginalYaw);
        tree.SetFloat("craneLatchedPickupYaw", LatchedEntityPickupJibYaw);
    }

    public void FromTreeAttributes(ITreeAttribute tree)
    {
        FromTreeAttributes(tree, CraneEnvelopeConfig.TimberCrane);
    }

    public void FromTreeAttributes(ITreeAttribute tree, CraneEnvelopeConfig envelope)
    {
        Yaw = CraneKinematics.NormalizeYaw(tree.GetFloat("craneYaw", 0f));
        TrolleyOffset = CraneKinematics.ClampTrolley(tree.GetFloat("craneTrolley", envelope.DefaultTrolleyOffset), envelope);
        CableDepth = CraneKinematics.ClampCableDepth(tree.GetFloat("craneCable", envelope.DefaultCableDepth), envelope);

        if (tree.GetTreeAttribute("cranePayload") is ITreeAttribute payloadTree)
        {
            Payload = CranePayloadData.FromTreeAttributes(payloadTree);
        }
        else
        {
            Payload = null;
        }

        string cw = tree.GetString("craneCounterweight", string.Empty);
        CounterweightCode = string.IsNullOrEmpty(cw) ? null : cw;

        LatchedEntityId = tree.GetLong("craneLatchedEntityId", 0);
        LatchedEntityOriginalYaw = CraneKinematics.NormalizeYaw(tree.GetFloat("craneLatchedOrigYaw", 0f));
        LatchedEntityPickupJibYaw = CraneKinematics.NormalizeYaw(tree.GetFloat("craneLatchedPickupYaw", 0f));
    }
}
