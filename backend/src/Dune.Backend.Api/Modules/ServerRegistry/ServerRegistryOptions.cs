namespace Dune.Backend.Api.Modules.ServerRegistry;

public sealed class ServerRegistryOptions
{
    public string? BootstrapKey { get; set; }
    public int HeartbeatIntervalSeconds { get; set; } = 15;
    public int StaleAfterSeconds { get; set; } = 45;
}
