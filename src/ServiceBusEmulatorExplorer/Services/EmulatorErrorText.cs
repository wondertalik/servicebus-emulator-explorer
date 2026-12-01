using System.Net.Sockets;
using Azure;
using Azure.Messaging.ServiceBus;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// An error as the UI shows it: a short summary, and the full text for the details area.
/// </summary>
public sealed record EmulatorError(string Summary, string Detail);

/// <summary>
/// Turns an exception from a call to the emulator into a short message; the full text stays available.
/// </summary>
public static class EmulatorErrorText
{
    private const int SummaryLimit = 200;

    /// <param name="exception">The exception the call threw.</param>
    /// <param name="host">Emulator host the call went to.</param>
    /// <param name="port">Port the call went to: the HTTP port for the admin API, the AMQP port for messages.</param>
    public static EmulatorError Describe(Exception exception, string host, int port)
    {
        List<Exception> chain = [];
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            chain.Add(current);
        }

        string detail = string.Join(Environment.NewLine,
            chain.Select(item => $"{item.GetType().Name}: {item.Message}"));
        string summary = chain.Any(IsUnreachable)
            ? $"The emulator did not answer at {host}:{port}."
            : FirstLine(exception.Message);
        return new EmulatorError(summary, detail);
    }

    private static bool IsUnreachable(Exception exception)
    {
        return exception switch
        {
            HttpRequestException or SocketException or TimeoutException => true,
            ServiceBusException serviceBus => serviceBus.Reason is ServiceBusFailureReason.ServiceCommunicationProblem
                or ServiceBusFailureReason.ServiceTimeout,
            RequestFailedException requestFailed => requestFailed.Status == 0,
            _ => false
        };
    }

    private static string FirstLine(string message)
    {
        string line = message.Split('\n', 2)[0].Trim();
        return line.Length <= SummaryLimit ? line : string.Concat(line.AsSpan(0, SummaryLimit), "…");
    }
}
