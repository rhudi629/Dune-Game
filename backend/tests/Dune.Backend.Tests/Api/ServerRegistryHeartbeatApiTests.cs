using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Dune.Backend.Api.Modules.ServerRegistry;
using Dune.Backend.Application.Modules.ServerRegistry;
using Dune.Backend.Domain.Modules.ServerRegistry;
using Xunit;

namespace Dune.Backend.Tests.Api;

[Collection(ServerRegistryApiCollection.Name)]
public sealed class ServerRegistryHeartbeatApiTests(PostgresApiFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    public Task InitializeAsync() => fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("00000000000000000000000000000000")]
    [InlineData("550e8400-e29b-41d4-a716-446655440000")]
    public async Task InvalidServerIdReturnsBadRequest(string serverId)
    {
        using var request = CreateHeartbeatRequest(serverId, "some-token", new { health = "Healthy", isReady = true, currentPlayers = 0 });

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Basic dXNlcjpwYXNz")]
    [InlineData("Bearer ")]
    [InlineData("Bearer    ")]
    public async Task MissingOrMalformedAuthorizationHeaderReturnsUnauthorized(string? authorizationHeader)
    {
        var registered = await RegisterServerAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/servers/{registered.ServerId}/heartbeat")
        {
            Content = JsonContent.Create(new { health = "Healthy", isReady = true, currentPlayers = 0 })
        };
        if (authorizationHeader is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorizationHeader);
        }

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task WrongBearerTokenReturnsUnauthorizedAndLeavesRecordUnchanged()
    {
        var registered = await RegisterServerAsync();
        var serverId = ParseServerId(registered.ServerId);
        var before = await fixture.ReadServerAsync(serverId);
        Assert.NotNull(before);

        using var request = CreateHeartbeatRequest(
            registered.ServerId,
            "wrong-bearer-token",
            new { health = "Healthy", isReady = true, currentPlayers = 2 });

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var after = await fixture.ReadServerAsync(serverId);
        Assert.NotNull(after);
        Assert.Equal(before.LifecycleState, after.LifecycleState);
        Assert.Equal(before.LastHeartbeatUtc, after.LastHeartbeatUtc);
    }

    [Fact]
    public async Task UnknownServerWithValidBearerSyntaxReturnsNotFound()
    {
        var unknownServerId = ServerId.New().ToString();
        using var request = CreateHeartbeatRequest(
            unknownServerId,
            "valid-syntax-token-value",
            new { health = "Healthy", isReady = true, currentPlayers = 0 });

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("{invalid-json")]
    [InlineData("null")]
    [InlineData("""{"health":"Healthy","isReady":true,"currentPlayers":-1}""")]
    [InlineData("""{"health":"UnknownHealth","isReady":true,"currentPlayers":0}""")]
    [InlineData("""{"health":"","isReady":true,"currentPlayers":0}""")]
    public async Task InvalidHeartbeatPayloadReturnsBadRequest(string rawJson)
    {
        var registered = await RegisterServerAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/servers/{registered.ServerId}/heartbeat")
        {
            Content = new StringContent(rawJson, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", registered.AccessToken);

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task OverCapacityPlayerCountReturnsBadRequestAndLeavesRecordUnchanged()
    {
        var registered = await RegisterServerAsync(maxPlayers: 8);
        var serverId = ParseServerId(registered.ServerId);

        using var request = CreateHeartbeatRequest(
            registered.ServerId,
            registered.AccessToken,
            new { health = "Healthy", isReady = true, currentPlayers = 9 });

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var persisted = await fixture.ReadServerAsync(serverId);
        Assert.NotNull(persisted);
        Assert.Equal(ServerLifecycleState.Registering, persisted.LifecycleState);
        Assert.Equal(0, persisted.CurrentPlayers);
    }

    [Fact]
    public async Task HealthyReadyHeartbeatTransitionsToReadyAndAcceptsPlayersWhenCapacityRemains()
    {
        var registered = await RegisterServerAsync(maxPlayers: 8);
        var serverId = ParseServerId(registered.ServerId);

        using var request = CreateHeartbeatRequest(
            registered.ServerId,
            registered.AccessToken,
            new { health = "Healthy", isReady = true, currentPlayers = 3 });
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ServerHeartbeatHttpResponse>();
        Assert.NotNull(body);
        Assert.Equal(registered.ServerId, body.ServerId);
        Assert.Equal("Ready", body.LifecycleState);
        Assert.Equal("Healthy", body.Health);
        Assert.True(body.IsReady);
        Assert.Equal(3, body.CurrentPlayers);
        Assert.Equal(8, body.MaxPlayers);
        Assert.Equal(5, body.AvailableSlots);
        Assert.True(body.CanAcceptPlayers);
        Assert.False(body.IsStale);

        var persisted = await fixture.ReadServerAsync(serverId);
        Assert.NotNull(persisted);
        Assert.Equal(ServerLifecycleState.Ready, persisted.LifecycleState);
        Assert.Equal(ServerHealthStatus.Healthy, persisted.Health);
        Assert.True(persisted.IsReady);
        Assert.Equal(3, persisted.CurrentPlayers);

        // Full capacity remains Ready but cannot accept additional players.
        using var fullRequest = CreateHeartbeatRequest(
            registered.ServerId,
            registered.AccessToken,
            new { health = "Healthy", isReady = true, currentPlayers = 8 });
        var fullResponse = await _client.SendAsync(fullRequest);

        Assert.Equal(HttpStatusCode.OK, fullResponse.StatusCode);
        var fullBody = await fullResponse.Content.ReadFromJsonAsync<ServerHeartbeatHttpResponse>();
        Assert.NotNull(fullBody);
        Assert.Equal("Ready", fullBody.LifecycleState);
        Assert.Equal(0, fullBody.AvailableSlots);
        Assert.False(fullBody.CanAcceptPlayers);
    }

    [Theory]
    [InlineData("Healthy", false, "Starting")]
    [InlineData("Starting", true, "Starting")]
    [InlineData("Degraded", true, "Starting")]
    [InlineData("Unhealthy", true, "Unhealthy")]
    public async Task NotReadyOrUnhealthyStatesCannotAcceptPlayers(
        string health,
        bool isReady,
        string expectedLifecycle)
    {
        var registered = await RegisterServerAsync(maxPlayers: 8);

        using var request = CreateHeartbeatRequest(
            registered.ServerId,
            registered.AccessToken,
            new { health, isReady, currentPlayers = 0 });
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ServerHeartbeatHttpResponse>();
        Assert.NotNull(body);
        Assert.Equal(expectedLifecycle, body.LifecycleState);
        Assert.Equal(health, body.Health);
        Assert.False(body.CanAcceptPlayers);
    }

    [Theory]
    [InlineData(ServerLifecycleState.Draining)]
    [InlineData(ServerLifecycleState.Quarantined)]
    public async Task DrainingAndQuarantinedLifecyclesArePreservedAcrossHealthyHeartbeats(ServerLifecycleState lifecycle)
    {
        var registered = await RegisterServerAsync(maxPlayers: 8);
        var serverId = ParseServerId(registered.ServerId);
        await fixture.SetLifecycleAsync(serverId, lifecycle);

        using var request = CreateHeartbeatRequest(
            registered.ServerId,
            registered.AccessToken,
            new { health = "Healthy", isReady = true, currentPlayers = 2 });
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ServerHeartbeatHttpResponse>();
        Assert.NotNull(body);
        Assert.Equal(lifecycle.ToString(), body.LifecycleState);
        Assert.Equal("Healthy", body.Health);
        Assert.False(body.CanAcceptPlayers);

        var persisted = await fixture.ReadServerAsync(serverId);
        Assert.NotNull(persisted);
        Assert.Equal(lifecycle, persisted.LifecycleState);
        Assert.Equal(2, persisted.CurrentPlayers);
    }

    [Theory]
    [InlineData(ServerLifecycleState.Stopping)]
    [InlineData(ServerLifecycleState.Stopped)]
    public async Task StoppingAndStoppedLifecyclesRejectHeartbeatsWithConflict(ServerLifecycleState lifecycle)
    {
        var registered = await RegisterServerAsync(maxPlayers: 8);
        var serverId = ParseServerId(registered.ServerId);
        await fixture.SetLifecycleAsync(serverId, lifecycle);
        var before = await fixture.ReadServerAsync(serverId);
        Assert.NotNull(before);

        using var request = CreateHeartbeatRequest(
            registered.ServerId,
            registered.AccessToken,
            new { health = "Healthy", isReady = true, currentPlayers = 1 });
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var after = await fixture.ReadServerAsync(serverId);
        Assert.NotNull(after);
        Assert.Equal(lifecycle, after.LifecycleState);
        Assert.Equal(before.LastHeartbeatUtc, after.LastHeartbeatUtc);
    }

    [Fact]
    public async Task StaleServerRecoversAndRecordsRecoveryTimestampOnValidHeartbeat()
    {
        var registered = await RegisterServerAsync(maxPlayers: 8);
        var serverId = ParseServerId(registered.ServerId);
        var staleSince = DateTimeOffset.UtcNow.AddMinutes(-2);
        await fixture.MarkStaleDirectlyAsync(serverId, staleSince.AddMinutes(-1), staleSince);

        using var request = CreateHeartbeatRequest(
            registered.ServerId,
            registered.AccessToken,
            new { health = "Healthy", isReady = true, currentPlayers = 1 });
        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ServerHeartbeatHttpResponse>();
        Assert.NotNull(body);
        Assert.Equal("Ready", body.LifecycleState);
        Assert.False(body.IsStale);
        Assert.True(body.CanAcceptPlayers);

        var persisted = await fixture.ReadServerAsync(serverId);
        Assert.NotNull(persisted);
        Assert.False(persisted.IsStale);
        Assert.Null(persisted.StaleSinceUtc);
        Assert.NotNull(persisted.LastRecoveredAtUtc);
        Assert.Equal(persisted.LastHeartbeatUtc, persisted.LastRecoveredAtUtc);
    }

    [Fact]
    public async Task ConcurrentHeartbeatsForSameServerAllSucceedAndLeaveConsistentState()
    {
        var registered = await RegisterServerAsync(maxPlayers: 20);
        var serverId = ParseServerId(registered.ServerId);
        var playerCounts = Enumerable.Range(1, 10).ToArray();

        var responses = await Task.WhenAll(playerCounts.Select(async count =>
        {
            using var request = CreateHeartbeatRequest(
                registered.ServerId,
                registered.AccessToken,
                new { health = "Healthy", isReady = true, currentPlayers = count });
            var response = await _client.SendAsync(request);
            var body = await response.Content.ReadFromJsonAsync<ServerHeartbeatHttpResponse>();
            return (response.StatusCode, body);
        }));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        var persisted = await fixture.ReadServerAsync(serverId);
        Assert.NotNull(persisted);
        Assert.Equal(ServerLifecycleState.Ready, persisted.LifecycleState);
        Assert.Equal(ServerHealthStatus.Healthy, persisted.Health);
        Assert.True(persisted.IsReady);
        Assert.False(persisted.IsStale);
        Assert.Contains(persisted.CurrentPlayers, playerCounts);

        // Concurrent heartbeats capture UtcNow before acquiring the PostgreSQL FOR UPDATE row lock,
        // so the final persisted row must match the response of whichever request committed last.
        var matchingResponse = Assert.Single(
            responses,
            r => r.body!.CurrentPlayers == persisted.CurrentPlayers);
        Assert.Equal(persisted.LastHeartbeatUtc, matchingResponse.body!.LastHeartbeatUtc);
        Assert.Equal(20 - persisted.CurrentPlayers, matchingResponse.body.AvailableSlots);
    }

    private async Task<ServerRegistrationResult> RegisterServerAsync(int maxPlayers = 10)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/servers/register")
        {
            Content = JsonContent.Create(new
            {
                serverType = "PersistentWorld",
                regionId = "arrakis-local",
                buildVersion = "dev-0.4",
                maxPlayers,
                capabilities = new[] { "movement", "combat" }
            })
        };
        request.Headers.Add("X-Dune-Bootstrap-Key", ServerRegistryApiFactory.DefaultBootstrapKey);

        var response = await _client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ServerRegistrationResult>())!;
    }

    private static HttpRequestMessage CreateHeartbeatRequest(string serverId, string accessToken, object payload)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/servers/{serverId}/heartbeat")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    private static ServerId ParseServerId(string serverId) => new(Guid.ParseExact(serverId, "N"));
}
