using Dune.Backend.Application.Modules.ServerRegistry;
using Dune.Backend.Domain.Modules.ServerRegistry;
using Dune.Backend.Infrastructure.Modules.ServerRegistry;
using Xunit;

namespace Dune.Backend.Tests;

public sealed class InMemoryServerRegistryTests
{
    private static readonly DateTimeOffset RegisteredAt = new(2026, 12, 3, 5, 0, 0, TimeSpan.FromHours(5));

    [Fact]
    public async Task ValidHeartbeatAfterStalePeriodRecordsRecoveryAndUnhealthyServerCannotAcceptPlayers()
    {
        var registry = new InMemoryServerRegistry();
        var registration = await registry.RegisterAsync(
            new RegisterServerCommand(ServerType.Test, "test-region", "test-build", 10, []),
            RegisteredAt,
            heartbeatIntervalSeconds: 15);
        Assert.Equal(TimeSpan.Zero, registration.RegisteredAtUtc.Offset);
        var serverId = new ServerId(Guid.ParseExact(registration.ServerId, "N"));

        var healthy = await registry.RecordHeartbeatAsync(
            serverId,
            registration.AccessToken,
            new ServerHeartbeatCommand(ServerHealthStatus.Healthy, true, 0),
            RegisteredAt.AddSeconds(1));
        Assert.True(healthy.Server.CanAcceptPlayers);

        var staleSince = RegisteredAt.AddMinutes(2);
        Assert.Equal(1, await registry.MarkStaleServersAsync(staleSince, TimeSpan.FromMinutes(1)));
        var stale = await registry.RecordHeartbeatAsync(
            serverId,
            registration.AccessToken,
            new ServerHeartbeatCommand(ServerHealthStatus.Unhealthy, true, 0),
            staleSince.AddSeconds(1));

        Assert.False(stale.Server.CanAcceptPlayers);
        Assert.Equal(staleSince.AddSeconds(1), stale.Server.LastRecoveredAtUtc);
        Assert.Equal(TimeSpan.Zero, stale.Server.LastHeartbeatUtc.Offset);
        Assert.Null(stale.Server.StaleSinceUtc);
        Assert.Equal(ServerLifecycleState.Unhealthy, stale.Server.LifecycleState);

        Assert.Equal(0, await registry.MarkStaleServersAsync(staleSince.AddMinutes(1), TimeSpan.FromMinutes(1)));
        Assert.False(stale.Server.CanAcceptPlayers);
    }
}
