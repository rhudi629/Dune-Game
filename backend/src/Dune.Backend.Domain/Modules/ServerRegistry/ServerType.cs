namespace Dune.Backend.Domain.Modules.ServerRegistry;

/// <summary>
/// High-level workload classification. Add values only when a real
/// server workload requires them.
/// </summary>
public enum ServerType
{
    PersistentWorld = 1,
    Duel = 2,
    Test = 3
}
