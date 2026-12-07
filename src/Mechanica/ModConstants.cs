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

    public const string TimberCraneSiteBlockClass = "Mechanica.TimberCraneSite";
    public const string TimberCraneSiteBlockEntityClass = "Mechanica.TimberCraneSite";
    public const string TimberCraneSiteBlockCode = ModId + ":timbercranesite-north";

    public const string HoistCageMountableClass = ModId + ":hoistcage";
    public const string HoistCageEntityClass = "Mechanica.HoistCage";
    public const string HoistCageItemClass = "Mechanica.ItemHoistCage";
    public const string ElevatorCageCode = ModId + ":hoistcage-elevator";
    public const string DivingBellCode = ModId + ":hoistcage-divingbell";

    public const string ConstructionEntityClass = "Mechanica.Construction";
    public const string ConstructionStarterItemClass = "Mechanica.ItemConstructionStarter";
    public const string ConstructionCartCode = ModId + ":construction-handcart";
    public const string ConstructionElevatorCode = ModId + ":construction-elevator";
    public const string ConstructionDivingBellCode = ModId + ":construction-divingbell";

    public const string HandCartEntityClass = "Mechanica.HandCart";
    public const string HandCartEntityCode = ModId + ":handcart";

    public const string SailboatDavitItemClass = "Mechanica.ItemSailboatDavit";
    public const string SailboatDavitBehaviorName = ModId + ":sailboatdavit";
    public const string SailboatDavitStage0Code = ModId + ":sailboatdavit-stage0";
    public const string SailboatDavitStage1Code = ModId + ":sailboatdavit-stage1";
    public const string SailboatDavitStage2Code = ModId + ":sailboatdavit-stage2";
    public const string DavitSawBehaviorName = "Mechanica.DavitSaw";
}
