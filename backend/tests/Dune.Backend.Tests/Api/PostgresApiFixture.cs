using System.Security.Cryptography;
using Dune.Backend.Domain.Modules.ServerRegistry;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Dune.Backend.Tests.Api;

[CollectionDefinition(Name)]
public sealed class ServerRegistryApiCollection : ICollectionFixture<PostgresApiFixture>
{
    public const string Name = "ServerRegistryApi";
}

public sealed class PostgresApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18.7")
        .WithDatabase($"registry_api_{Guid.NewGuid():N}")
        .WithUsername($"registry_{Guid.NewGuid():N}")
        .WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)))
        .Build();

    public NpgsqlDataSource DataSource { get; private set; } = null!;
    public ServerRegistryApiFactory Factory { get; private set; } = null!;
    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        DataSource = NpgsqlDataSource.Create(ConnectionString);
        Factory = new ServerRegistryApiFactory(ConnectionString);
        // Trigger host build and startup SQL migrations before tests issue requests.
        _ = Factory.Server;
        var appDataSource = Factory.Services.GetRequiredService<NpgsqlDataSource>();
        await EnsureIsolatedDatabaseAsync(DataSource, appDataSource, ConnectionString);
    }

    public async Task ResetAsync()
    {
        var appDataSource = Factory.Services.GetRequiredService<NpgsqlDataSource>();
        await ResetWithGuardAsync(DataSource, appDataSource, ConnectionString);
    }

    internal static async Task ResetWithGuardAsync(
        NpgsqlDataSource fixtureDataSource,
        NpgsqlDataSource appDataSource,
        string expectedConnectionString)
    {
        await EnsureIsolatedDatabaseAsync(fixtureDataSource, appDataSource, expectedConnectionString);
        await using var connection = await fixtureDataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("TRUNCATE TABLE dune_control.server_processes;", connection);
        await command.ExecuteNonQueryAsync();
    }

    internal static async Task EnsureIsolatedDatabaseAsync(
        NpgsqlDataSource fixtureDataSource,
        NpgsqlDataSource appDataSource,
        string expectedConnectionString)
    {
        var expected = new NpgsqlConnectionStringBuilder(expectedConnectionString);
        if (string.IsNullOrWhiteSpace(expected.Database)
            || string.Equals(expected.Database, "dune_backend", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Refusing to operate on disallowed test database '{expected.Database}'.");
        }

        AssertConnectionStringMatches("fixture cleanup DataSource", fixtureDataSource.ConnectionString, expected);
        AssertConnectionStringMatches("application NpgsqlDataSource", appDataSource.ConnectionString, expected);

        var fixtureIdentity = await ReadLiveIdentityAsync(fixtureDataSource);
        var appIdentity = await ReadLiveIdentityAsync(appDataSource);

        if (!string.Equals(fixtureIdentity.Database, expected.Database, StringComparison.Ordinal)
            || !string.Equals(fixtureIdentity.Username, expected.Username, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Fixture cleanup connection identity ({fixtureIdentity.Database} / {fixtureIdentity.Username}) does not match Testcontainers target ({expected.Database} / {expected.Username}).");
        }

        if (!string.Equals(appIdentity.Database, expected.Database, StringComparison.Ordinal)
            || !string.Equals(appIdentity.Username, expected.Username, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Application NpgsqlDataSource identity ({appIdentity.Database} / {appIdentity.Username}) does not match Testcontainers target ({expected.Database} / {expected.Username}).");
        }

        if (fixtureIdentity != appIdentity)
        {
            throw new InvalidOperationException(
                $"Fixture cleanup database ({fixtureIdentity}) does not match application database ({appIdentity}).");
        }
    }

    private static void AssertConnectionStringMatches(
        string sourceName,
        string actualConnectionString,
        NpgsqlConnectionStringBuilder expected)
    {
        var actual = new NpgsqlConnectionStringBuilder(actualConnectionString);
        if (!string.Equals(actual.Host, expected.Host, StringComparison.OrdinalIgnoreCase)
            || actual.Port != expected.Port
            || !string.Equals(actual.Database, expected.Database, StringComparison.Ordinal)
            || !string.Equals(actual.Username, expected.Username, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"The {sourceName} connection ({actual.Host}:{actual.Port}/{actual.Database} as {actual.Username}) does not match the Testcontainers database ({expected.Host}:{expected.Port}/{expected.Database} as {expected.Username}).");
        }
    }

    private static async Task<LiveDatabaseIdentity> ReadLiveIdentityAsync(NpgsqlDataSource dataSource)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT current_database(), current_user, inet_server_port();",
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            throw new InvalidOperationException("Failed to read live PostgreSQL database identity.");
        }

        return new LiveDatabaseIdentity(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetInt32(2));
    }

    private readonly record struct LiveDatabaseIdentity(string Database, string Username, int ServerPort);

    public async Task<PersistedServerRow?> ReadServerAsync(ServerId serverId)
    {
        await using var connection = await DataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            SELECT
                server_id,
                server_type,
                region_id,
                build_version,
                capabilities,
                max_players,
                access_token_hash,
                lifecycle_state,
                health_status,
                is_ready,
                is_stale,
                current_players,
                registered_at_utc,
                last_heartbeat_utc,
                stale_since_utc,
                last_recovered_at_utc
            FROM dune_control.server_processes
            WHERE server_id = @server_id;
            """, connection);
        command.Parameters.AddWithValue("server_id", serverId.Value);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new PersistedServerRow(
            new ServerId(reader.GetGuid(0)),
            (ServerType)reader.GetInt16(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetFieldValue<string[]>(4),
            reader.GetInt32(5),
            reader.GetFieldValue<byte[]>(6),
            (ServerLifecycleState)reader.GetInt16(7),
            (ServerHealthStatus)reader.GetInt16(8),
            reader.GetBoolean(9),
            reader.GetBoolean(10),
            reader.GetInt32(11),
            ReadUtcTimestamp(reader, 12),
            ReadUtcTimestamp(reader, 13),
            ReadNullableUtcTimestamp(reader, 14),
            ReadNullableUtcTimestamp(reader, 15));
    }

    public async Task<int> CountServersAsync()
    {
        await using var connection = await DataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("SELECT COUNT(*) FROM dune_control.server_processes;", connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    public async Task SetLifecycleAsync(ServerId serverId, ServerLifecycleState lifecycle)
    {
        await using var connection = await DataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            UPDATE dune_control.server_processes
            SET lifecycle_state = @lifecycle_state
            WHERE server_id = @server_id;
            """, connection);
        command.Parameters.AddWithValue("lifecycle_state", (short)lifecycle);
        command.Parameters.AddWithValue("server_id", serverId.Value);
        await command.ExecuteNonQueryAsync();
    }

    public async Task MarkStaleDirectlyAsync(
        ServerId serverId,
        DateTimeOffset lastHeartbeatUtc,
        DateTimeOffset staleSinceUtc)
    {
        await using var connection = await DataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("""
            UPDATE dune_control.server_processes
            SET is_stale = TRUE,
                health_status = @unhealthy_status,
                last_heartbeat_utc = @last_heartbeat_utc,
                stale_since_utc = @stale_since_utc
            WHERE server_id = @server_id;
            """, connection);
        command.Parameters.AddWithValue("unhealthy_status", (short)ServerHealthStatus.Unhealthy);
        command.Parameters.AddWithValue("last_heartbeat_utc", lastHeartbeatUtc.ToUniversalTime().UtcDateTime);
        command.Parameters.AddWithValue("stale_since_utc", staleSinceUtc.ToUniversalTime().UtcDateTime);
        command.Parameters.AddWithValue("server_id", serverId.Value);
        await command.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        if (DataSource is not null)
        {
            await DataSource.DisposeAsync();
        }

        await _container.DisposeAsync();
    }

    private static DateTimeOffset ReadUtcTimestamp(NpgsqlDataReader reader, int ordinal) =>
        new(DateTime.SpecifyKind(reader.GetDateTime(ordinal), DateTimeKind.Utc));

    private static DateTimeOffset? ReadNullableUtcTimestamp(NpgsqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : ReadUtcTimestamp(reader, ordinal);
}

public sealed record PersistedServerRow(
    ServerId Id,
    ServerType Type,
    string RegionId,
    string BuildVersion,
    string[] Capabilities,
    int MaxPlayers,
    byte[] AccessTokenHash,
    ServerLifecycleState LifecycleState,
    ServerHealthStatus Health,
    bool IsReady,
    bool IsStale,
    int CurrentPlayers,
    DateTimeOffset RegisteredAtUtc,
    DateTimeOffset LastHeartbeatUtc,
    DateTimeOffset? StaleSinceUtc,
    DateTimeOffset? LastRecoveredAtUtc);
