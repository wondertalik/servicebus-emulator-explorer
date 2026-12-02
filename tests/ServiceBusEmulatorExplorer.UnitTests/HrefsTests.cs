using ServiceBusEmulatorExplorer.Components;

namespace ServiceBusEmulatorExplorer.UnitTests;

public sealed class HrefsTests
{
    [Fact]
    public void Entity_names_are_escaped_as_one_path_segment()
    {
        Hrefs.Queue("a/b c").ShouldBe("queues/a%2Fb%20c");
        Hrefs.Topic("events/eu").ShouldBe("topics/events%2Feu");
        Hrefs.Subscription("events", "all/dead-letter").ShouldBe("topics/events/subscriptions/all%2Fdead-letter");
    }
}
