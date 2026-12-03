using Dune.Backend.Domain.Modules.ServerRegistry;

namespace Dune.Backend.Application.Modules.ServerRegistry;

public sealed record RegisterServerCommand(
    ServerType Type,
    string RegionId,
    string BuildVersion,
    int MaxPlayers,
    IReadOnlyList<string> Capabilities);

public sealed record ServerHeartbeatCommand(
    ServerHealthStatus Health,
    bool IsReady,
    int CurrentPlayers);

/// <summary>The access token is returned only as part of the registration response.</summary>
public sealed record ServerRegistrationResult(
    string ServerId,
    string AccessToken,
    string LifecycleState,
    int HeartbeatIntervalSeconds,
    DateTimeOffset RegisteredAtUtc);

public sealed record ServerHeartbeatResult(ServerSnapshot Server);
