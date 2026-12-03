using Dune.Backend.Api.Modules.ServerRegistry;
using Dune.Backend.Application.Modules.ServerRegistry;
using Npgsql;

namespace Dune.Backend.Api.Modules.ServerRegistry;

/// <summary>Marks server records unhealthy when their persisted heartbeat lease expires.</summary>
public sealed class ServerHealthMonitor(
    IServerRegistry registry,
    ServerRegistryOptions options,
    ILogger<ServerHealthMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    var markedStale = await registry.MarkStaleServersAsync(
                        DateTimeOffset.UtcNow,
                        TimeSpan.FromSeconds(options.StaleAfterSeconds),
                        stoppingToken);

                    if (markedStale > 0)
                    {
                        logger.LogWarning("Marked {ServerCount} server process(es) unhealthy after missed heartbeats.", markedStale);
                    }
                }
                catch (NpgsqlException exception) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(exception, "Could not update stale Server Registry records. The monitor will retry on its next cycle.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal application shutdown.
        }
    }
}
