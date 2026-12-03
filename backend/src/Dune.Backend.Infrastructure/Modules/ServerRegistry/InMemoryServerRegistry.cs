using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Dune.Backend.Application.Modules.ServerRegistry;
using Dune.Backend.Domain.Modules.ServerRegistry;

namespace Dune.Backend.Infrastructure.Modules.ServerRegistry;

/// <summary>
/// Development-only registry. Server records and token hashes are held in memory and disappear
/// when the API process exits. Replace with a durable adapter before production use.
/// </summary>
public sealed class InMemoryServerRegistry : IServerRegistry
{
    private readonly ConcurrentDictionary<Guid, StoredServer> _servers = new();

    public ServerRegistrationResult Register(RegisterServerCommand command, DateTimeOffset nowUtc, int heartbeatIntervalSeconds)
    {
        var id = ServerId.New();
        var accessToken = CreateAccessToken();
        var tokenHash = HashToken(accessToken);
        var server = new ServerInstance(
            id,
            command.Type,
            command.RegionId,
            command.BuildVersion,
            command.Capabilities,
            command.MaxPlayers,
            nowUtc);

        if (!_servers.TryAdd(id.Value, new StoredServer(server, tokenHash)))
        {
            throw new InvalidOperationException("A duplicate server ID was generated.");
        }

        return new ServerRegistrationResult(
            id.ToString(),
            accessToken,
            ServerLifecycleState.Registering.ToString(),
            heartbeatIntervalSeconds,
            nowUtc);
    }

    public ServerHeartbeatResult RecordHeartbeat(
        ServerId serverId,
        string accessToken,
        ServerHeartbeatCommand command,
        DateTimeOffset receivedAtUtc)
    {
        if (!_servers.TryGetValue(serverId.Value, out var stored))
        {
            throw new KeyNotFoundException("The server ID is not registered.");
        }

        var presentedHash = HashToken(accessToken);
        if (!CryptographicOperations.FixedTimeEquals(stored.AccessTokenHash, presentedHash))
        {
            throw new UnauthorizedAccessException("The server credential is invalid.");
        }

        stored.Server.ApplyHeartbeat(command.Health, command.IsReady, command.CurrentPlayers, receivedAtUtc);
        return new ServerHeartbeatResult(stored.Server.CreateSnapshot());
    }

    public int MarkStaleServers(DateTimeOffset nowUtc, TimeSpan staleAfter)
    {
        var markedStale = 0;
        foreach (var stored in _servers.Values)
        {
            if (stored.Server.MarkStaleIfNeeded(nowUtc, staleAfter))
            {
                markedStale++;
            }
        }

        return markedStale;
    }

    private static string CreateAccessToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static byte[] HashToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private sealed record StoredServer(ServerInstance Server, byte[] AccessTokenHash);
}
