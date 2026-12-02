using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.FluentUI.AspNetCore.Components;
using Icons = Microsoft.FluentUI.AspNetCore.Components.Icons;

namespace ServiceBusEmulatorExplorer.UnitTests.Pages;

/// <summary>
/// The Refresh icon button the list pages and the topic page share.
/// </summary>
internal static class RefreshButton
{
    public static IRenderedComponent<FluentButton> Find(IRenderedComponent<IComponent> page)
    {
        return page.FindComponents<FluentButton>().Single(button => button.Instance.Class == "refresh-button");
    }

    public static void ShouldBeAnIconButtonNamedRefresh(IRenderedComponent<FluentButton> button)
    {
        button.Instance.IconOnly.ShouldBeTrue();
        button.Instance.IconStart.ShouldBeOfType<Icons.Regular.Size20.ArrowClockwise>();
        button.Instance.Appearance.ShouldBe(ButtonAppearance.Subtle);
        button.Instance.Title.ShouldBe("Refresh");
        button.Find("fluent-button").GetAttribute("aria-label").ShouldBe("Refresh");
        button.Find("fluent-button").TextContent.Trim().ShouldBeEmpty();
    }
}
