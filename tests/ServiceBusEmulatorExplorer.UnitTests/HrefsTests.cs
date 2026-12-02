using ServiceBusEmulatorExplorer.Components;
using ServiceBusEmulatorExplorer.Models;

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

    [Fact]
    public void Explorer_links_name_the_tab_in_the_path()
    {
        Hrefs.Explorer(EntityAddress.ForQueue("orders")).ShouldBe("queues/orders");
        Hrefs.Explorer(EntityAddress.ForQueue("orders"), true).ShouldBe("queues/orders/dead-letter");
        Hrefs.Explorer(EntityAddress.ForSubscription("events", "all"), true)
            .ShouldBe("topics/events/subscriptions/all/dead-letter");
    }

    [Theory]
    [InlineData("queues/orders", false)]
    [InlineData("queues/orders/dead-letter", true)]
    [InlineData("queues/dead-letter", false)]
    [InlineData("queues/orders%2Fdead-letter", false)]
    [InlineData("queues/orders/dead-letter?message=4", true)]
    [InlineData("topics/events/subscriptions/dead-letter", false)]
    [InlineData("topics/events/subscriptions/all/dead-letter", true)]
    [InlineData("topics/dead-letter", false)]
    public void The_dead_letter_tab_is_told_from_an_entity_called_dead_letter(string path, bool deadLetter)
    {
        Hrefs.IsDeadLetterTab(path).ShouldBe(deadLetter);
    }

    [Theory]
    [InlineData("queues/orders", false)]
    [InlineData("queues/orders?message=7", false)]
    [InlineData("queues/orders/dead-letter", true)]
    [InlineData("queues/orders/dead-letter?message=7#x", true)]
    [InlineData("topics", null)]
    [InlineData("queues", null)]
    [InlineData("", null)]
    [InlineData("queues/invoices", null)]
    [InlineData("queues/invoices/dead-letter", null)]
    [InlineData("topics/orders/subscriptions/dead-letter", null)]
    public void TabOf_names_the_tab_only_for_the_entity_s_own_addresses(string path, bool? deadLetter)
    {
        Hrefs.TabOf(path, EntityAddress.ForQueue("orders")).ShouldBe(deadLetter);
    }

    [Theory]
    [InlineData("topics/events/subscriptions/all%2Fdead-letter", false)]
    [InlineData("topics/events/subscriptions/all%2fdead-letter/dead-letter", true)]
    [InlineData("topics/events/subscriptions/all", null)]
    [InlineData("queues/events/dead-letter", null)]
    public void TabOf_compares_unescaped_names(string path, bool? deadLetter)
    {
        Hrefs.TabOf(path, EntityAddress.ForSubscription("events", "all/dead-letter")).ShouldBe(deadLetter);
    }
}
