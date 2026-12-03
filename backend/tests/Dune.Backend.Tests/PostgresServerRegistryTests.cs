using Dune.Backend.Application.Modules.ServerRegistry;
using Dune.Backend.Domain.Modules.ServerRegistry;
using Dune.Backend.Infrastructure.Database;
using Dune.Backend.Infrastructure.Modules.ServerRegistry;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Dune.Backend.Tests;

public sealed class PostgresServerRegistryTests(PostgresServerRegistryFixture fixture)
    : IClassFixture<PostgresServerRegistryFixture>, IAsyncLifetime
{
    private static readonly DateTimeOffset RegisteredAt = new(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);
    private readonly PostgresServerRegistry _registry = new(fixture.DataSource);

    public Task InitializeAsync() => fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task RegistrationAndHealthyHeartbeatPreserveExpectedReadinessAndCapacityValidation()
    {
        var registration = await RegisterAsync();
        Assert.False(string.IsNullOrWhiteSpace(registration.AccessToken));
        Assert.Equal(nameof(ServerLifecycleState.Registering), registration.LifecycleState);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _registry.RecordHeartbeatAsync(
            ParseId(registration),
            "wrong-token",
            new ServerHeartbeatCommand(ServerHealthStatus.Healthy, true, 0),
            RegisteredAt.AddSeconds(1)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _registry.RecordHeartbeatAsync(
            ParseId(registration),
            registration.AccessToken,
            new ServerHeartbeatCommand(ServerHealthStatus.Healthy, true, 11),
            RegisteredAt.AddSeconds(2)));

        var result = await _registry.RecordHeartbeatAsync(
            ParseId(registration),
            registration.AccessToken,
            new ServerHeartbeatCommand(ServerHealthStatus.Healthy, true, 3),
            RegisteredAt.AddSeconds(3));

        Assert.Equal(ServerLifecycleState.Ready, result.Server.LifecycleState);
        Assert.Equal(ServerHealthStatus.Healthy, result.Server.Health);
        Assert.Equal(7, result.Server.AvailableSlots);
        Assert.True(result.Server.CanAcceptPlayers);
        Assert.Null(result.Server.StaleSinceUtc);
        Assert.Null(result.Server.LastRecoveredAtUtc);
    }

    [Theory]
    [InlineData(ServerLifecycleState.Draining)]
    [InlineData(ServerLifecycleState.Quarantined)]
    public async Task HealthyHeartbeatDoesNotOverrideOperatorControlledLifecycle(ServerLifecycleState lifecycle)
    {
        var registration = await RegisterAsync();
        var serverId = ParseId(registration);
        await SetLifecycleAsync(serverId, lifecycle);

        var result = await _registry.RecordHeartbeatAsync(
            serverId,
            registration.AccessToken,
            new ServerHeartbeatCommand(ServerHealthStatus.Healthy, true, 0),
            RegisteredAt.AddMinutes(1));

        Assert.Equal(lifecycle, result.Server.LifecycleState);
        Assert.Equal(ServerHealthStatus.Healthy, result.Server.Health);
        Assert.False(result.Server.CanAcceptPlayers);
    }

    [Theory]
    [InlineData(ServerLifecycleState.Stopping)]
    [InlineData(ServerLifecycleState.Stopped)]
    public async Task StoppingAndStoppedServersRejectHeartbeats(ServerLifecycleState lifecycle)
    {
        var registration = await RegisterAsync();
        var serverId = ParseId(registration);
        await SetLifecycleAsync(serverId, lifecycle);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _registry.RecordHeartbeatAsync(
            serverId,
            registration.AccessToken,
            new ServerHeartbeatCommand(ServerHealthStatus.Healthy, true, 0),
            RegisteredAt.AddMinutes(1)));

        Assert.Equal(lifecycle, (await ReadStateAsync(serverId)).LifecycleState);
    }

    [Fact]
    public async Task StaleDetectionMarksHealthAndRecordsOnlyTheFirstStaleTimestamp()
    {
        var registration = await RegisterAsync();
        var staleSince = RegisteredAt.AddMinutes(2);

        Assert.Equal(1, await _registry.MarkStaleServersAsync(staleSince, TimeSpan.FromMinutes(1)));
        var firstStaleTimestamp = await ReadStaleSinceAsync(ParseId(registration));

        Assert.Equal(staleSince, firstStaleTimestamp);
        Assert.Equal(0, await _registry.MarkStaleServersAsync(staleSince.AddSeconds(10), TimeSpan.FromMinutes(1)));
        Assert.Equal(firstStaleTimestamp, await ReadStaleSinceAsync(ParseId(registration)));

        var state = await ReadStateAsync(ParseId(registration));
        Assert.True(state.IsStale);
        Assert.Equal(ServerHealthStatus.Unhealthy, state.Health);
        Assert.Equal(ServerLifecycleState.Registering, state.LifecycleState);
    }

    [Fact]
    public async Task ValidHeartbeatRecoversStaleServerAndRecordsRecoveryTimestamp()
    {
        var registration = await RegisterAsync();
        var serverId = ParseId(registration);
        var staleSince = RegisteredAt.AddMinutes(2);
        var recoveredAt = staleSince.AddSeconds(20);
        await _registry.MarkStaleServersAsync(staleSince, TimeSpan.FromMinutes(1));

        var result = await _registry.RecordHeartbeatAsync(
            serverId,
            registration.AccessToken,
            new ServerHeartbeatCommand(ServerHealthStatus.Healthy, true, 0),
            recoveredAt);

        Assert.False(result.Server.IsStale);
        Assert.Null(result.Server.StaleSinceUtc);
        Assert.Equal(recoveredAt, result.Server.LastRecoveredAtUtc);
        Assert.Equal(ServerLifecycleState.Ready, result.Server.LifecycleState);
        Assert.True(result.Server.CanAcceptPlayers);
    }

    [Fact]
    public async Task StaleDetectionPreservesDrainingAndDoesNotProcessTerminalOrQuarantinedServers()
    {
        var draining = await RegisterAsync();
        var stopping = await RegisterAsync();
        var stopped = await RegisterAsync();
        var quarantined = await RegisterAsync();
        await SetLifecycleAsync(ParseId(draining), ServerLifecycleState.Draining);
        await SetLifecycleAsync(ParseId(stopping), ServerLifecycleState.Stopping);
        await SetLifecycleAsync(ParseId(stopped), ServerLifecycleState.Stopped);
        await SetLifecycleAsync(ParseId(quarantined), ServerLifecycleState.Quarantined);

        Assert.Equal(1, await _registry.MarkStaleServersAsync(
            RegisteredAt.AddMinutes(2),
            TimeSpan.FromMinutes(1)));

        var drainingState = await ReadStateAsync(ParseId(draining));
        Assert.Equal(ServerLifecycleState.Draining, drainingState.LifecycleState);
        Assert.Equal(ServerHealthStatus.Unhealthy, drainingState.Health);
        Assert.True(drainingState.IsStale);

        foreach (var (registration, expectedLifecycle) in new[]
        {
            (stopping, ServerLifecycleState.Stopping),
            (stopped, ServerLifecycleState.Stopped),
            (quarantined, ServerLifecycleState.Quarantined)
        })
        {
            var state = await ReadStateAsync(ParseId(registration));
            Assert.False(state.IsStale);
            Assert.Null(state.StaleSinceUtc);
            Assert.Equal(ServerHealthStatus.Healthy, state.Health);
            Assert.Equal(expectedLifecycle, state.LifecycleState);
        }
    }

    [Fact]
    public async Task UnhealthyHeartbeatCannotAcceptPlayers()
    {
        var registration = await RegisterAsync();
        var result = await _registry.RecordHeartbeatAsync(
            ParseId(registration),
            registration.AccessToken,
            new ServerHeartbeatCommand(ServerHealthStatus.Unhealthy, true, 0),
            RegisteredAt.AddSeconds(1));

        Assert.Equal(ServerLifecycleState.Unhealthy, result.Server.LifecycleState);
        Assert.False(result.Server.CanAcceptPlayers);
    }

    private async Task<ServerRegistrationResult> RegisterAsync() =>
        await _registry.RegisterAsync(
            new RegisterServerCommand(ServerType.Test, "test-region", "test-build", 10, []),
            RegisteredAt,
            heartbeatIntervalSeconds: 15);

    private async Task SetLifecycleAsync(ServerId serverId, ServerLifecycleState lifecycle)
    {
        await using var connection = await fixture.DataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            UPDATE dune_control.server_processes
            SET lifecycle_state = @lifecycle_state,
                health_status = @health_status,
                is_ready = TRUE,
                last_heartbeat_utc = @last_heartbeat_utc
            WHERE server_id = @server_id;
            """, connection);
        command.Parameters.AddWithValue("lifecycle_state", (short)lifecycle);
        command.Parameters.AddWithValue("health_status", (short)ServerHealthStatus.Healthy);
        command.Parameters.AddWithValue("last_heartbeat_utc", RegisteredAt.UtcDateTime);
        command.Parameters.AddWithValue("server_id", serverId.Value);

        await command.ExecuteNonQueryAsync();
    }

    private async Task<DateTimeOffset?> ReadStaleSinceAsync(ServerId serverId)
    {
        await using var connection = await fixture.DataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT stale_since_utc FROM dune_control.server_processes WHERE server_id = @server_id;",
            connection);
        command.Parameters.AddWithValue("server_id", serverId.Value);
        var value = await command.ExecuteScalarAsync();
        return value is DateTime timestamp
            ? new DateTimeOffset(DateTime.SpecifyKind(timestamp, DateTimeKind.Utc))
            : null;
    }

    private async Task<ServerRecordState> ReadStateAsync(ServerId serverId)
    {
        await using var connection = await fixture.DataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            SELECT lifecycle_state, health_status, is_stale, stale_since_utc
            FROM dune_control.server_processes
            WHERE server_id = @server_id;
            """, connection);
        command.Parameters.AddWithValue("server_id", serverId.Value);

        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return new ServerRecordState(
            (ServerLifecycleState)reader.GetInt16(0),
            (ServerHealthStatus)reader.GetInt16(1),
            reader.GetBoolean(2),
            reader.IsDBNull(3)
                ? null
                : new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime(3), DateTimeKind.Utc)));
    }

    private static ServerId ParseId(ServerRegistrationResult registration) =>
        new(Guid.ParseExact(registration.ServerId, "N"));

    private sealed record ServerRecordState(
        ServerLifecycleState LifecycleState,
        ServerHealthStatus Health,
        bool IsStale,
        DateTimeOffset? StaleSinceUtc);
}

public sealed class PostgresServerRegistryFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18.7")
        .WithDatabase($"registry_{Guid.NewGuid():N}")
        .WithUsername($"registry_{Guid.NewGuid():N}")
        .WithPassword(Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)))
        .Build();

    public NpgsqlDataSource DataSource { get; private set; } = null!;

    public async Task ResetAsync()
    {
        await using var connection = await DataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("TRUNCATE TABLE dune_control.server_processes;", connection);
        await command.ExecuteNonQueryAsync();
    }

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        DataSource = NpgsqlDataSource.Create(_container.GetConnectionString());
        await new PostgresDatabaseInitializer(
            DataSource,
            NullLogger<PostgresDatabaseInitializer>.Instance).InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        if (DataSource is not null)
        {
            await DataSource.DisposeAsync();
        }

        await _container.DisposeAsync();
    }
}
