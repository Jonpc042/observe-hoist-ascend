namespace Mechanica;

public static class ModConstants
{
    public const string ModId = "mechanica";
    public const string SmokeTestEnvVar = "VS_SMOKE_TEST_TARGET";
    public const string CraneChannelName = ModId + ":crane";
    public const string CraneMountableClass = ModId + ":crane";
    public const string TimberCraneBlockClass = "Mechanica.TimberCrane";
    public const string TimberCraneBlockEntityClass = "Mechanica.TimberCrane";
    public const string TimberCraneBlockCode = ModId + ":timbercrane-north";

    public const string HoistCageMountableClass = ModId + ":hoistcage";
    public const string HoistCageEntityClass = "Mechanica.HoistCage";
    public const string HoistCageItemClass = "Mechanica.ItemHoistCage";
    public const string ElevatorCageCode = ModId + ":hoistcage-elevator";
    public const string DivingBellCode = ModId + ":hoistcage-divingbell";
}
