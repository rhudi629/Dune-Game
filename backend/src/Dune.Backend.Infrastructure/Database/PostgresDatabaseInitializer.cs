using System.Reflection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Dune.Backend.Infrastructure.Database;

/// <summary>Applies ordered embedded SQL migrations before the API starts accepting requests.</summary>
public sealed class PostgresDatabaseInitializer(
    NpgsqlDataSource dataSource,
    ILogger<PostgresDatabaseInitializer> logger)
{
    private const long MigrationAdvisoryLockId = 2026120301;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);

        await using (var lockCommand = new NpgsqlCommand("SELECT pg_advisory_lock(@lock_id);", connection))
        {
            lockCommand.Parameters.AddWithValue("lock_id", MigrationAdvisoryLockId);
            await lockCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        try
        {
            await using (var setupCommand = new NpgsqlCommand("""
                CREATE SCHEMA IF NOT EXISTS dune_control;
                CREATE TABLE IF NOT EXISTS dune_control.schema_migrations
                (
                    version VARCHAR(200) PRIMARY KEY,
                    applied_at_utc TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP
                );
                """, connection))
            {
                await setupCommand.ExecuteNonQueryAsync(cancellationToken);
            }

            var assembly = typeof(PostgresDatabaseInitializer).Assembly;
            var migrations = assembly.GetManifestResourceNames()
                .Where(name => name.Contains(".Database.Migrations.", StringComparison.Ordinal)
                    && name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();

            foreach (var resourceName in migrations)
            {
                const string migrationMarker = ".Database.Migrations.";
                var markerIndex = resourceName.LastIndexOf(migrationMarker, StringComparison.Ordinal);
                if (markerIndex < 0)
                {
                    throw new InvalidOperationException($"Migration resource '{resourceName}' has an unexpected name.");
                }
                var migrationFileName = resourceName[(markerIndex + migrationMarker.Length)..];
                var version = migrationFileName[..^4];
                await ApplyMigrationAsync(connection, assembly, resourceName, version, cancellationToken);
            }

            logger.LogInformation("PostgreSQL schema is up to date. Checked {MigrationCount} migration(s).", migrations.Length);
        }
        finally
        {
            await using var unlockCommand = new NpgsqlCommand("SELECT pg_advisory_unlock(@lock_id);", connection);
            unlockCommand.Parameters.AddWithValue("lock_id", MigrationAdvisoryLockId);
            await unlockCommand.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private async Task ApplyMigrationAsync(
        NpgsqlConnection connection,
        Assembly assembly,
        string resourceName,
        string version,
        CancellationToken cancellationToken)
    {
        await using (var checkCommand = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM dune_control.schema_migrations WHERE version = @version);",
            connection))
        {
            checkCommand.Parameters.AddWithValue("version", version);
            var alreadyApplied = (bool)(await checkCommand.ExecuteScalarAsync(cancellationToken)
                ?? throw new InvalidOperationException("The migration history query returned no result."));
            if (alreadyApplied)
            {
                return;
            }
        }

        await using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded SQL migration '{resourceName}' was not found.");
        using var textReader = new StreamReader(stream);
        var sql = await textReader.ReadToEndAsync(cancellationToken);

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var migrationCommand = new NpgsqlCommand(sql, connection, transaction))
        {
            await migrationCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var recordCommand = new NpgsqlCommand(
            "INSERT INTO dune_control.schema_migrations (version) VALUES (@version);",
            connection,
            transaction))
        {
            recordCommand.Parameters.AddWithValue("version", version);
            await recordCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Applied PostgreSQL migration {MigrationVersion}.", version);
    }
}
