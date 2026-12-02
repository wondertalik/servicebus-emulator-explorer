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

    [Fact]
    public void The_first_peek_takes_25_messages_also_with_an_old_stored_page_size()
    {
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] == "page-size").SetResult("100");
        _module.Setup<string?>("read", call => (string?) call.Arguments[0] != "page-size").SetResult(null);

        IRenderedComponent<MessageGrid> grid = RenderGrid();

        grid.WaitForAssertion(() =>
            Messages.Received(1).PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()));
        grid.FindComponent<FluentSelect<int, int>>().Instance.Value.ShouldBe(25);
    }

    [Fact]
    public async Task Changing_the_page_size_peeks_from_the_start_with_the_new_size()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 10, Arg.Any<CancellationToken>())
            .Returns([new MessageSummary(3, "message-3", Enqueued, 0, "Active", 12, "subject")]);
        IRenderedComponent<MessageGrid> grid = RenderGrid();
        grid.WaitForAssertion(() => EnqueuedCell(grid));
        await PeekNextAsync(grid);

        await ChoosePageSizeAsync(grid, 10);

        await Messages.Received(1).PeekAsync(Queue, SubQueueKind.Main, null, 10, Arg.Any<CancellationToken>());
        grid.WaitForAssertion(() =>
            grid.FindAll("button.link-button").Select(button => button.TextContent.Trim()).ShouldBe(["3"]));
        grid.FindComponent<FluentSelect<int, int>>().Instance.Value.ShouldBe(10);
    }

    [Fact]
    public async Task Changing_the_page_size_while_a_peek_runs_does_not_start_a_second_peek()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        TaskCompletionSource<IReadOnlyList<MessageSummary>> running = new();
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns(running.Task);
        IRenderedComponent<MessageGrid> grid = RenderGrid();
        grid.WaitForAssertion(() =>
            Messages.Received(1).PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()));

        await ChoosePageSizeAsync(grid, 50);

        await Messages.Received(1).PeekAsync(Arg.Any<EntityAddress>(), Arg.Any<SubQueueKind>(), Arg.Any<long?>(),
            Arg.Any<int>(), Arg.Any<CancellationToken>());
        running.SetResult([]);
    }

    private static Task ChoosePageSizeAsync(IRenderedComponent<MessageGrid> grid, int size)
    {
        IRenderedComponent<FluentSelect<int, int>> select = grid.FindComponent<FluentSelect<int, int>>();
        return grid.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(size));
    }

    private static Task PeekNextAsync(IRenderedComponent<MessageGrid> grid)
    {
        IRenderedComponent<FluentButton> next = grid.FindComponents<FluentButton>()
            .Single(button => button.Markup.Contains("Peek next"));
        return grid.InvokeAsync(() => next.Instance.OnClick.InvokeAsync());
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
