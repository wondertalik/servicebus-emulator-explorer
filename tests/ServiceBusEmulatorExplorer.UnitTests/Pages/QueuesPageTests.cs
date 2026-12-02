using Bunit;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Components.Pages;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.UnitTests.Pages;

public sealed class QueuesPageTests : ExplorerComponentTest
{
    private static readonly QueueSummary Orders = new("orders", "Active", 1024, false);

    private static readonly QueueSummary Invoices = new("invoices", "Active", 1024, true);

    [Fact]
    public void Queues_page_lists_queues_with_counts_from_peeking()
    {
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Orders, Invoices]);
        Messages.CountAsync(EntityAddress.ForQueue("orders"), Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(3, false), new MessageCount(2, false),
                new MessageCount(1, false)));
        Messages.CountAsync(EntityAddress.ForQueue("invoices"), Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(1000, true), MessageCount.Zero, MessageCount.Zero));

        IRenderedComponent<Queues> page = Render<Queues>();

        page.WaitForAssertion(() =>
        {
            page.Find("a[href='queues/orders']").TextContent.ShouldBe("orders");
            page.Find("a[href='queues/invoices']").TextContent.ShouldBe("invoices");
            CellTexts(page, "orders").ShouldBe(["orders", "Active", "6", "3", "1", "2", "1024", "No"]);
            CellTexts(page, "invoices").ShouldBe(["invoices", "Active", "1000+", "1000+", "0", "0", "1024", "Yes"]);
        });
    }

    [Fact]
    public void Queue_counts_link_to_the_tab_that_lists_them()
    {
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Orders]);
        Messages.CountAsync(EntityAddress.ForQueue("orders"), Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(3, false), new MessageCount(2, false),
                new MessageCount(1, false)));

        IRenderedComponent<Queues> page = Render<Queues>();

        page.WaitForAssertion(() =>
            page.Find("a[href='queues/orders']").Closest("tr")!.QuerySelectorAll("td a[aria-label]")
                .Select(link => (link.GetAttribute("href"), link.GetAttribute("aria-label")))
                .ShouldBe([
                    ("queues/orders", "6 messages of orders"),
                    ("queues/orders", "3 active messages of orders"),
                    ("queues/orders/dead-letter", "1 dead letter of orders"),
                    ("queues/orders", "2 scheduled messages of orders")
                ]));
    }

    [Fact]
    public void Zero_counts_on_the_queues_list_are_plain_text()
    {
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Orders]);

        IRenderedComponent<Queues> page = Render<Queues>();

        page.WaitForAssertion(() => CellTexts(page, "orders")[2].ShouldBe("0"));
        page.Find("a[href='queues/orders']").Closest("tr")!.QuerySelectorAll("td a[aria-label]").ShouldBeEmpty();
    }

    [Fact]
    public async Task Sorting_by_a_count_column_still_works()
    {
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Orders, Invoices]);
        Messages.CountAsync(EntityAddress.ForQueue("orders"), Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(1, false), MessageCount.Zero, MessageCount.Zero));
        Messages.CountAsync(EntityAddress.ForQueue("invoices"), Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(5, false), MessageCount.Zero, MessageCount.Zero));
        IRenderedComponent<Queues> page = Render<Queues>();
        page.WaitForAssertion(() => CellTexts(page, "invoices")[2].ShouldBe("5"));

        await page.InvokeAsync(() => page.FindAll("fluent-button[col-sort-button]")
            .Single(button => button.TextContent.Trim() == "Total").Click());

        page.WaitForAssertion(() => page.FindAll("td.name-cell a").Select(link => link.TextContent)
            .ShouldBe(["orders", "invoices"]));
    }

    [Fact]
    public void Queues_page_has_no_tab_strip_and_does_not_read_topics()
    {
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Orders]);

        IRenderedComponent<Queues> page = Render<Queues>();

        page.WaitForAssertion(() => page.Find("a[href='queues/orders']"));
        page.FindComponents<FluentTabs>().ShouldBeEmpty();
        Entities.DidNotReceive().GetTopicsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Queues_page_has_only_a_visually_hidden_heading()
    {
        IRenderedComponent<Queues> page = Render<Queues>();

        page.Find("h1.visually-hidden").TextContent.ShouldBe("Queues");
        page.FindAll("h1:not(.visually-hidden), h2").ShouldBeEmpty();
    }

    [Fact]
    public void Queues_toolbar_is_one_row_with_the_namespace_name_at_the_end()
    {
        IRenderedComponent<Queues> page = Render<Queues>();

        page.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement toolbar = page.Find(".toolbar");
            toolbar.QuerySelector("fluent-text-input").ShouldNotBeNull();
            toolbar.LastElementChild!.ClassName.ShouldBe("namespace-name");
            toolbar.LastElementChild.TextContent.ShouldBe("Namespace sbemulatorns");
            page.FindAll(".toolbar").Count.ShouldBe(1);
        });
    }

    [Fact]
    public void Opening_a_url_with_a_filter_applies_it()
    {
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Orders, Invoices]);
        Services.GetRequiredService<NavigationManager>().NavigateTo("queues?filter=inv");

        IRenderedComponent<Queues> page = Render<Queues>();

        page.WaitForAssertion(() =>
            page.FindAll("a[href^='queues/']").Select(link => link.TextContent).ShouldBe(["invoices"]));
        page.FindComponent<FluentTextInput>().Instance.Value.ShouldBe("inv");
    }

    [Fact]
    public async Task Typing_a_filter_puts_it_in_the_address_without_a_history_entry()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo("queues");
        IRenderedComponent<Queues> page = Render<Queues>();

        IRenderedComponent<FluentTextInput> filter = page.FindComponent<FluentTextInput>();
        await page.InvokeAsync(() => filter.Instance.ValueChanged.InvokeAsync("ord"));

        navigation.Uri.ShouldEndWith("/queues?filter=ord");
        navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeTrue();
    }

    [Fact]
    public async Task An_empty_filter_removes_the_parameter()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo("queues?filter=ord");
        IRenderedComponent<Queues> page = Render<Queues>();

        IRenderedComponent<FluentTextInput> filter = page.FindComponent<FluentTextInput>();
        await page.InvokeAsync(() => filter.Instance.ValueChanged.InvokeAsync(""));

        navigation.Uri.ShouldEndWith("/queues");
    }

    [Fact]
    public void Queues_page_shows_the_namespace_name()
    {
        IRenderedComponent<Queues> page = Render<Queues>();

        page.WaitForAssertion(() => page.Find(".namespace-name").TextContent.ShouldBe("Namespace sbemulatorns"));
    }

    [Fact]
    public void Queues_page_leaves_out_the_namespace_name_when_it_cannot_be_read()
    {
        Entities.GetNamespaceNameAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Connection refused"));
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Orders]);

        IRenderedComponent<Queues> page = Render<Queues>();

        page.WaitForAssertion(() =>
        {
            page.Find("a[href='queues/orders']");
            page.FindAll(".namespace-name").ShouldBeEmpty();
            page.FindComponents<FluentMessageBar>().ShouldBeEmpty();
        });
    }

    [Fact]
    public async Task Name_filter_is_case_insensitive()
    {
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Orders, Invoices]);
        IRenderedComponent<Queues> page = Render<Queues>();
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

        IRenderedComponent<Queues> page = Render<Queues>();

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
        IRenderedComponent<Queues> page = Render<Queues>();
        page.WaitForAssertion(() => page.Find("a[href='queues/orders']"));

        await page.InvokeAsync(page.Instance.RefreshAsync);
        await page.InvokeAsync(page.Instance.RefreshAsync);

        await Entities.Received(1).GetQueuesAsync(Arg.Any<CancellationToken>());
        counting.SetResult(new MessageCounts(MessageCount.Zero, MessageCount.Zero, MessageCount.Zero));
    }

    [Fact]
    public async Task Refresh_is_an_icon_button_disabled_while_loading_that_reads_the_list_again()
    {
        TaskCompletionSource<MessageCounts> counting = new();
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Orders]);
        Messages.CountAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>()).Returns(counting.Task);
        IRenderedComponent<Queues> page = Render<Queues>();
        page.WaitForAssertion(() => page.Find("a[href='queues/orders']"));

        RefreshButton.ShouldBeAnIconButtonNamedRefresh(RefreshButton.Find(page));
        RefreshButton.Find(page).Instance.Disabled.ShouldBeTrue();
        page.FindAll("fluent-spinner").ShouldNotBeEmpty();
        counting.SetResult(new MessageCounts(MessageCount.Zero, MessageCount.Zero, MessageCount.Zero));
        page.WaitForAssertion(() => RefreshButton.Find(page).Instance.Disabled.ShouldBeFalse());

        IRenderedComponent<FluentButton> refresh = RefreshButton.Find(page);
        await page.InvokeAsync(() => refresh.Instance.OnClick.InvokeAsync());

        await Entities.Received(2).GetQueuesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void The_filter_input_carries_the_class_that_sizes_it()
    {
        IRenderedComponent<Queues> page = Render<Queues>();

        page.FindComponent<FluentTextInput>().Instance.Class.ShouldBe("filter-input");
    }

    private static string[] CellTexts(IRenderedComponent<Queues> page, string queue)
    {
        return page.Find($"a[href='queues/{queue}']").Closest("tr")!
            .QuerySelectorAll("td")
            .Select(cell => cell.TextContent.Trim())
            .ToArray();
    }
}
