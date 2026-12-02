using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using Icons = Microsoft.FluentUI.AspNetCore.Components.Icons;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Components.Layout;
using ServiceBusEmulatorExplorer.Components.Pages;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.UnitTests.Layout;

public sealed class NavBarTests : ExplorerComponentTest
{
    [Fact]
    public void NavBar_links_logo_and_name_to_the_start_page_and_has_no_home_link()
    {
        IRenderedComponent<NavBar> bar = Render<NavBar>();

        bar.Find("a.app-title").GetAttribute("href").ShouldBe("");
        bar.Find("a.app-title img").ShouldNotBeNull();
        bar.Find("a.app-title").TextContent.Trim().ShouldBe("Service Bus Emulator Explorer");
        bar.FindAll("a.nav-home").ShouldBeEmpty();
        bar.FindAll("nav a").Select(link => link.TextContent.Trim()).ShouldNotContain("Home");
        bar.FindAll("nav a[href='']").Count.ShouldBe(1);
        bar.Find("a.nav-queues").GetAttribute("href").ShouldBe("queues");
        bar.Find("a.nav-topics").GetAttribute("href").ShouldBe("topics");
    }

    [Theory]
    [InlineData("", "nav-queues")]
    [InlineData("queues", "nav-queues")]
    [InlineData("queues/orders", "nav-queues")]
    [InlineData("queues/orders/dead-letter", "nav-queues")]
    [InlineData("topics", "nav-topics")]
    [InlineData("topics/events", "nav-topics")]
    [InlineData("topics/events/subscriptions/all", "nav-topics")]
    public void NavBar_marks_the_area_of_the_current_page(string path, string current)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);

        IRenderedComponent<NavBar> bar = Render<NavBar>();

        bar.FindAll("a[aria-current='page']").Select(link => link.ClassName).ShouldBe([current]);
    }

    [Fact]
    public void NavBar_marks_nothing_on_a_page_outside_both_areas()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("not-a-page");

        IRenderedComponent<NavBar> bar = Render<NavBar>();

        bar.FindAll("a[aria-current]").ShouldBeEmpty();
    }

    [Fact]
    public void NavBar_moves_the_marker_when_the_location_changes()
    {
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        IRenderedComponent<NavBar> bar = Render<NavBar>();
        bar.Find("a[aria-current='page']").ClassName.ShouldBe("nav-queues");

        navigation.NavigateTo("topics/events");

        bar.WaitForAssertion(() => bar.Find("a[aria-current='page']").ClassName.ShouldBe("nav-topics"));
    }

    [Fact]
    public void NavBar_shows_the_entity_counts_from_the_admin_api()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("queues/orders");
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Queue("orders"), Queue("invoices")]);
        Entities.GetTopicsAsync(Arg.Any<CancellationToken>()).Returns([new TopicSummary("events", "Active", 1024, 3)]);

        IRenderedComponent<NavBar> bar = Render<NavBar>();

        bar.WaitForAssertion(() =>
        {
            bar.Find("a.nav-queues").TextContent.ShouldBe("Queues (2)");
            bar.Find("a.nav-topics").TextContent.ShouldBe("Topics (1)");
        });
        Messages.DidNotReceive().CountAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void NavBar_shows_the_labels_without_a_number_while_the_counts_are_unknown()
    {
        TaskCompletionSource<IReadOnlyList<QueueSummary>> reading = new();
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns(reading.Task);
        Entities.GetTopicsAsync(Arg.Any<CancellationToken>())
            .Returns(new TaskCompletionSource<IReadOnlyList<TopicSummary>>().Task);
        Services.GetRequiredService<NavigationManager>().NavigateTo("topics/events");

        IRenderedComponent<NavBar> bar = Render<NavBar>();

        bar.Find("a.nav-queues").TextContent.ShouldBe("Queues");
        bar.Find("a.nav-topics").TextContent.ShouldBe("Topics");
        reading.SetResult([]);
    }

    [Fact]
    public void NavBar_shows_no_number_and_no_error_when_the_emulator_cannot_be_reached()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("queues/orders");
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("refused"));
        Entities.GetTopicsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("refused"));

        IRenderedComponent<NavBar> bar = Render<NavBar>();

        bar.WaitForAssertion(() => Entities.Received(1).GetTopicsAsync(Arg.Any<CancellationToken>()));
        bar.Find("a.nav-queues").TextContent.ShouldBe("Queues");
        bar.Find("a.nav-topics").TextContent.ShouldBe("Topics");
        bar.FindComponents<FluentMessageBar>().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_list_page_refresh_updates_the_count_in_the_bar()
    {
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>())
            .Returns([Queue("orders")], [Queue("orders"), Queue("invoices")]);
        IRenderedComponent<NavBar> bar = Render<NavBar>();
        IRenderedComponent<Queues> page = Render<Queues>();
        bar.WaitForAssertion(() => bar.Find("a.nav-queues").TextContent.ShouldBe("Queues (1)"));

        await page.InvokeAsync(page.Instance.RefreshAsync);

        bar.WaitForAssertion(() => bar.Find("a.nav-queues").TextContent.ShouldBe("Queues (2)"));
    }

    [Fact]
    public void Opening_the_queues_list_reads_the_queues_once_for_the_page_and_the_bar()
    {
        Entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Queue("orders")]);

        IRenderedComponent<NavBar> bar = Render<NavBar>();
        IRenderedComponent<Queues> page = Render<Queues>();

        page.WaitForAssertion(() => page.Find("a[href='queues/orders']"));
        bar.WaitForAssertion(() => bar.Find("a.nav-queues").TextContent.ShouldBe("Queues (1)"));
        Entities.Received(1).GetQueuesAsync(Arg.Any<CancellationToken>());
        Entities.Received(1).GetTopicsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Opening_the_topics_list_reads_the_topics_once_for_the_page_and_the_bar()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("topics");
        Entities.GetTopicsAsync(Arg.Any<CancellationToken>()).Returns([new TopicSummary("events", "Active", 1024, 3)]);

        IRenderedComponent<NavBar> bar = Render<NavBar>();
        IRenderedComponent<Topics> page = Render<Topics>();

        page.WaitForAssertion(() => page.Find("a[href='topics/events']"));
        bar.WaitForAssertion(() => bar.Find("a.nav-topics").TextContent.ShouldBe("Topics (1)"));
        Entities.Received(1).GetTopicsAsync(Arg.Any<CancellationToken>());
        Entities.Received(1).GetQueuesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void The_settings_button_opens_the_settings_panel_as_a_modal_drawer()
    {
        IRenderedComponent<FluentProviders> providers = Render<FluentProviders>();
        IRenderedComponent<NavBar> bar = Render<NavBar>();

        // The drawer's task ends only when it closes, so the click is not awaited.
        _ = bar.InvokeAsync(() => bar.FindComponents<FluentButton>()
            .Single(button => button.Instance.Class == "settings-button").Instance.OnClick.InvokeAsync());

        providers.WaitForAssertion(() => providers.FindComponents<SettingsPanel>().Count.ShouldBe(1));
        providers.Find("fluent-drawer").GetAttribute("type").ShouldBe("modal");
        providers.Find("fluent-drawer").GetAttribute("position").ShouldBe("end");
    }

    [Fact]
    public void The_settings_button_is_a_gear_icon_named_settings()
    {
        IRenderedComponent<NavBar> bar = Render<NavBar>();

        IRenderedComponent<FluentButton> settings = bar.FindComponents<FluentButton>()
            .Single(button => button.Instance.Class == "settings-button");
        settings.Instance.IconOnly.ShouldBeTrue();
        settings.Instance.IconStart.ShouldBeOfType<Icons.Regular.Size20.Settings>();
        settings.Instance.Title.ShouldBe("Settings");
        settings.Find("fluent-button").GetAttribute("aria-label").ShouldBe("Settings");
        settings.Find("fluent-button").TextContent.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void NavBar_holds_the_connection_badge()
    {
        IRenderedComponent<NavBar> bar = Render<NavBar>();

        bar.FindComponents<ConnectionBadge>().Count.ShouldBe(1);
    }

    private static QueueSummary Queue(string name)
    {
        return new QueueSummary(name, "Active", 1024, false);
    }
}
