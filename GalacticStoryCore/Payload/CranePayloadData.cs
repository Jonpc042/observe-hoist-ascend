using System;
using Vintagestory.API.Datastructures;

namespace GalacticStoryCore.Payload;

/// <summary>
/// Serializable snapshot of a lifted single-block container and its BlockEntity state.
/// </summary>
public sealed class CranePayloadData
{
    public string BlockCode { get; set; } = string.Empty;
    public byte[] AttributesBytes { get; set; } = Array.Empty<byte>();
    public float OriginalMeshAngle { get; set; }
    public float PickupJibYaw { get; set; }

    public CranePayloadData Clone()
    {
        var copyBytes = new byte[AttributesBytes.Length];
        Buffer.BlockCopy(AttributesBytes, 0, copyBytes, 0, AttributesBytes.Length);
        return new CranePayloadData
        {
            BlockCode = BlockCode,
            AttributesBytes = copyBytes,
            OriginalMeshAngle = OriginalMeshAngle,
            PickupJibYaw = PickupJibYaw
        };
    }

    public void ToTreeAttributes(ITreeAttribute tree)
    {
        tree.SetString("blockCode", BlockCode);
        tree.SetBytes("attributesBytes", AttributesBytes);
        tree.SetFloat("originalMeshAngle", OriginalMeshAngle);
        tree.SetFloat("pickupJibYaw", PickupJibYaw);
    }

    public static CranePayloadData? FromTreeAttributes(ITreeAttribute tree)
    {
        string code = tree.GetString("blockCode", string.Empty);
        if (string.IsNullOrEmpty(code)) return null;

        byte[] bytes = tree.GetBytes("attributesBytes") ?? Array.Empty<byte>();
        float angle = tree.GetFloat("originalMeshAngle", 0f);
        float pickupYaw = tree.GetFloat("pickupJibYaw", 0f);
        return new CranePayloadData
        {
            BlockCode = code,
            AttributesBytes = bytes,
            OriginalMeshAngle = angle,
            PickupJibYaw = pickupYaw
        };
    }
}
