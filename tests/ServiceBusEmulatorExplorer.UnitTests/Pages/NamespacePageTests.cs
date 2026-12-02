using Bunit;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Components.Pages;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.UnitTests.Pages;

public sealed class NamespacePageTests : ExplorerComponentTest
{
    private static readonly QueueSummary Orders = new("orders", "Active", 1024, false);

    private static readonly QueueSummary Invoices = new("invoices", "Active", 1024, true);

    [Fact]
    public void Queues_tab_lists_queues_with_counts_from_peeking()
    {
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Orders, Invoices]);
        Messages.CountAsync(EntityAddress.ForQueue("orders"), Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(3, false), new MessageCount(2, false),
                new MessageCount(1, false)));
        Messages.CountAsync(EntityAddress.ForQueue("invoices"), Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(1000, true), MessageCount.Zero, MessageCount.Zero));

        IRenderedComponent<Namespace> page = Render<Namespace>();

        page.WaitForAssertion(() =>
        {
            page.Markup.ShouldContain("Queues (2)");
            page.Find("a[href='queues/orders']").TextContent.ShouldBe("orders");
            page.Find("a[href='queues/invoices']").TextContent.ShouldBe("invoices");
            CellTexts(page, "orders").ShouldBe(["orders", "Active", "6", "3", "1", "2", "1024", "No"]);
            CellTexts(page, "invoices").ShouldBe(["invoices", "Active", "1000+", "1000+", "0", "0", "1024", "Yes"]);
        });
    }

    [Fact]
    public void Start_page_is_titled_queues_and_topics_with_the_namespace_name_below()
    {
        IRenderedComponent<Namespace> page = Render<Namespace>();

        page.WaitForAssertion(() =>
        {
            page.Find("h1").TextContent.ShouldBe("Queues and topics");
            page.Find(".namespace-name").TextContent.ShouldBe("Namespace sbemulatorns");
        });
    }

    [Fact]
    public void Start_page_leaves_out_the_namespace_name_when_it_cannot_be_read()
    {
        Entities.GetNamespaceNameAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Connection refused"));
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Orders]);

        IRenderedComponent<Namespace> page = Render<Namespace>();

        page.WaitForAssertion(() =>
        {
            page.Find("a[href='queues/orders']");
            page.FindAll(".namespace-name").ShouldBeEmpty();
            page.FindComponents<FluentMessageBar>().ShouldBeEmpty();
        });
    }

    [Fact]
    public void Topics_tab_lists_topics_with_their_subscription_count()
    {
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([]);
        Entities.GetTopicsAsync(Arg.Any<CancellationToken>()).Returns([new TopicSummary("events", "Active", 1024, 3)]);

        IRenderedComponent<Namespace> page = Render<Namespace>();

        page.WaitForAssertion(() =>
        {
            page.Markup.ShouldContain("Topics (1)");
            page.Find("a[href='topics/events']").Closest("tr")!.QuerySelectorAll("td")
                .Select(cell => cell.TextContent.Trim())
                .ShouldBe(["events", "Active", "3", "1024"]);
        });
    }

    [Fact]
    public async Task Name_filter_is_case_insensitive()
    {
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Orders, Invoices]);
        Messages.CountAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(MessageCount.Zero, MessageCount.Zero, MessageCount.Zero));
        IRenderedComponent<Namespace> page = Render<Namespace>();
        page.WaitForAssertion(() => page.FindAll("a[href^='queues/']").Count.ShouldBe(2));

        IRenderedComponent<FluentTextInput> filter = page.FindComponent<FluentTextInput>();
        await page.InvokeAsync(() => filter.Instance.ValueChanged.InvokeAsync("ORD"));

        page.WaitForAssertion(() =>
            page.FindAll("a[href^='queues/']").Select(link => link.TextContent).ShouldBe(["orders"]));
    }

    [Fact]
    public void Emulator_error_shows_a_message_bar_instead_of_an_empty_grid()
    {
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Connection refused (localhost:5300)"));

        IRenderedComponent<Namespace> page = Render<Namespace>();

        page.WaitForAssertion(() =>
        {
            IRenderedComponent<FluentMessageBar> bar = page.FindComponent<FluentMessageBar>();
            bar.Instance.Intent.ShouldBe(MessageBarIntent.Error);
            bar.Find(".error-summary").TextContent.ShouldBe("The emulator did not answer at localhost:5300.");
            bar.Find(".error-detail pre").TextContent.ShouldContain("Connection refused (localhost:5300)");
            page.FindAll("a[href^='queues/']").ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task Refresh_is_not_started_again_while_one_is_running()
    {
        TaskCompletionSource<MessageCounts> counting = new();
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Orders]);
        Messages.CountAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>()).Returns(counting.Task);
        IRenderedComponent<Namespace> page = Render<Namespace>();
        page.WaitForAssertion(() => page.Find("a[href='queues/orders']"));

        await page.InvokeAsync(page.Instance.RefreshAsync);
        await page.InvokeAsync(page.Instance.RefreshAsync);

        await Entities.Received(1).GetQueuesAsync(Arg.Any<CancellationToken>());
        counting.SetResult(new MessageCounts(MessageCount.Zero, MessageCount.Zero, MessageCount.Zero));
    }

    private static string[] CellTexts(IRenderedComponent<Namespace> page, string queue)
    {
        return page.Find($"a[href='queues/{queue}']").Closest("tr")!
            .QuerySelectorAll("td")
            .Select(cell => cell.TextContent.Trim())
            .ToArray();
    }
}
