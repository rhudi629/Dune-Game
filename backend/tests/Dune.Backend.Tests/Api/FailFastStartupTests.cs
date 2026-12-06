using Npgsql;
using Xunit;

namespace Dune.Backend.Tests.Api;

public sealed class FailFastStartupTests
{
    [Fact]
    public void StartupFailsWhenConnectionStringIsMissing()
    {
        using var factory = new ServerRegistryApiFactory(connectionString: string.Empty);

        var exception = Assert.Throws<InvalidOperationException>(() => _ = factory.Server);
        Assert.Contains("ConnectionStrings:ServerRegistry", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void StartupFailsWhenPostgreSqlIsUnreachable()
    {
        const string unreachableConnectionString =
            "Host=127.0.0.1;Port=1;Database=dune_unreachable;Username=dune_test;Password=dune_test;Timeout=2";

        using var factory = new ServerRegistryApiFactory(unreachableConnectionString);

        Assert.ThrowsAny<NpgsqlException>(() => _ = factory.Server);
    }

    [Theory]
    [InlineData(4, 30)]
    [InlineData(121, 300)]
    [InlineData(15, 29)]
    public void StartupFailsWhenRegistryTimingOptionsAreInvalid(int heartbeatIntervalSeconds, int staleAfterSeconds)
    {
        using var factory = new ServerRegistryApiFactory(
            connectionString: "Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused",
            heartbeatIntervalSeconds: heartbeatIntervalSeconds,
            staleAfterSeconds: staleAfterSeconds);

        Assert.Throws<InvalidOperationException>(() => _ = factory.Server);
    }
}
