using System.Text.Json;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class MessagePropertiesJsonTests
{
    private static readonly DateTimeOffset Enqueued = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_dead_lettered_message_gives_the_three_groups_with_the_names_the_panel_shows()
    {
        MessageDetail detail = Detail() with
        {
            DeadLetterReason = "MaxDeliveryCountExceeded",
            DeadLetterErrorDescription = "Tried 3 times",
            DeadLetterSource = "orders",
            DeliveryCount = 3,
            CorrelationId = "c-1",
            ApplicationProperties = new Dictionary<string, string> { ["tenant"] = "north", ["Attempt"] = "3" }
        };

        string json = MessagePropertiesJson.Format(detail, null);

        json.ShouldBe("""
                      {
                        "deadLetter": {
                          "Reason": "MaxDeliveryCountExceeded",
                          "Description": "Tried 3 times",
                          "Source": "orders"
                        },
                        "system": {
                          "Message ID": "message-42",
                          "Sequence number": 42,
                          "State": "Active",
                          "Delivery count": 3,
                          "Enqueued": "2026-12-01T10:00:00.000Z",
                          "Scheduled enqueue": null,
                          "Expires": "2026-12-01T11:00:00.000Z",
                          "Time to live": "01:00:00",
                          "Content type": "application/json",
                          "Correlation ID": "c-1",
                          "Session ID": null,
                          "Partition key": null,
                          "Subject": "order-created",
                          "Reply to": null,
                          "To": null
                        },
                        "application": {
                          "Attempt": "3",
                          "tenant": "north"
                        }
                      }
                      """);
    }

    [Fact]
    public void A_live_message_has_no_dead_letter_object_and_an_empty_application_object()
    {
        using JsonDocument document = JsonDocument.Parse(MessagePropertiesJson.Format(Detail(), null));

        document.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(["system", "application"]);
        document.RootElement.GetProperty("application").EnumerateObject().ShouldBeEmpty();
    }

    [Fact]
    public void A_dead_letter_without_a_description_or_source_has_them_as_null()
    {
        MessageDetail detail = Detail() with { DeadLetterReason = "Rejected" };

        using JsonDocument document = JsonDocument.Parse(MessagePropertiesJson.Format(detail, null));

        JsonElement deadLetter = document.RootElement.GetProperty("deadLetter");
        deadLetter.GetProperty("Reason").GetString().ShouldBe("Rejected");
        deadLetter.GetProperty("Description").ValueKind.ShouldBe(JsonValueKind.Null);
        deadLetter.GetProperty("Source").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void Times_are_in_utc_whatever_offset_they_came_with()
    {
        TimeSpan tokyo = TimeSpan.FromHours(9);
        MessageDetail detail = Detail() with
        {
            EnqueuedTime = Enqueued.ToOffset(tokyo),
            ScheduledEnqueueTime = Enqueued.AddMinutes(-5).AddMilliseconds(250).ToOffset(tokyo),
            ExpiresAt = Enqueued.AddHours(1).ToOffset(tokyo)
        };

        JsonElement system = System(detail, null);

        system.GetProperty("Enqueued").GetString().ShouldBe("2026-12-01T10:00:00.000Z");
        system.GetProperty("Scheduled enqueue").GetString().ShouldBe("2026-12-01T09:55:00.250Z");
        system.GetProperty("Expires").GetString().ShouldBe("2026-12-01T11:00:00.000Z");
    }

    [Fact]
    public void A_message_without_its_own_time_to_live_expires_by_the_entity_default()
    {
        MessageDetail detail = Detail() with { TimeToLive = TimeSpan.MaxValue, ExpiresAt = DateTimeOffset.MaxValue };

        JsonElement system = System(detail, TimeSpan.FromDays(14));

        system.GetProperty("Expires").GetString().ShouldBe("2026-12-15T10:00:00.000Z");
        system.GetProperty("Time to live").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_message_that_never_expires_or_whose_default_is_not_known_has_no_expiry(bool defaultIsInfinite)
    {
        MessageDetail detail = Detail() with { TimeToLive = TimeSpan.MaxValue, ExpiresAt = DateTimeOffset.MaxValue };

        JsonElement system = System(detail, defaultIsInfinite ? TimeSpan.MaxValue : null);

        system.GetProperty("Expires").ValueKind.ShouldBe(JsonValueKind.Null);
        system.GetProperty("Time to live").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void Text_keeps_its_characters_and_the_document_stays_valid_json()
    {
        MessageDetail detail = Detail() with
        {
            Subject = "Zamówienie <nowe> & \"pilne\"",
            ApplicationProperties = new Dictionary<string, string> { ["note"] = "line one\nline two" }
        };

        string json = MessagePropertiesJson.Format(detail, null);

        json.ShouldContain("Zamówienie <nowe> & \\\"pilne\\\"");
        json.ShouldNotContain("\r");
        using JsonDocument document = JsonDocument.Parse(json);
        document.RootElement.GetProperty("system").GetProperty("Subject").GetString()
            .ShouldBe("Zamówienie <nowe> & \"pilne\"");
        document.RootElement.GetProperty("application").GetProperty("note").GetString().ShouldBe("line one\nline two");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_system_object_has_the_names_of_the_shared_property_list_in_its_order(bool ownTimeToLive)
    {
        MessageDetail detail = ownTimeToLive
            ? Detail()
            : Detail() with { TimeToLive = TimeSpan.MaxValue, ExpiresAt = DateTimeOffset.MaxValue };

        JsonElement system = System(detail, TimeSpan.FromDays(14));

        system.EnumerateObject().Select(property => property.Name)
            .ShouldBe(MessageSystemProperties.Of(detail, TimeSpan.FromDays(14)).Select(property => property.Name));
    }

    private static JsonElement System(MessageDetail detail, TimeSpan? entityDefault)
    {
        using JsonDocument document = JsonDocument.Parse(MessagePropertiesJson.Format(detail, entityDefault));
        return document.RootElement.GetProperty("system").Clone();
    }

    private static MessageDetail Detail()
    {
        return new MessageDetail
        {
            SequenceNumber = 42,
            MessageId = "message-42",
            State = "Active",
            DeliveryCount = 0,
            EnqueuedTime = Enqueued,
            ScheduledEnqueueTime = default,
            ExpiresAt = Enqueued.AddHours(1),
            TimeToLive = TimeSpan.FromHours(1),
            ContentType = "application/json",
            CorrelationId = null,
            SessionId = null,
            PartitionKey = null,
            ReplyTo = null,
            To = null,
            Subject = "order-created",
            Body = BinaryData.FromString("{}"),
            ApplicationProperties = new Dictionary<string, string>(),
            DeadLetterReason = null,
            DeadLetterErrorDescription = null,
            DeadLetterSource = null
        };
    }
}
