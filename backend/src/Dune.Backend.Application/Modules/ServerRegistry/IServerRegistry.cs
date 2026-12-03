using Dune.Backend.Domain.Modules.ServerRegistry;

namespace Dune.Backend.Application.Modules.ServerRegistry;

/// <summary>Persistence boundary for registered dedicated-server processes.</summary>
public interface IServerRegistry
{
    Task<ServerRegistrationResult> RegisterAsync(
        RegisterServerCommand command,
        DateTimeOffset nowUtc,
        int heartbeatIntervalSeconds,
        CancellationToken cancellationToken = default);

    Task<ServerHeartbeatResult> RecordHeartbeatAsync(
        ServerId serverId,
        string accessToken,
        ServerHeartbeatCommand command,
        DateTimeOffset receivedAtUtc,
        CancellationToken cancellationToken = default);

    Task<int> MarkStaleServersAsync(
        DateTimeOffset nowUtc,
        TimeSpan staleAfter,
        CancellationToken cancellationToken = default);
}
