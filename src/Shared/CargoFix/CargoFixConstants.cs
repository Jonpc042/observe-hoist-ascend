#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

internal static class CargoFixConstants
{
    public const int PatchVersion = 5;
    public const int ProtocolVersion = 1;

    public const string StandaloneModId = "cargofix";
    public const string MechanicaModId = "mechanica";
    public const string NetworkChannelName = "oha:cargofix";
    public const string HarmonyId = "oha.cargofix.harmony";
    public const string BoatableBarrelBehaviorName = "CargoFix.BoatableBarrel";
    public const string StowedLidAnimPrefix = "cargofix-lidopen-";
    public const string SlotElementPrefixPrefix = "cfslot";
    public const string SlotRotationAttributeKey = "ohaSlotRotY";

    public const string BarrelTreeAttributeKey = "ohaBarrelTree";
    public const string LegacyBarrelTreeAttributeKey = "mechanicaBarrelTree";

    public const string ObjectCacheCandidatesKey = "oha.cargofix.candidates";
    public const string ObjectCacheActiveRuntimeKey = "oha.cargofix.activeRuntime";
    public const string ObjectCacheInputSuppressorsKey = "oha.cargofix.inputSuppressors";
    public const string ObjectCacheNonDetachablePredicatesKey = "oha.cargofix.nonDetachablePredicates";

    public const string AppDomainHarmonyLockKey = "oha.cargofix.harmonyLock";
    public const string AppDomainHarmonyStateKey = "oha.cargofix.harmonyState";
}
