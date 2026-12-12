using System.Globalization;
using System.Text.Json;
using Azure.Messaging.ServiceBus;

namespace AspireExample.Sender;

/// <summary>
/// Sends a fixed set of invented sample messages once, so the explorer has something to show, then stops the host.
/// </summary>
public sealed partial class SampleSender(
    ServiceBusClient client,
    IHostApplicationLifetime lifetime,
    ILogger<SampleSender> logger) : BackgroundService
{
    private const string OrdersQueue = "orders";

    private const string EventsTopic = "events";

    private const int OrderCount = 10;

    private static readonly string[] EventTypes = ["order-placed", "order-paid", "order-shipped", "order-delivered"];

    /// <summary>
    /// Sends the orders and the events, then stops the application.
    /// </summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await SendAsync(OrdersQueue, CreateOrders(), stoppingToken);
        await SendAsync(EventsTopic, CreateEvents(), stoppingToken);
        lifetime.StopApplication();
    }

    /// <summary>
    /// <see cref="OrderCount"/> JSON orders with a subject, a correlation ID and a priority property.
    /// </summary>
    private static IReadOnlyList<ServiceBusMessage> CreateOrders()
    {
        List<ServiceBusMessage> orders = [];
        for (int number = 1; number <= OrderCount; number++)
        {
            var order = new
            {
                orderId = $"ORD-{1000 + number}",
                customer = $"Customer {number:00}",
                items = (number % 4) + 1,
                total = Math.Round(number * 12.5m, 2),
                currency = "EUR"
            };
            ServiceBusMessage message = new(JsonSerializer.SerializeToUtf8Bytes(order))
            {
                MessageId = order.orderId,
                ContentType = "application/json",
                Subject = "order-created",
                CorrelationId = $"basket-{number:000}"
            };
            message.ApplicationProperties["priority"] = number % 3 == 0 ? "high" : "normal";
            orders.Add(message);
        }

        return orders;
    }

    /// <summary>
    /// Four JSON events for the topic; both subscriptions receive every one of them.
    /// </summary>
    private static IReadOnlyList<ServiceBusMessage> CreateEvents()
    {
        List<ServiceBusMessage> events = [];
        for (int index = 0; index < EventTypes.Length; index++)
        {
            string eventType = EventTypes[index];
            var payload = new
            {
                eventType,
                orderId = "ORD-1001",
                occurredAt = new DateTimeOffset(2026, 1, 15, 9, index * 15, 0, TimeSpan.Zero)
                    .ToString("O", CultureInfo.InvariantCulture)
            };
            events.Add(new ServiceBusMessage(JsonSerializer.SerializeToUtf8Bytes(payload))
            {
                ContentType = "application/json",
                Subject = eventType,
                CorrelationId = "basket-001"
            });
        }

        return events;
    }

    private async Task SendAsync(string entity, IReadOnlyList<ServiceBusMessage> messages,
        CancellationToken cancellationToken)
    {
        await using ServiceBusSender sender = client.CreateSender(entity);
        await sender.SendMessagesAsync(messages, cancellationToken);
        LogSent(messages.Count, entity);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Sent {Count} messages to {Entity}")]
    private partial void LogSent(int count, string entity);
}
