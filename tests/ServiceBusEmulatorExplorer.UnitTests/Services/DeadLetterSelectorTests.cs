using Azure.Messaging.ServiceBus;
using ServiceBusEmulatorExplorer.Mcp;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class DeadLetterSelectorTests
{
    private const string Body =
        """{"order":{"id":"o-7","total":42,"price":4.50,"paid":true,"note":null,"lines":[{"sku":"a"},{"sku":"b"}]}}""";

    [Theory]
    [InlineData("order.id", "o-7", true)]
    [InlineData("order.id", "o-8", false)]
    [InlineData("order.total", "42", true)]
    [InlineData("order.total", "42.0", false)]
    [InlineData("order.price", "4.50", true)]
    [InlineData("order.paid", "true", true)]
    [InlineData("order.paid", "True", false)]
    [InlineData("order.note", "null", true)]
    [InlineData("order.lines.1.sku", "b", true)]
    [InlineData("order.lines.2.sku", "b", false)]
    [InlineData("order.lines", "[]", false)]
    [InlineData("order", "o-7", false)]
    [InlineData("order.missing", "o-7", false)]
    [InlineData("id", "o-7", false)]
    public void DeadLetterSelector_body_field_compares_the_field_as_text(string path, string value, bool matches)
    {
        DeadLetterSelector.ByBodyField(path, value).Matches(Message(Body)).ShouldBe(matches);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("")]
    public void DeadLetterSelector_body_field_never_matches_a_body_that_is_not_json(string body)
    {
        DeadLetterSelector.ByBodyField("order.id", "o-7").Matches(Message(body)).ShouldBeFalse();
    }

    [Fact]
    public void DeadLetterSelector_body_field_never_matches_bytes_that_are_not_utf8()
    {
        ServiceBusReceivedMessage message = ServiceBusModelFactory.ServiceBusReceivedMessage(
            body: new BinaryData(new byte[] { 0xFF, 0x7B, 0x7D }), messageId: "m", sequenceNumber: 1);

        DeadLetterSelector.ByBodyField("a", "b").Matches(message).ShouldBeFalse();
    }

    [Fact]
    public void DeadLetterSelector_by_message_id_and_by_sequence_number()
    {
        ServiceBusReceivedMessage message = Message("{}");

        DeadLetterSelector.ByMessageId("m-1").Matches(message).ShouldBeTrue();
        DeadLetterSelector.ByMessageId("m-2").Matches(message).ShouldBeFalse();
        DeadLetterSelector.BySequenceNumber(7).Matches(message).ShouldBeTrue();
        DeadLetterSelector.BySequenceNumber(8).Matches(message).ShouldBeFalse();
    }

    [Fact]
    public void DeadLetterSelector_kind_never_carries_the_value()
    {
        DeadLetterSelector.ByBodyField("order.id", "secret-value").Kind.ShouldBe("body field");
        DeadLetterSelector.ByMessageId("secret-id").Kind.ShouldBe("message ID");
    }

    [Theory]
    [InlineData(null, null, null, null, "messageId", "Give one selector:")]
    [InlineData("a", 5L, null, null, "messageId", "Give only one selector:")]
    [InlineData("a", null, "x", "y", "messageId", "Give only one selector:")]
    [InlineData(null, null, "x", null, "bodyValue", "bodyValue is required together with bodyField.")]
    [InlineData(null, null, null, "y", "bodyField", "bodyField is required together with bodyValue.")]
    [InlineData("", null, null, null, "messageId", "messageId must not be empty.")]
    [InlineData(null, -1L, null, null, "sequenceNumber", "sequenceNumber must not be negative.")]
    [InlineData(null, null, "a..b", "secret-value", "bodyField", "bodyField must be a dot-separated path")]
    public void Selector_arguments_name_the_wrong_one_without_its_value(string? messageId, long? sequenceNumber,
        string? bodyField, string? bodyValue, string argument, string message)
    {
        ToolArgumentException exception = Should.Throw<ToolArgumentException>(() =>
            ToolArguments.Selector(messageId, sequenceNumber, bodyField, bodyValue));

        exception.Argument.ShouldBe(argument);
        exception.Message.ShouldStartWith(message);
        exception.Message.ShouldNotContain("secret-value");
    }

    private static ServiceBusReceivedMessage Message(string body)
    {
        return ServiceBusModelFactory.ServiceBusReceivedMessage(body: BinaryData.FromString(body), messageId: "m-1",
            sequenceNumber: 7);
    }
}
