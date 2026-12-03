using Dune.Backend.Application.Modules.ServerRegistry;

namespace Dune.Backend.Api.Modules.ServerRegistry;

/// <summary>Marks server records unhealthy when their heartbeat lease expires.</summary>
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
                var markedStale = registry.MarkStaleServers(
                    DateTimeOffset.UtcNow,
                    TimeSpan.FromSeconds(options.StaleAfterSeconds));

                if (markedStale > 0)
                {
                    logger.LogWarning("Marked {ServerCount} server process(es) unhealthy after missed heartbeats.", markedStale);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal application shutdown.
        }
    }
}
