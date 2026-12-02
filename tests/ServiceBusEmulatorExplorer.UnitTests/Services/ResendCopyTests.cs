using Azure.Messaging.ServiceBus;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class ResendCopyTests
{
    [Fact]
    public void Copy_without_a_new_id_keeps_the_message_id_and_everything_but_the_dead_letter_properties()
    {
        ServiceBusReceivedMessage dead = DeadLetter("order-7");

        ServiceBusMessage copy = ResendCopy.Create(dead, newMessageId: false);

        copy.MessageId.ShouldBe("order-7");
        copy.Body.ToString().ShouldBe("""{"id":7}""");
        copy.ContentType.ShouldBe("application/json");
        copy.Subject.ShouldBe("order-created");
        copy.CorrelationId.ShouldBe("checkout-7");
        copy.ApplicationProperties.ShouldBe(new Dictionary<string, object> { ["priority"] = "high" });
    }

    [Fact]
    public void Copy_with_a_new_id_keeps_the_original_id_in_OriginalMessageId()
    {
        ServiceBusReceivedMessage dead = DeadLetter("order-7");

        ServiceBusMessage copy = ResendCopy.Create(dead, newMessageId: true);

        Guid.TryParse(copy.MessageId, out _).ShouldBeTrue();
        copy.Body.ToString().ShouldBe("""{"id":7}""");
        copy.Subject.ShouldBe("order-created");
        copy.CorrelationId.ShouldBe("checkout-7");
        copy.ApplicationProperties.ShouldBe(new Dictionary<string, object>
        {
            ["priority"] = "high",
            [ResendCopy.OriginalMessageIdProperty] = "order-7"
        });
    }

    [Fact]
    public void Copy_of_an_earlier_copy_keeps_the_earliest_OriginalMessageId()
    {
        ServiceBusReceivedMessage dead = DeadLetter("2b0c6c4e-0d55-4c55-9f8b-3d8f1f0e8a11", "order-7");

        ServiceBusMessage copy = ResendCopy.Create(dead, newMessageId: true);

        copy.MessageId.ShouldNotBe("2b0c6c4e-0d55-4c55-9f8b-3d8f1f0e8a11");
        copy.ApplicationProperties[ResendCopy.OriginalMessageIdProperty].ShouldBe("order-7");
    }

    [Fact]
    public void Each_copy_with_a_new_id_gets_its_own_id()
    {
        ServiceBusReceivedMessage dead = DeadLetter("order-7");

        ResendCopy.Create(dead, newMessageId: true).MessageId
            .ShouldNotBe(ResendCopy.Create(dead, newMessageId: true).MessageId);
    }

    private static ServiceBusReceivedMessage DeadLetter(string messageId, string? originalMessageId = null)
    {
        Dictionary<string, object> properties = new()
        {
            ["priority"] = "high",
            ["DeadLetterReason"] = "validation-failed",
            ["DeadLetterErrorDescription"] = "bad"
        };
        if (originalMessageId is not null)
        {
            properties[ResendCopy.OriginalMessageIdProperty] = originalMessageId;
        }

        return ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: BinaryData.FromString("""{"id":7}"""),
            messageId: messageId,
            contentType: "application/json",
            subject: "order-created",
            correlationId: "checkout-7",
            sequenceNumber: 7,
            properties: properties);
    }
}
