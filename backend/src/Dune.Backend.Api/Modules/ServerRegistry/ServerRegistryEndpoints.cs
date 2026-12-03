using System.Security.Cryptography;
using System.Text;
using Dune.Backend.Api.Modules.ServerRegistry;
using Dune.Backend.Application.Modules.ServerRegistry;
using Dune.Backend.Domain.Modules.ServerRegistry;

namespace Dune.Backend.Api.Modules.ServerRegistry;

public static class ServerRegistryEndpoints
{
    public static IEndpointRouteBuilder MapServerRegistryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/v1/servers/register", RegisterServer);
        endpoints.MapPost("/api/v1/servers/{serverId}/heartbeat", RecordHeartbeat);
        return endpoints;
    }

    private static async Task<IResult> RegisterServer(
        HttpContext context,
        RegisterServerHttpRequest? request,
        IServerRegistry registry,
        ServerRegistryOptions options)
    {
        var configuredBootstrapKey = options.BootstrapKey;
        if (string.IsNullOrWhiteSpace(configuredBootstrapKey) || Encoding.UTF8.GetByteCount(configuredBootstrapKey) < 32)
        {
            return Results.Problem(
                title: "Server registration is not configured.",
                detail: "Set ServerRegistry:BootstrapKey to a secret containing at least 32 UTF-8 bytes.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var suppliedBootstrapKey = context.Request.Headers["X-Dune-Bootstrap-Key"].ToString();
        if (!FixedTimeSecretEquals(configuredBootstrapKey, suppliedBootstrapKey))
        {
            return Results.Unauthorized();
        }

        if (request is null)
        {
            return Results.BadRequest(new { error = "A registration request body is required." });
        }

        if (!Enum.TryParse<ServerType>(request.ServerType, ignoreCase: true, out var serverType)
            || !Enum.IsDefined(typeof(ServerType), serverType))
        {
            return Results.BadRequest(new { error = "serverType must be PersistentWorld, Duel, or Test." });
        }

        if (!IsValidIdentifier(request.RegionId, 64))
        {
            return Results.BadRequest(new { error = "regionId must be 1-64 characters using letters, numbers, '.', '_' or '-'." });
        }

        if (string.IsNullOrWhiteSpace(request.BuildVersion) || request.BuildVersion.Length > 64)
        {
            return Results.BadRequest(new { error = "buildVersion must be 1-64 characters." });
        }

        if (request.MaxPlayers is < 1 or > 1000)
        {
            return Results.BadRequest(new { error = "maxPlayers must be between 1 and 1000." });
        }

        var capabilities = request.Capabilities ?? [];
        if (capabilities.Length > 32 || capabilities.Any(value => string.IsNullOrWhiteSpace(value) || value.Length > 64))
        {
            return Results.BadRequest(new { error = "capabilities may contain at most 32 non-empty values, each no longer than 64 characters." });
        }

        var command = new RegisterServerCommand(
            serverType,
            request.RegionId!,
            request.BuildVersion!,
            request.MaxPlayers,
            capabilities.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());

        var registered = await registry.RegisterAsync(command, DateTimeOffset.UtcNow, options.HeartbeatIntervalSeconds, context.RequestAborted);
        context.Response.Headers["Cache-Control"] = "no-store";
        return Results.Ok(registered);
    }

    private static async Task<IResult> RecordHeartbeat(
        HttpContext context,
        string serverId,
        ServerHeartbeatHttpRequest? request,
        IServerRegistry registry)
    {
        if (!Guid.TryParseExact(serverId, "N", out var parsedId) || parsedId == Guid.Empty)
        {
            return Results.BadRequest(new { error = "serverId must be a valid server ID returned by registration." });
        }

        var authorization = context.Request.Headers["Authorization"].ToString();
        const string bearerPrefix = "Bearer ";
        if (!authorization.StartsWith(bearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return Results.Unauthorized();
        }

        var accessToken = authorization[bearerPrefix.Length..].Trim();
        if (accessToken.Length == 0)
        {
            return Results.Unauthorized();
        }

        if (request is null || request.CurrentPlayers < 0)
        {
            return Results.BadRequest(new { error = "A heartbeat body with a non-negative currentPlayers value is required." });
        }

        if (!Enum.TryParse<ServerHealthStatus>(request.Health, ignoreCase: true, out var health)
            || !Enum.IsDefined(typeof(ServerHealthStatus), health))
        {
            return Results.BadRequest(new { error = "health must be Starting, Healthy, Degraded, or Unhealthy." });
        }

        try
        {
            var result = await registry.RecordHeartbeatAsync(
                new ServerId(parsedId),
                accessToken,
                new ServerHeartbeatCommand(health, request.IsReady, request.CurrentPlayers),
                DateTimeOffset.UtcNow,
                context.RequestAborted);

            return Results.Ok(ToHeartbeatResponse(result.Server));
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound(new { error = "The server ID is not registered." });
        }
        catch (UnauthorizedAccessException)
        {
            return Results.Unauthorized();
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return Results.BadRequest(new { error = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Results.Conflict(new { error = exception.Message });
        }
    }

    private static ServerHeartbeatHttpResponse ToHeartbeatResponse(ServerSnapshot server) => new(
        server.Id.ToString(),
        server.LifecycleState.ToString(),
        server.Health.ToString(),
        server.IsReady,
        server.CurrentPlayers,
        server.MaxPlayers,
        server.AvailableSlots,
        server.CanAcceptPlayers,
        server.IsStale,
        server.LastHeartbeatUtc);

    private static bool IsValidIdentifier(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength || !char.IsAsciiLetterOrDigit(value[0]))
        {
            return false;
        }

        return value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');
    }

    private static bool FixedTimeSecretEquals(string expected, string supplied)
    {
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var suppliedBytes = Encoding.UTF8.GetBytes(supplied);
        return expectedBytes.Length == suppliedBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
    }
}

public sealed record RegisterServerHttpRequest(
    string? ServerType,
    string? RegionId,
    string? BuildVersion,
    int MaxPlayers,
    string[]? Capabilities);

public sealed record ServerHeartbeatHttpRequest(
    string? Health,
    bool IsReady,
    int CurrentPlayers);

public sealed record ServerHeartbeatHttpResponse(
    string ServerId,
    string LifecycleState,
    string Health,
    bool IsReady,
    int CurrentPlayers,
    int MaxPlayers,
    int AvailableSlots,
    bool CanAcceptPlayers,
    bool IsStale,
    DateTimeOffset LastHeartbeatUtc);
