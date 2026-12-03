namespace Dune.Backend.Domain.Modules.ServerRegistry;

/// <summary>
/// Control-plane lifecycle, distinct from the process health result.
/// </summary>
public enum ServerLifecycleState
{
    Requested = 1,
    Provisioning = 2,
    Starting = 3,
    Registering = 4,
    Ready = 5,
    Draining = 6,
    Stopping = 7,
    Stopped = 8,
    Unhealthy = 9,
    Quarantined = 10
}
