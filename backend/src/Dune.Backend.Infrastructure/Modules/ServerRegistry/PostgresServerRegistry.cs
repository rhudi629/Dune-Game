using System.Data;
using System.Security.Cryptography;
using System.Text;
using Dune.Backend.Application.Modules.ServerRegistry;
using Dune.Backend.Domain.Modules.ServerRegistry;
using Npgsql;

namespace Dune.Backend.Infrastructure.Modules.ServerRegistry;

/// <summary>Durable PostgreSQL-backed Server Registry adapter.</summary>
public sealed class PostgresServerRegistry(NpgsqlDataSource dataSource) : IServerRegistry
{
    public async Task<ServerRegistrationResult> RegisterAsync(
        RegisterServerCommand command,
        DateTimeOffset nowUtc,
        int heartbeatIntervalSeconds,
        CancellationToken cancellationToken = default)
    {
        var id = ServerId.New();
        var accessToken = CreateAccessToken();
        var tokenHash = HashToken(accessToken);
        var registeredAtUtc = nowUtc.ToUniversalTime();

        const string sql = """
            INSERT INTO dune_control.server_processes
            (
                server_id, server_type, region_id, build_version, capabilities,
                max_players, access_token_hash, lifecycle_state, health_status,
                is_ready, is_stale, current_players, registered_at_utc, last_heartbeat_utc
            )
            VALUES
            (
                @server_id, @server_type, @region_id, @build_version, @capabilities,
                @max_players, @access_token_hash, @lifecycle_state, @health_status,
                FALSE, FALSE, 0, @registered_at_utc, @registered_at_utc
            );
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var commandSql = new NpgsqlCommand(sql, connection);
        commandSql.Parameters.AddWithValue("server_id", id.Value);
        commandSql.Parameters.AddWithValue("server_type", (short)command.Type);
        commandSql.Parameters.AddWithValue("region_id", command.RegionId);
        commandSql.Parameters.AddWithValue("build_version", command.BuildVersion);
        commandSql.Parameters.AddWithValue("capabilities", command.Capabilities.ToArray());
        commandSql.Parameters.AddWithValue("max_players", command.MaxPlayers);
        commandSql.Parameters.AddWithValue("access_token_hash", tokenHash);
        commandSql.Parameters.AddWithValue("lifecycle_state", (short)ServerLifecycleState.Registering);
        commandSql.Parameters.AddWithValue("health_status", (short)ServerHealthStatus.Starting);
        commandSql.Parameters.AddWithValue("registered_at_utc", registeredAtUtc.UtcDateTime);

        await commandSql.ExecuteNonQueryAsync(cancellationToken);

        return new ServerRegistrationResult(
            id.ToString(),
            accessToken,
            ServerLifecycleState.Registering.ToString(),
            heartbeatIntervalSeconds,
            registeredAtUtc);
    }

    public async Task<ServerHeartbeatResult> RecordHeartbeatAsync(
        ServerId serverId,
        string accessToken,
        ServerHeartbeatCommand heartbeat,
        DateTimeOffset receivedAtUtc,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var receivedAt = receivedAtUtc.ToUniversalTime();

        byte[] storedTokenHash;
        int maxPlayers;
        ServerLifecycleState existingLifecycle;

        const string readSql = """
            SELECT access_token_hash, max_players, lifecycle_state
            FROM dune_control.server_processes
            WHERE server_id = @server_id
            FOR UPDATE;
            """;

        await using (var readCommand = new NpgsqlCommand(readSql, connection, transaction))
        {
            readCommand.Parameters.AddWithValue("server_id", serverId.Value);
            await using var reader = await readCommand.ExecuteReaderAsync(CommandBehavior.SingleRow, cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new KeyNotFoundException("The server ID is not registered.");
            }

            storedTokenHash = reader.GetFieldValue<byte[]>(0);
            maxPlayers = reader.GetInt32(1);
            existingLifecycle = (ServerLifecycleState)reader.GetInt16(2);
        }

        var presentedTokenHash = HashToken(accessToken);
        if (!CryptographicOperations.FixedTimeEquals(storedTokenHash, presentedTokenHash))
        {
            throw new UnauthorizedAccessException("The server credential is invalid.");
        }

        if (heartbeat.CurrentPlayers < 0 || heartbeat.CurrentPlayers > maxPlayers)
        {
            throw new ArgumentOutOfRangeException(
                nameof(heartbeat.CurrentPlayers),
                $"Current player count must be between zero and the registered maximum of {maxPlayers}.");
        }

        if (existingLifecycle is ServerLifecycleState.Stopped or ServerLifecycleState.Stopping)
        {
            throw new InvalidOperationException("This server is not allowed to resume heartbeats in its current lifecycle state.");
        }

        var lifecycle = existingLifecycle is ServerLifecycleState.Draining or ServerLifecycleState.Quarantined
            ? existingLifecycle
            : heartbeat.Health switch
            {
                ServerHealthStatus.Unhealthy => ServerLifecycleState.Unhealthy,
                ServerHealthStatus.Healthy when heartbeat.IsReady => ServerLifecycleState.Ready,
                _ => ServerLifecycleState.Starting
            };

        const string updateSql = """
            UPDATE dune_control.server_processes
            SET health_status = @health_status,
                is_ready = @is_ready,
                current_players = @current_players,
                last_heartbeat_utc = @last_heartbeat_utc,
                is_stale = FALSE,
                stale_since_utc = NULL,
                last_recovered_at_utc = CASE
                    WHEN is_stale THEN @last_recovered_at_utc
                    ELSE last_recovered_at_utc
                END,
                lifecycle_state = @lifecycle_state
            WHERE server_id = @server_id
            RETURNING
                server_id, server_type, region_id, build_version, capabilities,
                lifecycle_state, health_status, is_ready, is_stale, current_players,
                max_players, registered_at_utc, last_heartbeat_utc,
                stale_since_utc, last_recovered_at_utc;
            """;

        ServerSnapshot snapshot;
        await using (var updateCommand = new NpgsqlCommand(updateSql, connection, transaction))
        {
            updateCommand.Parameters.AddWithValue("server_id", serverId.Value);
            updateCommand.Parameters.AddWithValue("health_status", (short)heartbeat.Health);
            updateCommand.Parameters.AddWithValue("is_ready", heartbeat.IsReady);
            updateCommand.Parameters.AddWithValue("current_players", heartbeat.CurrentPlayers);
            updateCommand.Parameters.AddWithValue("last_heartbeat_utc", receivedAt.UtcDateTime);
            updateCommand.Parameters.AddWithValue("last_recovered_at_utc", receivedAt.UtcDateTime);
            updateCommand.Parameters.AddWithValue("lifecycle_state", (short)lifecycle);

            await using var reader = await updateCommand.ExecuteReaderAsync(CommandBehavior.SingleRow, cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException("The server record disappeared while applying its heartbeat.");
            }

            snapshot = ReadSnapshot(reader);
        }

        await transaction.CommitAsync(cancellationToken);
        return new ServerHeartbeatResult(snapshot);
    }

    public async Task<int> MarkStaleServersAsync(
        DateTimeOffset nowUtc,
        TimeSpan staleAfter,
        CancellationToken cancellationToken = default)
    {
        var cutoffUtc = nowUtc.ToUniversalTime() - staleAfter;
        const string sql = """
            UPDATE dune_control.server_processes
            SET is_stale = TRUE,
                health_status = @unhealthy_status,
                stale_since_utc = @stale_since_utc
            WHERE is_stale = FALSE
              AND last_heartbeat_utc < @cutoff_utc
              AND lifecycle_state NOT IN (@stopping_state, @stopped_state, @quarantined_state);
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("unhealthy_status", (short)ServerHealthStatus.Unhealthy);
        command.Parameters.AddWithValue("stale_since_utc", nowUtc.ToUniversalTime().UtcDateTime);
        command.Parameters.AddWithValue("cutoff_utc", cutoffUtc.UtcDateTime);
        command.Parameters.AddWithValue("stopping_state", (short)ServerLifecycleState.Stopping);
        command.Parameters.AddWithValue("stopped_state", (short)ServerLifecycleState.Stopped);
        command.Parameters.AddWithValue("quarantined_state", (short)ServerLifecycleState.Quarantined);

        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static ServerSnapshot ReadSnapshot(NpgsqlDataReader reader)
    {
        var maxPlayers = reader.GetInt32(10);
        var currentPlayers = reader.GetInt32(9);
        var lifecycle = (ServerLifecycleState)reader.GetInt16(5);
        var health = (ServerHealthStatus)reader.GetInt16(6);
        var isReady = reader.GetBoolean(7);
        var isStale = reader.GetBoolean(8);
        var availableSlots = Math.Max(0, maxPlayers - currentPlayers);
        var canAcceptPlayers = lifecycle == ServerLifecycleState.Ready
            && health == ServerHealthStatus.Healthy
            && isReady
            && !isStale
            && availableSlots > 0;

        return new ServerSnapshot(
            new ServerId(reader.GetGuid(0)),
            (ServerType)reader.GetInt16(1),
            reader.GetString(2),
            reader.GetString(3),
            Array.AsReadOnly(reader.GetFieldValue<string[]>(4)),
            lifecycle,
            health,
            isReady,
            isStale,
            currentPlayers,
            maxPlayers,
            availableSlots,
            canAcceptPlayers,
            new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime(11), DateTimeKind.Utc)),
            new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime(12), DateTimeKind.Utc)),
            ReadNullableUtcTimestamp(reader, 13),
            ReadNullableUtcTimestamp(reader, 14));
    }

    private static DateTimeOffset? ReadNullableUtcTimestamp(NpgsqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal)
            ? null
            : new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime(ordinal), DateTimeKind.Utc));

    private static string CreateAccessToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static byte[] HashToken(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
