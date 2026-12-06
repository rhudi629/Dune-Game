using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dune.Backend.Application.Modules.ServerRegistry;
using Dune.Backend.Domain.Modules.ServerRegistry;
using Xunit;

namespace Dune.Backend.Tests.Api;

[Collection(ServerRegistryApiCollection.Name)]
public sealed class ServerRegistryRegistrationApiTests(PostgresApiFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    public Task InitializeAsync() => fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task MissingBootstrapKeyHeaderReturnsUnauthorized()
    {
        using var request = CreateRegisterRequest(ValidPayload());

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, await fixture.CountServersAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("wrong-key")]
    [InlineData("dune-test-bootstrap-key-0123456789abcdee")]
    public async Task IncorrectBootstrapKeyHeaderReturnsUnauthorized(string suppliedKey)
    {
        using var request = CreateRegisterRequest(ValidPayload(), suppliedKey);

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, await fixture.CountServersAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("                                ")]
    [InlineData("short-bootstrap-key-under-32-by")]
    public async Task UnconfiguredOrUndersizedBootstrapKeyReturnsServiceUnavailable(string configuredKey)
    {
        await using var unconfiguredFactory = new ServerRegistryApiFactory(
            fixture.ConnectionString,
            bootstrapKey: configuredKey);
        using var client = unconfiguredFactory.CreateClient();
        using var request = CreateRegisterRequest(ValidPayload(), ServerRegistryApiFactory.DefaultBootstrapKey);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var payload = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotNull(payload);
        Assert.Equal(503, payload.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(0, await fixture.CountServersAsync());
    }

    [Theory]
    [InlineData("{invalid-json")]
    [InlineData("null")]
    [InlineData("")]
    public async Task MalformedOrNullRegistrationPayloadReturnsBadRequest(string rawJson)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/servers/register")
        {
            Content = new StringContent(rawJson, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Dune-Bootstrap-Key", ServerRegistryApiFactory.DefaultBootstrapKey);

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await fixture.CountServersAsync());
    }

    [Theory]
    [InlineData("InvalidType", "arrakis-local", "dev-0.4", 40, new[] { "movement" })]
    [InlineData("", "arrakis-local", "dev-0.4", 40, new[] { "movement" })]
    [InlineData("PersistentWorld", "", "dev-0.4", 40, new[] { "movement" })]
    [InlineData("PersistentWorld", "-starts-with-hyphen", "dev-0.4", 40, new[] { "movement" })]
    [InlineData("PersistentWorld", "arrakis local", "dev-0.4", 40, new[] { "movement" })]
    [InlineData("PersistentWorld", "arrakis-local", "", 40, new[] { "movement" })]
    [InlineData("PersistentWorld", "arrakis-local", "   ", 40, new[] { "movement" })]
    [InlineData("PersistentWorld", "arrakis-local", "dev-0.4", 0, new[] { "movement" })]
    [InlineData("PersistentWorld", "arrakis-local", "dev-0.4", -5, new[] { "movement" })]
    [InlineData("PersistentWorld", "arrakis-local", "dev-0.4", 1001, new[] { "movement" })]
    [InlineData("PersistentWorld", "arrakis-local", "dev-0.4", 40, new[] { "" })]
    [InlineData("PersistentWorld", "arrakis-local", "dev-0.4", 40, new[] { "   " })]
    public async Task InvalidRegistrationFieldsReturnBadRequest(
        string serverType,
        string regionId,
        string buildVersion,
        int maxPlayers,
        string[] capabilities)
    {
        var payload = new
        {
            serverType,
            regionId,
            buildVersion,
            maxPlayers,
            capabilities
        };
        using var request = CreateRegisterRequest(payload, ServerRegistryApiFactory.DefaultBootstrapKey);

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await fixture.CountServersAsync());
    }

    [Fact]
    public async Task OversizedRegionBuildVersionAndCapabilitiesAreRejected()
    {
        var overLengthIdentifier = new string('a', 65);
        var tooManyCapabilities = Enumerable.Range(0, 33).Select(i => $"cap-{i}").ToArray();

        foreach (var payload in new object[]
        {
            new { serverType = "PersistentWorld", regionId = overLengthIdentifier, buildVersion = "dev-0.4", maxPlayers = 10, capabilities = Array.Empty<string>() },
            new { serverType = "PersistentWorld", regionId = "arrakis-local", buildVersion = overLengthIdentifier, maxPlayers = 10, capabilities = Array.Empty<string>() },
            new { serverType = "PersistentWorld", regionId = "arrakis-local", buildVersion = "dev-0.4", maxPlayers = 10, capabilities = new[] { overLengthIdentifier } },
            new { serverType = "PersistentWorld", regionId = "arrakis-local", buildVersion = "dev-0.4", maxPlayers = 10, capabilities = tooManyCapabilities }
        })
        {
            using var request = CreateRegisterRequest(payload, ServerRegistryApiFactory.DefaultBootstrapKey);
            var response = await _client.SendAsync(request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.Equal(0, await fixture.CountServersAsync());
    }

    [Fact]
    public async Task ValidRegistrationReturnsNoStoreTokenAndPersistsSha256HashOnly()
    {
        var beforeUtc = DateTimeOffset.UtcNow.AddSeconds(-1);
        var payload = new
        {
            serverType = "PersistentWorld",
            regionId = "arrakis-local_01.south",
            buildVersion = "dev-0.4",
            maxPlayers = 40,
            capabilities = new[] { "Movement", "combat", "movement", "Harvester" }
        };

        using var request = CreateRegisterRequest(payload, ServerRegistryApiFactory.DefaultBootstrapKey);
        var response = await _client.SendAsync(request);
        var afterUtc = DateTimeOffset.UtcNow.AddSeconds(1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(response.Headers.CacheControl);
        Assert.True(response.Headers.CacheControl.NoStore);

        var registration = await response.Content.ReadFromJsonAsync<ServerRegistrationResult>();
        Assert.NotNull(registration);
        Assert.Equal("Registering", registration.LifecycleState);
        Assert.Equal(15, registration.HeartbeatIntervalSeconds);
        Assert.True(registration.RegisteredAtUtc >= beforeUtc && registration.RegisteredAtUtc <= afterUtc);
        Assert.True(Guid.TryParseExact(registration.ServerId, "N", out var parsedGuid));
        Assert.NotEqual(Guid.Empty, parsedGuid);

        var decodedTokenBytes = DecodeUrlSafeBase64(registration.AccessToken);
        Assert.Equal(32, decodedTokenBytes.Length);

        var persisted = await fixture.ReadServerAsync(new ServerId(parsedGuid));
        Assert.NotNull(persisted);
        Assert.Equal(ServerType.PersistentWorld, persisted.Type);
        Assert.Equal("arrakis-local_01.south", persisted.RegionId);
        Assert.Equal("dev-0.4", persisted.BuildVersion);
        Assert.Equal(40, persisted.MaxPlayers);
        Assert.Equal(new[] { "Movement", "combat", "Harvester" }, persisted.Capabilities);
        Assert.Equal(ServerLifecycleState.Registering, persisted.LifecycleState);
        Assert.Equal(ServerHealthStatus.Starting, persisted.Health);
        Assert.False(persisted.IsReady);
        Assert.False(persisted.IsStale);
        Assert.Equal(0, persisted.CurrentPlayers);

        var rawTokenUtf8 = Encoding.UTF8.GetBytes(registration.AccessToken);
        var expectedHash = SHA256.HashData(rawTokenUtf8);
        Assert.Equal(32, persisted.AccessTokenHash.Length);
        Assert.NotEqual(rawTokenUtf8, persisted.AccessTokenHash);
        Assert.Equal(expectedHash, persisted.AccessTokenHash);
    }

    [Fact]
    public async Task RepeatingSameRegistrationCreatesDistinctServerAndToken()
    {
        var payload = ValidPayload();

        using var firstRequest = CreateRegisterRequest(payload, ServerRegistryApiFactory.DefaultBootstrapKey);
        using var secondRequest = CreateRegisterRequest(payload, ServerRegistryApiFactory.DefaultBootstrapKey);

        var firstResponse = await _client.SendAsync(firstRequest);
        var secondResponse = await _client.SendAsync(secondRequest);

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);

        var first = await firstResponse.Content.ReadFromJsonAsync<ServerRegistrationResult>();
        var second = await secondResponse.Content.ReadFromJsonAsync<ServerRegistrationResult>();

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first.ServerId, second.ServerId);
        Assert.NotEqual(first.AccessToken, second.AccessToken);
        Assert.Equal(2, await fixture.CountServersAsync());
    }

    private static object ValidPayload() => new
    {
        serverType = "Test",
        regionId = "arrakis-local",
        buildVersion = "dev-0.4",
        maxPlayers = 10,
        capabilities = new[] { "movement", "combat" }
    };

    private static HttpRequestMessage CreateRegisterRequest(object payload, string? bootstrapKey = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/servers/register")
        {
            Content = JsonContent.Create(payload)
        };
        if (bootstrapKey is not null)
        {
            request.Headers.Add("X-Dune-Bootstrap-Key", bootstrapKey);
        }

        return request;
    }

    private static byte[] DecodeUrlSafeBase64(string urlSafeToken)
    {
        var base64 = urlSafeToken.Replace('-', '+').Replace('_', '/');
        var padding = (4 - (base64.Length % 4)) % 4;
        if (padding > 0)
        {
            base64 = base64.PadRight(base64.Length + padding, '=');
        }

        return Convert.FromBase64String(base64);
    }
}
