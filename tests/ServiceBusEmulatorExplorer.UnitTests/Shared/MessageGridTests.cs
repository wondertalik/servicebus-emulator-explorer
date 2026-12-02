using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Shared;

public sealed class MessageGridTests : ExplorerComponentTest
{
    private static readonly EntityAddress Queue = EntityAddress.ForQueue("orders");

    private static readonly DateTimeOffset Enqueued = new(2026, 12, 1, 10, 0, 0, 250, TimeSpan.Zero);

    private readonly BunitJSModuleInterop _module;

    public MessageGridTests()
    {
        _module = JSInterop.SetupModule(BrowserScript.ModulePath);
        _module.Setup<bool>("write", _ => true).SetResult(true);
        _module.Setup<BrowserTimeZone?>("timeZone").SetResult(new BrowserTimeZone("Asia/Tokyo", 540));
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([new MessageSummary(7, "message-7", Enqueued, 0, "Active", 12, "subject")]);
    }

    [Fact]
    public void Enqueued_time_is_shown_in_the_browser_zone_with_utc_as_hover_text()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);

        IRenderedComponent<MessageGrid> grid = RenderGrid();

        grid.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement time = EnqueuedCell(grid);
            time.TextContent.ShouldBe("2026-12-01 19:00:00");
            time.GetAttribute("title").ShouldBe("2026-12-01 10:00:00.250 UTC");
        });
    }

    [Fact]
    public async Task The_time_setting_switches_what_is_shown_without_a_reload()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<MessageGrid> grid = RenderGrid();
        grid.WaitForAssertion(() => EnqueuedCell(grid).TextContent.ShouldBe("2026-12-01 19:00:00"));

        await grid.InvokeAsync(() => Services.GetRequiredService<UiSettings>().SetTimeAsync(TimeDisplay.Utc));

        grid.WaitForAssertion(() =>
        {
            EnqueuedCell(grid).TextContent.ShouldBe("2026-12-01 10:00:00 UTC");
            EnqueuedCell(grid).GetAttribute("title").ShouldBe("2026-12-01 19:00:00.250 local");
        });
        await Messages.Received(1).PeekAsync(Queue, SubQueueKind.Main, null, Arg.Any<int>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null, 25)]
    [InlineData("10", 10)]
    [InlineData("50", 50)]
    [InlineData("100", 100)]
    [InlineData("30", 25)]
    [InlineData("many", 25)]
    public void The_first_peek_uses_the_default_page_size_setting(string? stored, int pageSize)
    {
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] == "page-size").SetResult(stored);
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] != "page-size").SetResult(null);

        IRenderedComponent<MessageGrid> grid = RenderGrid();

        grid.WaitForAssertion(() =>
            Messages.Received(1).PeekAsync(Queue, SubQueueKind.Main, null, pageSize, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public async Task Changing_the_setting_does_not_reload_a_grid_already_shown()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<MessageGrid> grid = RenderGrid();
        grid.WaitForAssertion(() => EnqueuedCell(grid));

        await grid.InvokeAsync(() => Services.GetRequiredService<UiSettings>().SetDefaultPageSizeAsync(100));

        await Messages.Received(1).PeekAsync(Arg.Any<EntityAddress>(), Arg.Any<SubQueueKind>(), Arg.Any<long?>(),
            Arg.Any<int>(), Arg.Any<CancellationToken>());
        grid.FindComponent<FluentSelect<int, int>>().Instance.Value.ShouldBe(25);
    }

    [Fact]
    public async Task Changing_the_page_size_on_the_page_does_not_change_the_setting()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        IRenderedComponent<MessageGrid> grid = RenderGrid();
        grid.WaitForAssertion(() => EnqueuedCell(grid));

        IRenderedComponent<FluentSelect<int, int>> select = grid.FindComponent<FluentSelect<int, int>>();
        await grid.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(100));

        Services.GetRequiredService<UiSettings>().DefaultPageSize.ShouldBe(25);
        _module.VerifyNotInvoke("write");
    }

    private IRenderedComponent<MessageGrid> RenderGrid()
    {
        return Render<MessageGrid>(parameters => parameters
            .Add(grid => grid.Entity, Queue)
            .Add(grid => grid.SubQueue, SubQueueKind.Main));
    }

    private static AngleSharp.Dom.IElement EnqueuedCell(IRenderedComponent<MessageGrid> grid)
    {
        return grid.Find("td span[title]");
    }
}
