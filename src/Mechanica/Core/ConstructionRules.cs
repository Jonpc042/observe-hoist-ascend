using System;
using System.Collections.Generic;

namespace Mechanica.Core;

public readonly struct SalvageDropSpec
{
    public string Code { get; }
    public bool IsBlock { get; }
    public int Quantity { get; }
    public bool IsHardwareOrHero { get; }

    public SalvageDropSpec(string code, bool isBlock, int quantity, bool isHardwareOrHero)
    {
        Code = code;
        IsBlock = isBlock;
        Quantity = quantity;
        IsHardwareOrHero = isHardwareOrHero;
    }
}

/// <summary>
/// Pure-C# rules for multi-stage construction progress and deterministic lossless vs. lossy
/// deconstruction salvage (100% metal/hero components; ~60% raw wood/rope).
/// </summary>
public static class ConstructionRules
{
    public const double RawMaterialLossyRetention = 0.60;

    public static int ComputeSalvageQuantity(int investedQuantity, bool isHardwareOrHero, bool lossless)
    {
        if (investedQuantity <= 0) return 0;
        if (lossless || isHardwareOrHero) return investedQuantity;
        if (investedQuantity == 1) return 1;
        return Math.Max(1, (int)Math.Floor(investedQuantity * RawMaterialLossyRetention));
    }

    public static bool IsHardwareOrHeroCode(string? collectiblePathOrCode)
    {
        if (string.IsNullOrEmpty(collectiblePathOrCode)) return false;
        return collectiblePathOrCode.Contains("metalplate-", StringComparison.OrdinalIgnoreCase)
            || collectiblePathOrCode.Contains("anchor-", StringComparison.OrdinalIgnoreCase)
            || collectiblePathOrCode.Contains("cranefoundation", StringComparison.OrdinalIgnoreCase)
            || collectiblePathOrCode.Contains("bellframe", StringComparison.OrdinalIgnoreCase)
            || collectiblePathOrCode.Contains("elevatorframe", StringComparison.OrdinalIgnoreCase)
            || collectiblePathOrCode.Contains("handcartaxle", StringComparison.OrdinalIgnoreCase)
            || collectiblePathOrCode.Contains("sailboatdavit", StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<(string Code, bool IsBlock, int Quantity)> ComputeSalvageDrops(
        IEnumerable<SalvageDropSpec> invested,
        bool lossless)
    {
        var totals = new Dictionary<(string Code, bool IsBlock, bool Hardware), int>();
        foreach (SalvageDropSpec item in invested)
        {
            if (item.Quantity <= 0 || string.IsNullOrEmpty(item.Code)) continue;
            var key = (item.Code, item.IsBlock, item.IsHardwareOrHero);
            totals[key] = totals.TryGetValue(key, out int existing) ? existing + item.Quantity : item.Quantity;
        }

        var result = new List<(string Code, bool IsBlock, int Quantity)>(totals.Count);
        foreach (var kv in totals)
        {
            int qty = ComputeSalvageQuantity(kv.Value, kv.Key.Hardware, lossless);
            if (qty > 0)
            {
                result.Add((kv.Key.Code, kv.Key.IsBlock, qty));
            }
        }
        return result;
    }

    public static IReadOnlyList<(string Code, bool IsBlock, int Quantity)> GetFinishedTimberCraneDrops(
        string? metalPlateCode,
        string? counterweightCode)
    {
        string metal = string.IsNullOrEmpty(metalPlateCode) ? "game:metalplate-tinbronze" : metalPlateCode!;
        var list = new List<(string, bool, int)>
        {
            (metal, false, 3),
            ("game:log-placed-oak-ud", true, 1),
            ("game:plank-oak", false, 6),
            ("game:rope", false, 2),
            ("game:firewood", false, 2)
        };
        if (!string.IsNullOrEmpty(counterweightCode))
        {
            list.Add((counterweightCode!, false, 1));
        }
        return list;
    }

    public static IReadOnlyList<(string Code, bool IsBlock, int Quantity)> GetFinishedElevatorLosslessDrops(string? metalPlateCode)
    {
        string metal = string.IsNullOrEmpty(metalPlateCode) ? "game:metalplate-tinbronze" : metalPlateCode!;
        return new (string, bool, int)[]
        {
            (ModConstants.ModId + ":constructionstarter-elevatorframe", false, 1),
            ("game:plank-oak", false, 4),
            (metal, false, 1),
            ("game:rope", false, 4)
        };
    }

    public static IReadOnlyList<(string Code, bool IsBlock, int Quantity)> GetFinishedHandCartLosslessDrops()
    {
        return new (string, bool, int)[]
        {
            (ModConstants.ModId + ":constructionstarter-handcartaxle", false, 1),
            ("game:plank-oak", false, 8),
            ("game:stick", false, 2)
        };
    }

    public static IReadOnlyList<(string Code, bool IsBlock, int Quantity)> GetHandCartStageDrops(int stage, string? plankCode)
    {
        string plank = string.IsNullOrEmpty(plankCode) ? "game:plank-oak" : plankCode!;
        return stage switch
        {
            2 => new (string, bool, int)[]
            {
                (plank, false, 2),
                ("game:stick", false, 2)
            },
            1 => new (string, bool, int)[]
            {
                (plank, false, 6)
            },
            0 => new (string, bool, int)[]
            {
                (ModConstants.ModId + ":constructionstarter-handcartaxle", false, 1)
            },
            _ => Array.Empty<(string Code, bool IsBlock, int Quantity)>()
        };
    }

    public static IReadOnlyList<(string Code, bool IsBlock, int Quantity)> GetFinishedSailboatDavitLossyDrops(string? metalPlateCode)
    {
        return GetSailboatDavitLossyDrops(2, metalPlateCode);
    }

    public static IReadOnlyList<(string Code, bool IsBlock, int Quantity)> GetSailboatDavitLossyDrops(int stage, string? metalPlateCode)
    {
        string metal = string.IsNullOrEmpty(metalPlateCode) ? "game:metalplate-tinbronze" : metalPlateCode!;
        if (stage <= 1)
        {
            return new (string, bool, int)[]
            {
                (metal, false, 3),
                ("game:plank-oak", false, 4)
            };
        }

        return new (string, bool, int)[]
        {
            (metal, false, 4),
            ("game:plank-oak", false, 6),
            ("game:rope", false, 2)
        };
    }
}
