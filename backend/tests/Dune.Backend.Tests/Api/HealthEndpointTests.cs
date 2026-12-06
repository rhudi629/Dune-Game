using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Dune.Backend.Tests.Api;

[Collection(ServerRegistryApiCollection.Name)]
public sealed class HealthEndpointTests(PostgresApiFixture fixture) : IAsyncLifetime
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    public Task InitializeAsync() => fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task LiveEndpointReturnsHealthyWhenApplicationIsRunning()
    {
        var response = await _client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var payload = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotNull(payload);
        Assert.Equal("healthy", payload.RootElement.GetProperty("status").GetString());
        Assert.Equal("DUNE Backend API", payload.RootElement.GetProperty("service").GetString());
    }

    [Fact]
    public async Task ReadyEndpointReturnsReadyWhenPostgreSqlIsAvailable()
    {
        var response = await _client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var payload = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotNull(payload);
        Assert.Equal("ready", payload.RootElement.GetProperty("status").GetString());
        Assert.Equal("connected", payload.RootElement.GetProperty("database").GetString());
    }

    [Fact]
    public async Task RootEndpointReturnsServiceMetadataAndVersion()
    {
        var response = await _client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var payload = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.NotNull(payload);
        Assert.Equal("DUNE Backend API", payload.RootElement.GetProperty("name").GetString());
        Assert.Equal("running", payload.RootElement.GetProperty("status").GetString());
        var version = payload.RootElement.GetProperty("version").GetString();
        Assert.False(string.IsNullOrWhiteSpace(version));
    }
}
