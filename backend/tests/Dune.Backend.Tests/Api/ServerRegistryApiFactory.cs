using System.Globalization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace Dune.Backend.Tests.Api;

public sealed class ServerRegistryApiFactory(
    string? connectionString,
    string? bootstrapKey = ServerRegistryApiFactory.DefaultBootstrapKey,
    int heartbeatIntervalSeconds = 15,
    int staleAfterSeconds = 3600,
    LogLevel minimumLogLevel = LogLevel.Warning) : WebApplicationFactory<Program>
{
    public const string DefaultBootstrapKey = "dune-test-bootstrap-key-0123456789abcdef";

    public string? BootstrapKey => bootstrapKey;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("ConnectionStrings:ServerRegistry", connectionString ?? string.Empty);
        builder.UseSetting("ServerRegistry:BootstrapKey", bootstrapKey ?? string.Empty);
        builder.UseSetting("ServerRegistry:HeartbeatIntervalSeconds", heartbeatIntervalSeconds.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("ServerRegistry:StaleAfterSeconds", staleAfterSeconds.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("Logging:LogLevel:Default", minimumLogLevel.ToString());
        builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore", minimumLogLevel.ToString());
    }
}
