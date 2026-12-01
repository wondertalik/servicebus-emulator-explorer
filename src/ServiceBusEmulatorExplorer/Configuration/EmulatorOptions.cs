namespace ServiceBusEmulatorExplorer.Configuration;

/// <summary>
/// Where the Service Bus emulator is reached.
/// </summary>
public sealed record EmulatorOptions
{
    public const string SectionName = "Emulator";

    /// <summary>
    /// Emulator hostname.
    /// </summary>
    public required string Host { get; init; }

    /// <summary>
    /// AMQP port: peek, send and receive.
    /// </summary>
    public required int AmqpPort { get; init; }

    /// <summary>
    /// HTTP port: admin API and the emulator's health endpoint.
    /// </summary>
    public required int HttpPort { get; init; }
}
