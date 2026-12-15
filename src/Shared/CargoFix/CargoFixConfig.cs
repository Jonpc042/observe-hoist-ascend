#if CARGOFIX_HOST_MECHANICA
namespace Mechanica.EmbeddedCargoFix;
#else
namespace CargoFix.Runtime;
#endif

/// <summary>
/// Configuration separating objective Vanilla Bugfixes (default true) from
/// Vanilla Behavior Tweaks (default false in standalone Cargo Fix, always true in Mechanica).
/// </summary>
internal sealed class CargoFixConfig
{
    // Objective Vanilla Bugfixes
    public bool EnableStowedCrateControlFixes { get; set; } = true;
    public bool EnableStowedOpenCrateContentsRender { get; set; } = true;
    public bool EnableStowedContainerInfoText { get; set; } = true;
    public bool EnableStowedContainerAnimations { get; set; } = true;

    // Vanilla Behavior Tweaks (opt-in in standalone; forced true in Mechanica)
    public bool EnableBoatableBarrels { get; set; } = false;
    public bool EnableRotatableStowedCargo { get; set; } = false;

    public static CargoFixConfig CreateStandaloneDefault() => new()
    {
        EnableStowedCrateControlFixes = true,
        EnableStowedOpenCrateContentsRender = true,
        EnableStowedContainerInfoText = true,
        EnableStowedContainerAnimations = true,
        EnableBoatableBarrels = false,
        EnableRotatableStowedCargo = false
    };

    public static CargoFixConfig CreateMechanicaDefault() => new()
    {
        EnableStowedCrateControlFixes = true,
        EnableStowedOpenCrateContentsRender = true,
        EnableStowedContainerInfoText = true,
        EnableStowedContainerAnimations = true,
        EnableBoatableBarrels = true,
        EnableRotatableStowedCargo = true
    };
}
