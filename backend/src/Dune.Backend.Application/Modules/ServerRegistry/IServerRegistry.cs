using Dune.Backend.Domain.Modules.ServerRegistry;

namespace Dune.Backend.Application.Modules.ServerRegistry;

public interface IServerRegistry
{
    ServerRegistrationResult Register(RegisterServerCommand command, DateTimeOffset nowUtc, int heartbeatIntervalSeconds);

    ServerHeartbeatResult RecordHeartbeat(
        ServerId serverId,
        string accessToken,
        ServerHeartbeatCommand command,
        DateTimeOffset receivedAtUtc);

    int MarkStaleServers(DateTimeOffset nowUtc, TimeSpan staleAfter);
}
