using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ServiceBusEmulatorExplorer.Health;

/// <summary>
/// Registers the health checks and maps <c>/health/live</c> and <c>/health/ready</c>.
/// </summary>
public static class HealthEndpoints
{
    public const string LivePath = "/health/live";

    public const string ReadyPath = "/health/ready";

    public const string LiveTag = "live";

    public const string ReadyTag = "ready";

    public static IHealthChecksBuilder AddExplorerHealthChecks(this IServiceCollection services)
    {
        services.AddHttpClient(EmulatorHealthCheck.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(5));
        return services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy("Process is up"), tags: [LiveTag])
            .AddCheck<EmulatorHealthCheck>(EmulatorHealthCheck.Name, tags: [ReadyTag],
                timeout: TimeSpan.FromSeconds(10));
    }

    public static WebApplication MapExplorerHealthEndpoints(this WebApplication app)
    {
        app.MapHealthChecks(LivePath, Options(LiveTag));
        app.MapHealthChecks(ReadyPath, Options(ReadyTag));
        return app;
    }

    private static HealthCheckOptions Options(string tag)
    {
        return new()
        {
            Predicate = registration => registration.Tags.Contains(tag),
            ResponseWriter = HealthResponseWriter.WriteAsync
        };
    }
}
