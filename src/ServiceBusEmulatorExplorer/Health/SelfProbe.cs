namespace ServiceBusEmulatorExplorer.Health;

/// <summary>
/// The container healthcheck: calls the app's own liveness endpoint without starting the web host.
/// </summary>
public static class SelfProbe
{
    public const string Argument = "--healthcheck";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    public static bool IsRequested(string[] args)
    {
        return args.Contains(Argument, StringComparer.Ordinal);
    }

    /// <summary>
    /// Returns 0 when <c>/health/live</c> on the given port answers 200, otherwise 1.
    /// </summary>
    public static async Task<int> RunAsync(int port, CancellationToken cancellationToken)
    {
        using HttpClient client = new() { Timeout = Timeout };
        try
        {
            using HttpResponseMessage response = await client.GetAsync(
                $"http://127.0.0.1:{port}{HealthEndpoints.LivePath}",
                cancellationToken);
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException
                                              or ArgumentException)
        {
            return 1;
        }
    }
}
