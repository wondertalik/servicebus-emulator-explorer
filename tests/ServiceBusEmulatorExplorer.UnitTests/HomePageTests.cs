using Bunit;
using Microsoft.FluentUI.AspNetCore.Components;
using ServiceBusEmulatorExplorer.Components.Pages;

namespace ServiceBusEmulatorExplorer.UnitTests;

public sealed class HomePageTests : BunitContext
{
    public HomePageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddFluentUIComponents();
    }

    [Fact]
    public void Home_page_shows_the_namespace_heading()
    {
        IRenderedComponent<Home> page = Render<Home>();

        page.Find("h1").TextContent.ShouldBe("Namespace");
    }

    [Fact]
    public void Clicking_the_button_updates_the_click_count()
    {
        IRenderedComponent<Home> page = Render<Home>();

        page.Find("fluent-button").Click();

        page.Find("[role=status]").TextContent.ShouldBe("Clicks: 1");
    }
}
