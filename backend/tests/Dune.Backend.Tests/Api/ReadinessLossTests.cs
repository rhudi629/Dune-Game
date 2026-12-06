using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Dune.Backend.Application.Modules.ServerRegistry;
using Testcontainers.PostgreSql;
using Xunit;

namespace Dune.Backend.Tests.Api;

public sealed class ReadinessLossTests
{
    [Fact]
    public async Task StoppingPostgreSqlMarksReadinessUnhealthyWhileKeepingLivenessHealthyAndRejectingRegistryWrites()
    {
        await using var container = new PostgreSqlBuilder("postgres:18.7")
            .WithDatabase($"registry_outage_{Guid.NewGuid():N}")
            .WithUsername($"registry_{Guid.NewGuid():N}")
            .WithPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)))
            .Build();

        await container.StartAsync();

        var connectionString = $"{container.GetConnectionString()};Timeout=2;CommandTimeout=2";
        await using var factory = new ServerRegistryApiFactory(connectionString);
        using var client = factory.CreateClient();

        var initialReady = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, initialReady.StatusCode);

        using var registerBeforeOutage = CreateRegisterRequest();
        var registeredResponse = await client.SendAsync(registerBeforeOutage);
        Assert.Equal(HttpStatusCode.OK, registeredResponse.StatusCode);
        var registered = await registeredResponse.Content.ReadFromJsonAsync<ServerRegistrationResult>();
        Assert.NotNull(registered);

        await container.StopAsync();

        var liveResponse = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, liveResponse.StatusCode);

        var readyResponse = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, readyResponse.StatusCode);
        using var readyProblem = await readyResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotNull(readyProblem);
        Assert.Equal(503, readyProblem.RootElement.GetProperty("status").GetInt32());

        using var registerDuringOutage = CreateRegisterRequest();
        await AssertFailsDuringDatabaseOutageAsync(() => client.SendAsync(registerDuringOutage));

        using var heartbeatDuringOutage = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/v1/servers/{registered.ServerId}/heartbeat")
        {
            Content = JsonContent.Create(new
            {
                health = "Healthy",
                isReady = true,
                currentPlayers = 1
            })
        };
        heartbeatDuringOutage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", registered.AccessToken);
        await AssertFailsDuringDatabaseOutageAsync(() => client.SendAsync(heartbeatDuringOutage));
    }

    private static async Task AssertFailsDuringDatabaseOutageAsync(Func<Task<HttpResponseMessage>> sendRequest)
    {
        try
        {
            using var response = await sendRequest();
            Assert.False(response.IsSuccessStatusCode);
        }
        catch (Npgsql.NpgsqlException)
        {
            // In Production, Program.cs has no exception-handling middleware and registry endpoints
            // do not catch NpgsqlException, so TestServer propagates the database failure directly.
        }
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
}
