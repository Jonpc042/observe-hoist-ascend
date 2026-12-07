namespace Mechanica.Cargo;

/// <summary>
/// Conceptual split between fillable Container Cargo and Equipment/Rig Cargo.
/// </summary>
public enum CargoKind
{
    Container,
    Equipment
}

/// <summary>
/// The three universal Cargo lifecycle states defined in docs/architecture/cargo-system.md.
/// </summary>
public enum CargoLifecycleState
{
    Placed,
    Stowed,
    Suspended
}

/// <summary>
/// Handling/weight class governing which Carriers and Hooks can transport the Cargo.
/// </summary>
public enum CargoHandlingTier
{
    /// <summary>Empty containers, baskets, loose inventory items.</summary>
    HandCarriable = 0,
    /// <summary>Filled single-block containers, Elevator Cages, Diving Bells.</summary>
    CartAndHoist = 1,
    /// <summary>Heavy industrial, salvage, and rocketry assemblies requiring a crane/gantry Hook.</summary>
    HoistOnly = 2
}

/// <summary>
/// Rope sling / Cargo Harness profile rendered while Cargo is Suspended from a Hook.
/// </summary>
public enum SlingVisualProfile
{
    None = 0,
    BoxCrate = 1,
    Barrel = 2,
    StorageVessel = 3,
    BuiltInShackle = 4,
    IrregularNet = 5
}

/// <summary>
/// Distinguishes extractable Cargo from non-cargo mounted Fixtures inside Carrier slots.
/// </summary>
public enum SlotContentRole
{
    Empty,
    Cargo,
    Fixture
}

public readonly record struct CargoDescriptor(
    CargoKind Kind,
    CargoHandlingTier Tier,
    string CategoryCode,
    SlingVisualProfile SlingProfile,
    bool RequiresTwoBlocksHigh,
    bool AllowsMountedUseWhileSuspended);
