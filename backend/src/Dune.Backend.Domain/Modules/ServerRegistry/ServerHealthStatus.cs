namespace Dune.Backend.Domain.Modules.ServerRegistry;

/// <summary>Health reported by the server process itself. This is separate from its control-plane lifecycle state.</summary>
public enum ServerHealthStatus
{
    Starting = 1,
    Healthy = 2,
    Degraded = 3,
    Unhealthy = 4
}
