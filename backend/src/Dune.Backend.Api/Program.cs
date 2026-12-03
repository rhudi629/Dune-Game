using Dune.Backend.Api.Modules.ServerRegistry;
using Dune.Backend.Application.Modules.ServerRegistry;
using Dune.Backend.Infrastructure.Database;
using Dune.Backend.Infrastructure.Modules.ServerRegistry;
using Npgsql;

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

var connectionString = builder.Configuration.GetConnectionString("ServerRegistry");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings:ServerRegistry is required. Set the ConnectionStrings__ServerRegistry environment variable.");
}

builder.Services.AddSingleton(registryOptions);
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton<IServerRegistry, PostgresServerRegistry>();
builder.Services.AddSingleton<PostgresDatabaseInitializer>();
builder.Services.AddHostedService<ServerHealthMonitor>();

var app = builder.Build();

// Apply versioned SQL migrations before the API accepts traffic. A missing/unavailable database
// is a startup failure; the API must not silently fall back to volatile in-memory storage.
await app.Services.GetRequiredService<PostgresDatabaseInitializer>().InitializeAsync();

// Liveness checks only the API process. Readiness also verifies the PostgreSQL dependency.
app.MapGet("/health/live", () => Results.Ok(new
{
    status = "healthy",
    service = "DUNE Backend API"
}));

app.MapGet("/health/ready", async (NpgsqlDataSource dataSource, CancellationToken cancellationToken) =>
{
    try
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT 1;", connection);
        await command.ExecuteScalarAsync(cancellationToken);
        return Results.Ok(new { status = "ready", database = "connected" });
    }
    catch (NpgsqlException)
    {
        return Results.Problem(
            title: "Backend dependencies are unavailable.",
            detail: "The PostgreSQL readiness check failed.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapGet("/", () => Results.Ok(new
{
    name = "DUNE Backend API",
    version = "0.3.0",
    status = "running"
}));

app.MapServerRegistryEndpoints();

app.Run();

public partial class Program { }
