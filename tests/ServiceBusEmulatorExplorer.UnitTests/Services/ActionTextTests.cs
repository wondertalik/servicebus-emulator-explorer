using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class ActionTextTests
{
    [Theory]
    [InlineData(0, "0 messages")]
    [InlineData(1, "1 message")]
    [InlineData(2, "2 messages")]
    public void Plural_says_message_for_one_and_messages_otherwise(long count, string text)
    {
        ActionText.Plural(count).ShouldBe(text);
    }
}
