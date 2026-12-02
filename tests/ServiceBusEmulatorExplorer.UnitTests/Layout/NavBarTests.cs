using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using ServiceBusEmulatorExplorer.Components.Layout;

namespace ServiceBusEmulatorExplorer.UnitTests.Layout;

public sealed class NavBarTests : ExplorerComponentTest
{
    [Fact]
    public void NavBar_links_logo_name_and_home_to_the_start_page()
    {
        IRenderedComponent<NavBar> bar = Render<NavBar>();

        bar.Find("a.app-title").GetAttribute("href").ShouldBe("");
        bar.Find("a.app-title img").ShouldNotBeNull();
        bar.Find("a.app-title").TextContent.Trim().ShouldBe("Service Bus Emulator Explorer");
        bar.Find("a.nav-home").GetAttribute("href").ShouldBe("");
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
    public void NavBar_holds_the_connection_badge()
    {
        IRenderedComponent<NavBar> bar = Render<NavBar>();

        bar.FindComponents<ConnectionBadge>().Count.ShouldBe(1);
    }
}
