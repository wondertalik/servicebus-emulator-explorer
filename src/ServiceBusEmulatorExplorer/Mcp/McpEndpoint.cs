using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using ServiceBusEmulatorExplorer.Configuration;

namespace ServiceBusEmulatorExplorer.Mcp;

/// <summary>
/// The MCP server: registered always, mapped at <see cref="Path"/> only when <c>Explorer:McpEnabled</c> is true.
/// </summary>
public static class McpEndpoint
{
    public const string Path = "/mcp";

    public const string ServerName = "servicebus-emulator-explorer";

    /// <summary>
    /// The SDK's serializer options for tool arguments and results, except that null fields are written: the
    /// generated output schemas list every result field as required, so a dropped null fails client validation.
    /// </summary>
    public static JsonSerializerOptions ToolSerializerOptions { get; } = CreateToolSerializerOptions();

    /// <summary>
    /// The release version (from version.txt through the build), without the source revision suffix.
    /// </summary>
    public static string ReleaseVersion { get; } = ReadReleaseVersion();

    /// <summary>
    /// Registers the MCP server over stateless Streamable HTTP and caps the SDK's logging.
    /// </summary>
    public static IServiceCollection AddExplorerMcp(this IServiceCollection services)
    {
        services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation { Name = ServerName, Version = ReleaseVersion };
                // Present even when no tool is registered, so tools/list answers with an empty list.
                options.ToolCollection ??= [];
            })
            .WithHttpTransport(transport =>
                // The SDK default, set so that an upgrade cannot turn sessions on. Stateless mode also leaves the
                // legacy SSE endpoints unmapped (the switch for them is obsolete in 2.4.0).
                transport.SessionMode = HttpServerSessionMode.Stateless)
            .WithRequestFilters(filters => filters.AddCallToolFilter(ToolErrorFilter.Create))
            .WithTools<EntityTools>(ToolSerializerOptions)
            .WithTools<MessageTools>(ToolSerializerOptions)
            .WithTools<WriteTools>(ToolSerializerOptions);
        // In read-only mode the server never knows the write tools: they are taken out of its tool collection
        // when its options are built, from the validated settings, before any request is served.
        services.AddOptions<McpServerOptions>().PostConfigure<IOptions<ExplorerOptions>>((mcp, explorer) =>
            RemoveWriteToolsWhenReadOnly(mcp, explorer.Value));
        services.AddMcpLogCap();
        services.AddSingleton<McpRequestGuard>();
        return services;
    }

    /// <summary>
    /// Maps the endpoint when the setting is on. The paths are answered explicitly either way, because the Razor
    /// components' catch-all route would otherwise take them (a POST gets 400, a GET the not-found page).
    /// </summary>
    public static WebApplication MapExplorerMcp(this WebApplication app)
    {
        ExplorerOptions explorer = app.Services.GetRequiredService<IOptions<ExplorerOptions>>().Value;
        if (!explorer.McpEnabled)
        {
            app.Map(Path, () => Results.Text(
                $"The MCP endpoint is off. Set {ExplorerSettings.ExplorerMcpEnabled} to true to turn it on.",
                statusCode: StatusCodes.Status404NotFound));
            return app;
        }

        if (explorer.McpToken.Length == 0)
        {
            app.Logger.LogWarning(
                "MCP endpoint is on without a token: any program that reaches the port can call its tools; set {Setting}",
                ExplorerSettings.ExplorerMcpToken);
        }

        app.MapMcp(Path).AddEndpointFilter<IEndpointConventionBuilder, McpRequestGuard>();
        // Stateless: no session stream to GET and no session to DELETE.
        app.MapMethods(Path, [HttpMethods.Get, HttpMethods.Delete], (HttpContext context) =>
        {
            context.Response.Headers.Allow = HttpMethods.Post;
            return Results.Text("The MCP endpoint is stateless and takes POST only.",
                statusCode: StatusCodes.Status405MethodNotAllowed);
        }).AddEndpointFilter<McpRequestGuard>();
        return app;
    }

    /// <summary>
    /// Takes the write tools out of the server's tool collection when the explorer runs read-only.
    /// </summary>
    public static void RemoveWriteToolsWhenReadOnly(McpServerOptions mcp, ExplorerOptions explorer)
    {
        if (!explorer.ReadOnly || mcp.ToolCollection is null)
        {
            return;
        }

        foreach (string name in WriteTools.Names)
        {
            if (mcp.ToolCollection.TryGetPrimitive(name, out McpServerTool? tool))
            {
                mcp.ToolCollection.Remove(tool);
            }
        }
    }

    private static JsonSerializerOptions CreateToolSerializerOptions()
    {
        JsonSerializerOptions options = new(McpJsonUtilities.DefaultOptions)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.Never
        };
        options.MakeReadOnly();
        return options;
    }

    private static string ReadReleaseVersion()
    {
        string? informational = typeof(McpEndpoint).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        return informational?.Split('+')[0] ?? "0.0.0";
    }
}
