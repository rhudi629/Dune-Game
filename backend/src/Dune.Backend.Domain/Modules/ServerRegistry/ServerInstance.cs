namespace Dune.Backend.Domain.Modules.ServerRegistry;

/// <summary>
/// One running dedicated-server process. State changes are synchronized because heartbeats
/// and the stale-server monitor can update the same instance concurrently.
/// </summary>
public sealed class ServerInstance
{
    private readonly object _sync = new();
    private readonly string[] _capabilities;

    private ServerLifecycleState _lifecycleState = ServerLifecycleState.Registering;
    private ServerHealthStatus _health = ServerHealthStatus.Starting;
    private bool _isReady;
    private bool _isStale;
    private int _currentPlayers;
    private DateTimeOffset _lastHeartbeatUtc;
    private DateTimeOffset? _staleSinceUtc;
    private DateTimeOffset? _lastRecoveredAtUtc;

    public ServerInstance(
        ServerId id,
        ServerType type,
        string regionId,
        string buildVersion,
        IEnumerable<string> capabilities,
        int maxPlayers,
        DateTimeOffset registeredAtUtc)
    {
        if (id.IsEmpty) throw new ArgumentException("A server ID is required.", nameof(id));
        if (string.IsNullOrWhiteSpace(regionId)) throw new ArgumentException("A region ID is required.", nameof(regionId));
        if (string.IsNullOrWhiteSpace(buildVersion)) throw new ArgumentException("A build version is required.", nameof(buildVersion));
        if (maxPlayers is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(maxPlayers));

        Id = id;
        Type = type;
        RegionId = regionId;
        BuildVersion = buildVersion;
        _capabilities = capabilities.ToArray();
        MaxPlayers = maxPlayers;
        RegisteredAtUtc = registeredAtUtc.ToUniversalTime();
        _lastHeartbeatUtc = RegisteredAtUtc;
    }

    public ServerId Id { get; }
    public ServerType Type { get; }
    public string RegionId { get; }
    public string BuildVersion { get; }
    public int MaxPlayers { get; }
    public DateTimeOffset RegisteredAtUtc { get; }

    public void ApplyHeartbeat(ServerHealthStatus health, bool isReady, int currentPlayers, DateTimeOffset receivedAtUtc)
    {
        if (currentPlayers < 0 || currentPlayers > MaxPlayers)
        {
            throw new ArgumentOutOfRangeException(nameof(currentPlayers), "Current player count must be between zero and the registered maximum.");
        }

        lock (_sync)
        {
            if (_lifecycleState is ServerLifecycleState.Stopped or ServerLifecycleState.Stopping)
            {
                throw new InvalidOperationException("This server is not allowed to resume heartbeats in its current lifecycle state.");
            }

            receivedAtUtc = receivedAtUtc.ToUniversalTime();
            if (_isStale)
            {
                _lastRecoveredAtUtc = receivedAtUtc;
            }

            _health = health;
            _isReady = isReady;
            _currentPlayers = currentPlayers;
            _lastHeartbeatUtc = receivedAtUtc;
            _isStale = false;
            _staleSinceUtc = null;

            if (_lifecycleState is not (ServerLifecycleState.Draining or ServerLifecycleState.Quarantined))
            {
                _lifecycleState = health switch
                {
                    ServerHealthStatus.Unhealthy => ServerLifecycleState.Unhealthy,
                    ServerHealthStatus.Healthy when isReady => ServerLifecycleState.Ready,
                    _ => ServerLifecycleState.Starting
                };
            }
        }
    }

    public bool MarkStaleIfNeeded(DateTimeOffset nowUtc, TimeSpan staleAfter)
    {
        lock (_sync)
        {
            if (_isStale || _lifecycleState is ServerLifecycleState.Stopped or ServerLifecycleState.Stopping or ServerLifecycleState.Quarantined)
            {
                return false;
            }

            nowUtc = nowUtc.ToUniversalTime();
            if (nowUtc - _lastHeartbeatUtc < staleAfter)
            {
                return false;
            }

            _isStale = true;
            _health = ServerHealthStatus.Unhealthy;
            _staleSinceUtc = nowUtc;
            return true;
        }
    }

    public ServerSnapshot CreateSnapshot()
    {
        lock (_sync)
        {
            var availableSlots = Math.Max(0, MaxPlayers - _currentPlayers);
            var canAcceptPlayers = _lifecycleState == ServerLifecycleState.Ready
                && _health == ServerHealthStatus.Healthy
                && _isReady
                && !_isStale
                && availableSlots > 0;

            return new ServerSnapshot(
                Id,
                Type,
                RegionId,
                BuildVersion,
                Array.AsReadOnly(_capabilities),
                _lifecycleState,
                _health,
                _isReady,
                _isStale,
                _currentPlayers,
                MaxPlayers,
                availableSlots,
                canAcceptPlayers,
                RegisteredAtUtc,
                _lastHeartbeatUtc,
                _staleSinceUtc,
                _lastRecoveredAtUtc);
        }
    }
}
