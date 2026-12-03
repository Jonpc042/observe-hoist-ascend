using System;
using Vintagestory.API.Datastructures;

namespace GalacticStoryCore.Core;

public enum DivingBellWarningLevel
{
    None = 0,
    Low30 = 1,
    Critical10 = 2,
    Depleted = 3
}

public readonly record struct DivingBellTickResult(
    bool ProtectsRider,
    bool LeakingUnsealed,
    DivingBellWarningLevel? NewlyCrossedWarning,
    bool Refilled);

/// <summary>
/// Pure-C# state machine for the Tier 1 Diving Bell pitch caulking seal, 180s air pocket,
/// surface refill, and 30% / 10% / 0% warning thresholds.
/// </summary>
public sealed class DivingBellAirState
{
    public float SealProgress { get; private set; }
    public bool IsSealed => SealProgress >= 0.999f;

    public float AirSeconds { get; private set; } = CraneConfig.DivingBellMaxAirSeconds;
    public float AirRatio => Math.Clamp(AirSeconds / CraneConfig.DivingBellMaxAirSeconds, 0f, 1f);
    public DivingBellWarningLevel LastTriggeredWarning { get; private set; } = DivingBellWarningLevel.None;

    public bool ApplySealProgress(float amount)
    {
        if (amount <= 0f || IsSealed) return false;

        float prev = SealProgress;
        float next = Math.Clamp(prev + amount, 0f, 1f);
        if (next >= 0.999f)
        {
            next = 1f;
        }

        SealProgress = next;
        return SealProgress > prev;
    }

    public DivingBellTickResult Step(float dt, bool isSubmerged, bool hasOccupant)
    {
        return Step(dt, isSubmerged, hasOccupant ? 1 : 0);
    }

    public DivingBellTickResult Step(float dt, bool isSubmerged, int occupantCount)
    {
        int clampedOccupants = Math.Max(0, occupantCount);
        if (dt <= 0f)
        {
            bool protectsNow = isSubmerged && IsSealed && AirSeconds > 0f;
            return new DivingBellTickResult(protectsNow, isSubmerged && !IsSealed && clampedOccupants > 0, null, false);
        }

        if (!isSubmerged)
        {
            bool refilled = false;
            if (IsSealed && AirSeconds < CraneConfig.DivingBellMaxAirSeconds)
            {
                AirSeconds = Math.Min(
                    CraneConfig.DivingBellMaxAirSeconds,
                    AirSeconds + dt * CraneConfig.DivingBellRefillRatePerSec);
                refilled = true;
            }

            float ratio = AirRatio;
            if (ratio > CraneConfig.DivingBellWarnLowRatio)
            {
                LastTriggeredWarning = DivingBellWarningLevel.None;
            }
            else if (ratio > CraneConfig.DivingBellWarnCriticalRatio && LastTriggeredWarning > DivingBellWarningLevel.Low30)
            {
                LastTriggeredWarning = DivingBellWarningLevel.Low30;
            }
            else if (AirSeconds > 0f && LastTriggeredWarning > DivingBellWarningLevel.Critical10)
            {
                LastTriggeredWarning = DivingBellWarningLevel.Critical10;
            }

            return new DivingBellTickResult(false, false, null, refilled);
        }

        if (!IsSealed)
        {
            return new DivingBellTickResult(false, clampedOccupants > 0, null, false);
        }

        if (AirSeconds <= 0f)
        {
            DivingBellWarningLevel? crossed = null;
            if (LastTriggeredWarning < DivingBellWarningLevel.Depleted)
            {
                LastTriggeredWarning = DivingBellWarningLevel.Depleted;
                crossed = DivingBellWarningLevel.Depleted;
            }

            return new DivingBellTickResult(false, false, crossed, false);
        }

        if (clampedOccupants > 0)
        {
            AirSeconds = Math.Max(0f, AirSeconds - dt * clampedOccupants);
        }

        DivingBellWarningLevel tier = ComputeWarningTier(AirSeconds, AirRatio);
        DivingBellWarningLevel? newlyCrossed = null;
        if (tier > LastTriggeredWarning)
        {
            LastTriggeredWarning = tier;
            newlyCrossed = tier;
        }

        return new DivingBellTickResult(AirSeconds > 0f, false, newlyCrossed, false);
    }

