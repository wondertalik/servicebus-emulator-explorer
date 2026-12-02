using Bunit;
using Bunit.TestDoubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Components.Pages;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.UnitTests.Pages;

public sealed class TopicsPageTests : ExplorerComponentTest
{
    private static readonly TopicSummary Events = new("events", "Active", 1024, 3);

    private static readonly TopicSummary Audit = new("audit", "Active", 2048, 1);

    [Fact]
    public void Topics_page_lists_topics_with_their_subscription_count()
    {
        Entities.GetTopicsAsync(Arg.Any<CancellationToken>()).Returns([Events]);

        IRenderedComponent<Topics> page = Render<Topics>();

        page.WaitForAssertion(() =>
            page.Find("a[href='topics/events']").Closest("tr")!.QuerySelectorAll("td")
                .Select(cell => cell.TextContent.Trim())
                .ShouldBe(["events", "Active", "3", "1024"]));
    }

    [Fact]
    public void Topics_page_does_not_read_or_count_queues()
    {
        Entities.GetTopicsAsync(Arg.Any<CancellationToken>()).Returns([Events]);

        IRenderedComponent<Topics> page = Render<Topics>();

        page.WaitForAssertion(() => page.Find("a[href='topics/events']"));
        page.FindComponents<FluentTabs>().ShouldBeEmpty();
        Entities.DidNotReceive().GetQueuesAsync(Arg.Any<CancellationToken>());
        Messages.DidNotReceive().CountAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Topic_name_filter_is_case_insensitive()
    {
        Entities.GetTopicsAsync(Arg.Any<CancellationToken>()).Returns([Events, Audit]);
        IRenderedComponent<Topics> page = Render<Topics>();
        page.WaitForAssertion(() => page.FindAll("a[href^='topics/']").Count.ShouldBe(2));

        IRenderedComponent<FluentTextInput> filter = page.FindComponent<FluentTextInput>();
        await page.InvokeAsync(() => filter.Instance.ValueChanged.InvokeAsync("AUD"));

        page.WaitForAssertion(() =>
            page.FindAll("a[href^='topics/']").Select(link => link.TextContent).ShouldBe(["audit"]));
    }

    [Fact]
    public void Topics_page_shows_an_emulator_error_in_a_message_bar()
    {
        Entities.GetTopicsAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Connection refused (localhost:5300)"));

        IRenderedComponent<Topics> page = Render<Topics>();

        page.WaitForAssertion(() =>
        {
            page.FindComponent<FluentMessageBar>().Find(".error-summary").TextContent
                .ShouldBe("The emulator did not answer at localhost:5300.");
            page.FindAll("a[href^='topics/']").ShouldBeEmpty();
        });
    }

    [Fact]
    public void Topics_page_has_only_a_visually_hidden_heading()
    {
        IRenderedComponent<Topics> page = Render<Topics>();

        page.Find("h1.visually-hidden").TextContent.ShouldBe("Topics");
        page.FindAll("h1:not(.visually-hidden), h2").ShouldBeEmpty();
    }

    [Fact]
    public void Topics_toolbar_ends_with_the_namespace_name()
    {
        IRenderedComponent<Topics> page = Render<Topics>();

        page.WaitForAssertion(() =>
            page.Find(".toolbar").LastElementChild!.TextContent.ShouldBe("Namespace sbemulatorns"));
    }

    [Fact]
    public async Task Topic_filter_goes_to_the_url_and_comes_back_from_it()
    {
        Entities.GetTopicsAsync(Arg.Any<CancellationToken>()).Returns([Events, Audit]);
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo("topics?filter=aud");
        IRenderedComponent<Topics> page = Render<Topics>();
        page.WaitForAssertion(() =>
            page.FindAll("a[href^='topics/']").Select(link => link.TextContent).ShouldBe(["audit"]));

        IRenderedComponent<FluentTextInput> filter = page.FindComponent<FluentTextInput>();
        await page.InvokeAsync(() => filter.Instance.ValueChanged.InvokeAsync("ev"));

        navigation.Uri.ShouldEndWith("/topics?filter=ev");
        navigation.History.First().Options.ReplaceHistoryEntry.ShouldBeTrue();
    }

    [Fact]
    public void Topics_page_shows_the_namespace_name()
    {
        IRenderedComponent<Topics> page = Render<Topics>();

        page.WaitForAssertion(() => page.Find(".namespace-name").TextContent.ShouldBe("Namespace sbemulatorns"));
    }

    [Fact]
    public async Task Refresh_is_an_icon_button_that_reads_the_topics_again()
    {
        Entities.GetTopicsAsync(Arg.Any<CancellationToken>()).Returns([Events]);
        IRenderedComponent<Topics> page = Render<Topics>();
        page.WaitForAssertion(() => RefreshButton.Find(page).Instance.Disabled.ShouldBeFalse());

        RefreshButton.ShouldBeAnIconButtonNamedRefresh(RefreshButton.Find(page));
        IRenderedComponent<FluentButton> refresh = RefreshButton.Find(page);
        await page.InvokeAsync(() => refresh.Instance.OnClick.InvokeAsync());

        await Entities.Received(2).GetTopicsAsync(Arg.Any<CancellationToken>());
    }
}
