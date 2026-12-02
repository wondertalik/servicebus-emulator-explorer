using Azure;
using Azure.Messaging.ServiceBus.Administration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using ServiceBusEmulatorExplorer.Configuration;

namespace ServiceBusEmulatorExplorer.Health;

/// <summary>
/// Readiness: the emulator's <c>/health</c> answers, then the admin API lists the first page of queues.
/// </summary>
public sealed class EmulatorHealthCheck(
    IHttpClientFactory httpClientFactory,
    ServiceBusAdministrationClient admin,
    IOptions<EmulatorOptions> options) : IHealthCheck
{
    public const string Name = "emulator";

    public const string HttpClientName = "emulator-health";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        Uri healthUri = new($"http://{options.Value.Host}:{options.Value.HttpPort}/health");
        try
        {
            using HttpClient client = httpClientFactory.CreateClient(HttpClientName);
            using HttpResponseMessage response = await client.GetAsync(healthUri, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return new HealthCheckResult(
                    context.Registration.FailureStatus,
                    $"Emulator {healthUri} returned {(int) response.StatusCode}");
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, $"Emulator {healthUri} did not answer",
                exception);
        }

        try
        {
            await foreach (Page<QueueProperties> _ in admin.GetQueuesAsync(cancellationToken).AsPages())
            {
                break;
            }
        }
        catch (Exception exception) when (exception is RequestFailedException or HttpRequestException
                                              or TaskCanceledException
                                              or UnauthorizedAccessException)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "Emulator admin API did not list queues",
                exception);
        }

        return HealthCheckResult.Healthy("Emulator answered and listed queues");
    }
}
