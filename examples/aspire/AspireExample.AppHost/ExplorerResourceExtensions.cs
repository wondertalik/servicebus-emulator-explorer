using Aspire.Hosting.Azure;

namespace AspireExample.AppHost;

/// <summary>
/// Wiring shared by every way the example runs the explorer.
/// </summary>
public static class ExplorerResourceExtensions
{
    /// <summary>
    /// Points the explorer at the emulator, as the image block in AppHost.cs does, for the Dockerfile and source modes.
    /// </summary>
    public static IResourceBuilder<T> WithEmulator<T>(this IResourceBuilder<T> explorer,
        IResourceBuilder<AzureServiceBusResource> serviceBus)
        where T : IResourceWithEnvironment, IResourceWithEndpoints, IResourceWithWaitSupport
    {
        EndpointReference amqp = serviceBus.GetEndpoint("emulator");
        EndpointReference management = serviceBus.GetEndpoint("emulatorhealth");

        return explorer
            .WithEnvironment("EMULATOR_HOST", amqp.Property(EndpointProperty.Host))
            .WithEnvironment("EMULATOR_AMQP_PORT", amqp.Property(EndpointProperty.Port))
            .WithEnvironment("EMULATOR_HTTP_PORT", management.Property(EndpointProperty.Port))
            .WithHttpHealthCheck("/health/ready")
            .WaitFor(serviceBus)
            .WithParentRelationship(serviceBus);
    }

    /// <summary>
    /// Applies the example's read-only and MCP settings to the explorer.
    /// </summary>
    public static IResourceBuilder<T> WithExampleSettings<T>(this IResourceBuilder<T> explorer,
        IDistributedApplicationBuilder builder, ExampleSettings settings)
        where T : IResourceWithEnvironment
    {
        if (settings.ReadOnly)
        {
            explorer.WithEnvironment("EXPLORER_READONLY", "true");
        }

        if (settings.McpEnabled)
        {
            // A secret parameter: set it in the AppHost's user secrets or as Parameters__explorer-mcp-token.
            // Without a value the parameter shows ValueMissing and the explorer waits.
            IResourceBuilder<ParameterResource> token = builder.AddParameter("explorer-mcp-token", secret: true);
            explorer
                .WithEnvironment("EXPLORER_MCP_ENABLED", "true")
                .WithEnvironment("EXPLORER_MCP_TOKEN", token);
        }

        return explorer;
    }
}