    /// <summary>
    /// Conservation of air: smoothly transfers depleted occupant lung oxygen from the sealed bell's air reserve
    /// at up to <see cref="CraneConfig.DivingBellLungRefillRateSecPerSec"/> seconds per second (matching surface speed)
    /// when <paramref name="dt"/> &gt; 0, or instantaneously if <paramref name="dt"/> &lt;= 0.
    /// </summary>
    public float ConsumeAirForLungRefill(
        float currentOxygen,
        float maxOxygen,
        float dt,
        out float newOxygen,
        out DivingBellWarningLevel? newlyCrossedWarning)
    {
        float deficitSeconds = Math.Max(0f, (maxOxygen - currentOxygen) / CraneConfig.PlayerOxygenUnitsPerSecond);
        if (!IsSealed || AirSeconds <= 0f || deficitSeconds <= 0f)
        {
            newOxygen = currentOxygen;
            newlyCrossedWarning = null;
            return 0f;
        }

        float maxTransferSec = dt > 0f
            ? Math.Min(deficitSeconds, dt * CraneConfig.DivingBellLungRefillRateSecPerSec)
            : deficitSeconds;
        float transferredSec = Math.Min(maxTransferSec, AirSeconds);
        AirSeconds = Math.Max(0f, AirSeconds - transferredSec);
        newOxygen = Math.Min(maxOxygen, currentOxygen + transferredSec * CraneConfig.PlayerOxygenUnitsPerSecond);

        DivingBellWarningLevel tier = ComputeWarningTier(AirSeconds, AirRatio);
        if (tier > LastTriggeredWarning)
        {
            LastTriggeredWarning = tier;
            newlyCrossedWarning = tier;
        }
        else
        {
            newlyCrossedWarning = null;
        }

        return transferredSec;
    }

    public float ConsumeAirForLungRefill(
        float currentOxygen,
        float maxOxygen,
        out float newOxygen,
        out DivingBellWarningLevel? newlyCrossedWarning)
    {
        return ConsumeAirForLungRefill(currentOxygen, maxOxygen, 0f, out newOxygen, out newlyCrossedWarning);
    }

    public void ToTreeAttributes(ITreeAttribute tree)
    {
        tree.SetFloat("bellSealProgress", SealProgress);
        tree.SetFloat("bellAirSeconds", AirSeconds);
        tree.SetInt("bellAirWarning", (int)LastTriggeredWarning);
    }

    public void FromTreeAttributes(ITreeAttribute tree)
    {
        float rawSeal = Math.Clamp(tree.GetFloat("bellSealProgress", 0f), 0f, 1f);
        SealProgress = rawSeal >= 0.999f ? 1f : rawSeal;

        AirSeconds = Math.Clamp(
            tree.GetFloat("bellAirSeconds", CraneConfig.DivingBellMaxAirSeconds),
            0f,
            CraneConfig.DivingBellMaxAirSeconds);

        int rawWarn = Math.Clamp(
            tree.GetInt("bellAirWarning", (int)DivingBellWarningLevel.None),
            (int)DivingBellWarningLevel.None,
            (int)DivingBellWarningLevel.Depleted);
        LastTriggeredWarning = (DivingBellWarningLevel)rawWarn;
    }

    private static DivingBellWarningLevel ComputeWarningTier(float airSeconds, float airRatio)
    {
        if (airSeconds <= 0f) return DivingBellWarningLevel.Depleted;
        if (airRatio <= CraneConfig.DivingBellWarnCriticalRatio) return DivingBellWarningLevel.Critical10;
        if (airRatio <= CraneConfig.DivingBellWarnLowRatio) return DivingBellWarningLevel.Low30;
        return DivingBellWarningLevel.None;
    }
}
