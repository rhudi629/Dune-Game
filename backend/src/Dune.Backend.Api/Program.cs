using Dune.Backend.Api.Modules.ServerRegistry;
using Dune.Backend.Application.Modules.ServerRegistry;
using Dune.Backend.Infrastructure.Modules.ServerRegistry;

var builder = WebApplication.CreateBuilder(args);

var registryOptions = builder.Configuration.GetSection("ServerRegistry").Get<ServerRegistryOptions>() ?? new ServerRegistryOptions();
if (registryOptions.HeartbeatIntervalSeconds is < 5 or > 120)
{
    throw new InvalidOperationException("ServerRegistry:HeartbeatIntervalSeconds must be between 5 and 120.");
}
if (registryOptions.StaleAfterSeconds < registryOptions.HeartbeatIntervalSeconds * 2)
{
    throw new InvalidOperationException("ServerRegistry:StaleAfterSeconds must be at least twice the heartbeat interval.");
}

builder.Services.AddSingleton(registryOptions);
builder.Services.AddSingleton<IServerRegistry, InMemoryServerRegistry>();
builder.Services.AddHostedService<ServerHealthMonitor>();

var app = builder.Build();

// Liveness confirms only that the API process is responding; it is not a dependency readiness check.
app.MapGet("/health/live", () => Results.Ok(new
{
    status = "healthy",
    service = "DUNE Backend API"
}));

app.MapGet("/", () => Results.Ok(new
{
    name = "DUNE Backend API",
    version = "0.2.0",
    status = "running"
}));

app.MapServerRegistryEndpoints();

app.Run();

// Keeps the entry point visible to future integration-test hosts.
public partial class Program { }
