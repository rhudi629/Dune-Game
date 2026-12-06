using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Dune.Backend.Infrastructure.Database;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Dune.Backend.Tests.Api;

public sealed class DatabaseSafetyGuardTests
{
    [Fact]
    public async Task ResetAbortsBeforeTruncateWhenApplicationOrFixtureTargetsDifferentDatabase()
    {
        await using var container = new PostgreSqlBuilder("postgres:18.7")
            .WithDatabase($"registry_guard_{Guid.NewGuid():N}")
            .WithUsername($"registry_{Guid.NewGuid():N}")
            .WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)))
            .Build();

        await container.StartAsync();

        var primaryConnectionString = container.GetConnectionString();
        const string secondaryDbName = "registry_guard_secondary";
        var secondaryBuilder = new NpgsqlConnectionStringBuilder(primaryConnectionString)
        {
            Database = secondaryDbName
        };
        var secondaryConnectionString = secondaryBuilder.ConnectionString;

        await using var primaryDataSource = NpgsqlDataSource.Create(primaryConnectionString);
        await using (var adminConnection = await primaryDataSource.OpenConnectionAsync())
        await using (var createDb = new NpgsqlCommand($"CREATE DATABASE {secondaryDbName};", adminConnection))
        {
            await createDb.ExecuteNonQueryAsync();
        }

        // Initialize primary DB and seed a sentinel row via a matching API factory.
        await new PostgresDatabaseInitializer(primaryDataSource, NullLogger<PostgresDatabaseInitializer>.Instance)
            .InitializeAsync();

        await using var secondaryDataSource = NpgsqlDataSource.Create(secondaryConnectionString);
        await using var mismatchedFactory = new ServerRegistryApiFactory(secondaryConnectionString);
        using var mismatchedClient = mismatchedFactory.CreateClient();

        using var registerPrimaryRequest = CreateRegisterRequest();
        await using var primaryFactory = new ServerRegistryApiFactory(primaryConnectionString);
        using var primaryClient = primaryFactory.CreateClient();
        var primaryRegister = await primaryClient.SendAsync(registerPrimaryRequest);
        Assert.Equal(HttpStatusCode.OK, primaryRegister.StatusCode);

        using var registerSecondaryRequest = CreateRegisterRequest();
        var secondaryRegister = await mismatchedClient.SendAsync(registerSecondaryRequest);
        Assert.Equal(HttpStatusCode.OK, secondaryRegister.StatusCode);

        var mismatchedAppDataSource = mismatchedFactory.Services.GetRequiredService<NpgsqlDataSource>();
        var primaryAppDataSource = primaryFactory.Services.GetRequiredService<NpgsqlDataSource>();

        // 1. Application DataSource points to secondary DB while fixture expects primary DB -> abort before TRUNCATE.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            PostgresApiFixture.ResetWithGuardAsync(primaryDataSource, mismatchedAppDataSource, primaryConnectionString));

        Assert.Equal(1, await CountRowsAsync(primaryDataSource));
        Assert.Equal(1, await CountRowsAsync(secondaryDataSource));

        // 2. Fixture cleanup DataSource points to secondary DB while application/expected point to primary DB -> abort before TRUNCATE.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            PostgresApiFixture.ResetWithGuardAsync(secondaryDataSource, primaryAppDataSource, primaryConnectionString));

        Assert.Equal(1, await CountRowsAsync(primaryDataSource));
        Assert.Equal(1, await CountRowsAsync(secondaryDataSource));
    }

    private static HttpRequestMessage CreateRegisterRequest()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/servers/register")
        {
            Content = JsonContent.Create(new
            {
                serverType = "Test",
                regionId = "arrakis-local",
                buildVersion = "dev-0.4",
                maxPlayers = 10,
                capabilities = new[] { "movement" }
            })
        };
        request.Headers.Add("X-Dune-Bootstrap-Key", ServerRegistryApiFactory.DefaultBootstrapKey);
        return request;
    }

    private static async Task<int> CountRowsAsync(NpgsqlDataSource dataSource)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand("SELECT COUNT(*) FROM dune_control.server_processes;", connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }
}
