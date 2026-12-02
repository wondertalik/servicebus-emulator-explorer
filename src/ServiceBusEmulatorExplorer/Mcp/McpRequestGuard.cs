using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using ServiceBusEmulatorExplorer.Configuration;

namespace ServiceBusEmulatorExplorer.Mcp;

/// <summary>
/// Outcome of the checks on one MCP request.
/// </summary>
public enum McpRequestCheck
{
    Allowed,

    HostRefused,

    OriginRefused,

    TokenRefused
}

/// <summary>
/// Endpoint filter on <c>/mcp</c>: Host, then Origin, then token, before the SDK sees the request. The SDK checks
/// none of these. The token is read from the <c>Authorization</c> header only and never logged or returned. It is
/// compared through SHA-256 digests, so the comparison takes the same time whatever the presented length.
/// </summary>
public sealed class McpRequestGuard(IOptions<ExplorerOptions> explorer, ILogger<McpRequestGuard> logger)
    : IEndpointFilter
{
    private const string BearerPrefix = "Bearer ";

    private readonly IReadOnlySet<string> _allowedHosts = McpHosts.Parse(explorer.Value.McpAllowedHosts);

    private readonly byte[]? _tokenDigest = explorer.Value.McpToken.Length > 0
        ? SHA256.HashData(Encoding.UTF8.GetBytes(explorer.Value.McpToken))
        : null;

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        HttpRequest request = context.HttpContext.Request;
        McpRequestCheck check = Check(request.Host, request.Headers.Origin, request.Headers.Authorization);
        switch (check)
        {
            case McpRequestCheck.HostRefused:
                logger.LogWarning("MCP request refused: host {Host} is not allowed", request.Host.Host);
                return Results.Text(
                    $"This host is not allowed for the MCP endpoint. Add it to {ExplorerSettings.ExplorerMcpAllowedHosts}.",
                    statusCode: StatusCodes.Status403Forbidden);
            case McpRequestCheck.OriginRefused:
                logger.LogWarning("MCP request refused: origin is not allowed");
                return Results.Text(
                    $"This origin is not allowed for the MCP endpoint. Its host must be in {ExplorerSettings.ExplorerMcpAllowedHosts}.",
                    statusCode: StatusCodes.Status403Forbidden);
            case McpRequestCheck.TokenRefused:
                logger.LogWarning("MCP request refused: bearer token missing or wrong");
                context.HttpContext.Response.Headers.WWWAuthenticate = "Bearer";
                return Results.Text(
                    $"The MCP endpoint requires the bearer token set in {ExplorerSettings.ExplorerMcpToken}, sent as Authorization: Bearer <token>.",
                    statusCode: StatusCodes.Status401Unauthorized);
            default:
                return await next(context);
        }
    }

    /// <summary>
    /// Runs the three checks in order and returns the first that fails.
    /// </summary>
    public McpRequestCheck Check(HostString host, StringValues origin, StringValues authorization)
    {
        if (!_allowedHosts.Contains(host.Host))
        {
            return McpRequestCheck.HostRefused;
        }

        // Absent is fine (command-line clients send none); "null" and anything unparsable are refused.
        if (origin.Count > 0 && !IsAllowedOrigin(origin))
        {
            return McpRequestCheck.OriginRefused;
        }

        if (_tokenDigest is not null && !HasToken(authorization))
        {
            return McpRequestCheck.TokenRefused;
        }

        return McpRequestCheck.Allowed;
    }

    private bool IsAllowedOrigin(StringValues origin)
    {
        return origin.Count == 1
               && Uri.TryCreate(origin[0], UriKind.Absolute, out Uri? uri)
               && uri.Scheme is "http" or "https"
               && _allowedHosts.Contains(new HostString(uri.Authority).Host);
    }

    private bool HasToken(StringValues authorization)
    {
        if (authorization.Count != 1 || authorization[0] is not { } value
                                     || !value.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Digests have one length, so the comparison never returns early on a length difference.
        byte[] presented = SHA256.HashData(Encoding.UTF8.GetBytes(value[BearerPrefix.Length..]));
        return CryptographicOperations.FixedTimeEquals(presented, _tokenDigest);
    }
}
