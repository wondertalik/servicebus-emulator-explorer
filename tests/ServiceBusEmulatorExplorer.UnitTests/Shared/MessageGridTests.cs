using Bunit;
using Microsoft.Extensions.DependencyInjection;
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
        _module = JSInterop.SetupModule(UiSettings.ModulePath);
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
