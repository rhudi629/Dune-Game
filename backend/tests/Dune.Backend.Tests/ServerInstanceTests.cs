using System.Reflection;
using Dune.Backend.Domain.Modules.ServerRegistry;
using Xunit;

namespace Dune.Backend.Tests;

public sealed class ServerInstanceTests
{
    [Fact]
    public void StaleServerIsUnhealthyAndIneligibleUntilHeartbeatRecoversIt()
    {
        var registeredAt = new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);
        var server = new ServerInstance(
            ServerId.New(),
            ServerType.Test,
            "test-region",
            "test-build",
            [],
            10,
            registeredAt);

        server.ApplyHeartbeat(ServerHealthStatus.Healthy, true, 0, registeredAt.AddSeconds(1));
        Assert.True(server.CreateSnapshot().CanAcceptPlayers);

        var staleSince = registeredAt.AddMinutes(2);
        Assert.True(server.MarkStaleIfNeeded(staleSince, TimeSpan.FromMinutes(1)));
        var stale = server.CreateSnapshot();
        Assert.True(stale.IsStale);
        Assert.Equal(ServerHealthStatus.Unhealthy, stale.Health);
        Assert.Equal(staleSince, stale.StaleSinceUtc);
        Assert.False(stale.CanAcceptPlayers);

        Assert.False(server.MarkStaleIfNeeded(staleSince.AddSeconds(10), TimeSpan.FromMinutes(1)));
        Assert.Equal(staleSince, server.CreateSnapshot().StaleSinceUtc);

        var recoveredAt = staleSince.AddSeconds(20);
        server.ApplyHeartbeat(ServerHealthStatus.Healthy, true, 0, recoveredAt);
        var recovered = server.CreateSnapshot();
        Assert.False(recovered.IsStale);
        Assert.Null(recovered.StaleSinceUtc);
        Assert.Equal(recoveredAt, recovered.LastRecoveredAtUtc);
        Assert.True(recovered.CanAcceptPlayers);
    }

    [Theory]
    [InlineData(ServerLifecycleState.Draining)]
    [InlineData(ServerLifecycleState.Quarantined)]
    public void HealthyHeartbeatPreservesOperatorControlledLifecycle(ServerLifecycleState lifecycle)
    {
        var (server, registeredAt) = CreateServer();
        SetLifecycleState(server, lifecycle);

        server.ApplyHeartbeat(ServerHealthStatus.Healthy, true, 0, registeredAt.AddMinutes(1));

        var snapshot = server.CreateSnapshot();
        Assert.Equal(lifecycle, snapshot.LifecycleState);
        Assert.Equal(ServerHealthStatus.Healthy, snapshot.Health);
        Assert.False(snapshot.CanAcceptPlayers);
    }

    [Theory]
    [InlineData(ServerLifecycleState.Stopping)]
    [InlineData(ServerLifecycleState.Stopped)]
    public void StoppingAndStoppedServersRejectHeartbeats(ServerLifecycleState lifecycle)
    {
        var (server, registeredAt) = CreateServer();
        SetLifecycleState(server, lifecycle);

        Assert.Throws<InvalidOperationException>(() =>
            server.ApplyHeartbeat(ServerHealthStatus.Healthy, true, 0, registeredAt.AddMinutes(1)));
        Assert.Equal(lifecycle, server.CreateSnapshot().LifecycleState);
    }

    [Fact]
    public void StaleDetectionPreservesDrainingAndDoesNotMakeServerEligible()
    {
        var (server, registeredAt) = CreateServer();
        SetLifecycleState(server, ServerLifecycleState.Draining);
        server.ApplyHeartbeat(ServerHealthStatus.Healthy, true, 0, registeredAt.AddSeconds(1));

        Assert.True(server.MarkStaleIfNeeded(registeredAt.AddMinutes(2), TimeSpan.FromMinutes(1)));

        var snapshot = server.CreateSnapshot();
        Assert.Equal(ServerLifecycleState.Draining, snapshot.LifecycleState);
        Assert.Equal(ServerHealthStatus.Unhealthy, snapshot.Health);
        Assert.True(snapshot.IsStale);
        Assert.False(snapshot.CanAcceptPlayers);
    }

    [Theory]
    [InlineData(ServerLifecycleState.Quarantined)]
    [InlineData(ServerLifecycleState.Stopping)]
    [InlineData(ServerLifecycleState.Stopped)]
    public void StaleDetectionExcludesQuarantinedAndTerminalServers(ServerLifecycleState lifecycle)
    {
        var (server, registeredAt) = CreateServer();
        SetLifecycleState(server, lifecycle);

        Assert.False(server.MarkStaleIfNeeded(registeredAt.AddMinutes(2), TimeSpan.FromMinutes(1)));

        var snapshot = server.CreateSnapshot();
        Assert.Equal(lifecycle, snapshot.LifecycleState);
        Assert.Equal(ServerHealthStatus.Starting, snapshot.Health);
        Assert.False(snapshot.IsStale);
        Assert.Null(snapshot.StaleSinceUtc);
    }

    private static (ServerInstance Server, DateTimeOffset RegisteredAt) CreateServer()
    {
        var registeredAt = new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);
        return (
            new ServerInstance(
                ServerId.New(),
                ServerType.Test,
                "test-region",
                "test-build",
                [],
                10,
                registeredAt),
            registeredAt);
    }

    private static void SetLifecycleState(ServerInstance server, ServerLifecycleState lifecycle)
    {
        var field = typeof(ServerInstance).GetField("_lifecycleState", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The lifecycle state field was not found.");
        field.SetValue(server, lifecycle);
    }
}
