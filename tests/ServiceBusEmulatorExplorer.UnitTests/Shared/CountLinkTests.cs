using Bunit;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.UnitTests.Shared;

public sealed class CountLinkTests : ExplorerComponentTest
{
    [Fact]
    public void A_count_links_to_its_target_with_a_name_that_says_where_it_goes()
    {
        IRenderedComponent<CountLink> link = RenderLink(new MessageCount(3, false), "dead letter");

        AngleSharp.Dom.IElement anchor = link.Find("a");
        anchor.GetAttribute("href").ShouldBe("queues/orders/dead-letter");
        anchor.TextContent.ShouldBe("3");
        anchor.GetAttribute("aria-label").ShouldBe("3 dead letters of orders");
    }

    [Fact]
    public void A_count_of_one_is_named_in_the_singular()
    {
        IRenderedComponent<CountLink> link = RenderLink(new MessageCount(1, false), "active message");

        link.Find("a").GetAttribute("aria-label").ShouldBe("1 active message of orders");
    }

    [Fact]
    public void Zero_is_plain_text()
    {
        IRenderedComponent<CountLink> link = RenderLink(MessageCount.Zero, "message");

        link.FindAll("a").ShouldBeEmpty();
        link.Markup.Trim().ShouldBe("0");
    }

    [Fact]
    public void A_count_still_loading_is_plain_text()
    {
        IRenderedComponent<CountLink> link = RenderLink(null, "message");

        link.FindAll("a").ShouldBeEmpty();
        link.Markup.Trim().ShouldBe("…");
    }

    [Fact]
    public void A_capped_count_is_a_link()
    {
        IRenderedComponent<CountLink> link = RenderLink(new MessageCount(1000, true), "message");

        link.Find("a").TextContent.ShouldBe("1000+");
        link.Find("a").GetAttribute("aria-label").ShouldBe("1000+ messages of orders");
    }

    [Fact]
    public void The_entity_name_is_escaped_in_the_link_and_kept_in_the_name()
    {
        IRenderedComponent<CountLink> link = Render<CountLink>(parameters => parameters
            .Add(count => count.Count, new MessageCount(2, false))
            .Add(count => count.Entity, EntityAddress.ForSubscription("events/eu", "all"))
            .Add(count => count.What, "message"));

        link.Find("a").GetAttribute("href").ShouldBe("topics/events%2Feu/subscriptions/all");
        link.Find("a").GetAttribute("aria-label").ShouldBe("2 messages of events/eu/subscriptions/all");
    }

    private IRenderedComponent<CountLink> RenderLink(MessageCount? count, string what)
    {
        return Render<CountLink>(parameters => parameters
            .Add(link => link.Count, count)
            .Add(link => link.Entity, EntityAddress.ForQueue("orders"))
            .Add(link => link.DeadLetter, what == "dead letter")
            .Add(link => link.What, what));
    }
}
