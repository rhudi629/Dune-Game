namespace Dune.Backend.Domain.Modules.ServerRegistry;

/// <summary>An immutable view of a registered server process.</summary>
public sealed record ServerSnapshot(
    ServerId Id,
    ServerType Type,
    string RegionId,
    string BuildVersion,
    IReadOnlyList<string> Capabilities,
    ServerLifecycleState LifecycleState,
    ServerHealthStatus Health,
    bool IsReady,
    bool IsStale,
    int CurrentPlayers,
    int MaxPlayers,
    int AvailableSlots,
    bool CanAcceptPlayers,
    DateTimeOffset RegisteredAtUtc,
    DateTimeOffset LastHeartbeatUtc,
    DateTimeOffset? StaleSinceUtc,
    DateTimeOffset? LastRecoveredAtUtc);
