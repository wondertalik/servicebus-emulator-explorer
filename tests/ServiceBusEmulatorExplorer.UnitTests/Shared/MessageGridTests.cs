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
            grid.SequenceNumbers().ShouldBe(["3"]));
        grid.FindComponent<FluentSelect<int, int>>().Instance.Value.ShouldBe(10);
    }

    [Fact]
    public void Page_size_cannot_be_changed_while_a_peek_runs()
    {
        _module.Setup<string?>("read", _ => true).SetResult(null);
        TaskCompletionSource<IReadOnlyList<MessageSummary>> running = new();
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns(running.Task);
        IRenderedComponent<MessageGrid> grid = RenderGrid();

        grid.WaitForAssertion(() => grid.FindComponent<FluentSelect<int, int>>().Instance.Disabled.ShouldBe(true));
        running.SetResult([]);

        grid.WaitForAssertion(() => grid.FindComponent<FluentSelect<int, int>>().Instance.Disabled.ShouldBe(false));
    }

    [Fact]
    public async Task Row_click_opens_the_message_and_checks_only_that_row()
    {
        PeekReturns(Summary(7), Summary(8), Summary(9));
        (IRenderedComponent<MessageGrid> grid, List<long?> opened, List<long[]> checkedRows) = RenderSelectable();
        await grid.InvokeAsync(() => Checkbox(grid, 7).Change(true));
        await grid.InvokeAsync(() => Checkbox(grid, 8).Change(true));

        await grid.InvokeAsync(() => grid.Row(9).Click());

        opened[^1].ShouldBe(9);
        checkedRows[^1].ShouldBe([9]);
        grid.FindAll("input.select-message").Select(box => box.HasAttribute("checked")).ShouldBe([false, false, true]);
        grid.FindAll("span.sequence-number").ShouldAllBe(number => number.ParentElement!.LocalName != "button");
    }

    [Fact]
    public async Task Row_without_checkbox_opens_but_checks_nothing()
    {
        PeekReturns(Summary(7), Summary(8) with { State = "Scheduled" });
        (IRenderedComponent<MessageGrid> grid, List<long?> opened, List<long[]> checkedRows) =
            RenderSelectable(message => message.State == "Active");
        await grid.InvokeAsync(() => Checkbox(grid, 7).Change(true));

        await grid.InvokeAsync(() => grid.Row(8).Click());

        opened[^1].ShouldBe(8);
        checkedRows[^1].ShouldBeEmpty();
        grid.Row(8).QuerySelectorAll("input").ShouldBeEmpty();
    }

    [Fact]
    public async Task Checkbox_click_keeps_the_other_rows_checked()
    {
        PeekReturns(Summary(7), Summary(8));
        (IRenderedComponent<MessageGrid> grid, List<long?> opened, List<long[]> checkedRows) = RenderSelectable();
        await grid.InvokeAsync(() => Checkbox(grid, 7).Change(true));

        await grid.InvokeAsync(() => Checkbox(grid, 8).Change(true));

        // One checked row is the message to show; with two there is none.
        opened.ShouldBe([7, null]);
        checkedRows[^1].Order().ShouldBe([7, 8]);
        // The click and the key stop at the checkbox, so the row's own click never sees them.
        string[] attributes = Checkbox(grid, 8).Attributes.Select(attribute => attribute.Name).ToArray();
        attributes.ShouldContain("blazor:onclick:stoppropagation");
        attributes.ShouldContain("blazor:onkeydown:stoppropagation");
    }

    [Fact]
    public async Task Unchecking_down_to_one_row_opens_that_row_and_unchecking_the_last_opens_none()
    {
        PeekReturns(Summary(7), Summary(8));
        (IRenderedComponent<MessageGrid> grid, List<long?> opened, _) = RenderSelectable();
        await grid.InvokeAsync(() => Checkbox(grid, 7).Change(true));
        await grid.InvokeAsync(() => Checkbox(grid, 8).Change(true));

        await grid.InvokeAsync(() => Checkbox(grid, 7).Change(false));
        await grid.InvokeAsync(() => Checkbox(grid, 8).Change(false));

        opened.ShouldBe([7, null, 8, null]);
    }

    [Fact]
    public async Task Reload_after_an_action_unchecks_every_row_and_opens_none()
    {
        PeekReturns(Summary(7), Summary(8));
        (IRenderedComponent<MessageGrid> grid, List<long?> opened, List<long[]> checkedRows) = RenderSelectable();
        await grid.InvokeAsync(() => grid.Row(8).Click());

        await grid.InvokeAsync(() => grid.Instance.ReloadAsync());

        checkedRows[^1].ShouldBeEmpty();
        opened[^1].ShouldBeNull();
        grid.FindAll("tr.selected-row").ShouldBeEmpty();
    }

    [Fact]
    public async Task Select_all_checks_every_checkable_row_of_the_page()
    {
        PeekReturns(Summary(7), Summary(8) with { State = "Scheduled" }, Summary(9));
        (IRenderedComponent<MessageGrid> grid, List<long?> opened, List<long[]> checkedRows) =
            RenderSelectable(message => message.State == "Active");
        AngleSharp.Dom.IElement all = grid.Find("input.select-all-messages");
        all.GetAttribute("aria-label").ShouldBe("Select all messages");
        all.HasAttribute("checked").ShouldBeFalse();

        await grid.InvokeAsync(() => all.Change(true));

        checkedRows[^1].Order().ShouldBe([7, 9]);
        opened[^1].ShouldBeNull();
        grid.Find("input.select-all-messages").HasAttribute("checked").ShouldBeTrue();

        await grid.InvokeAsync(() => grid.Find("input.select-all-messages").Change(false));

        checkedRows[^1].ShouldBeEmpty();
        grid.Find("input.select-all-messages").HasAttribute("checked").ShouldBeFalse();
    }

    [Fact]
    public async Task Select_all_shows_as_checked_only_when_every_checkable_row_is()
    {
        PeekReturns(Summary(7), Summary(8));
        (IRenderedComponent<MessageGrid> grid, _, _) = RenderSelectable();

        await grid.InvokeAsync(() => Checkbox(grid, 7).Change(true));
        grid.Find("input.select-all-messages").HasAttribute("checked").ShouldBeFalse();

        await grid.InvokeAsync(() => Checkbox(grid, 8).Change(true));
        grid.Find("input.select-all-messages").HasAttribute("checked").ShouldBeTrue();
    }

    [Fact]
    public void A_key_on_the_select_all_checkbox_is_not_a_key_on_a_row()
    {
        PeekReturns(Summary(7), Summary(8));
        (IRenderedComponent<MessageGrid> grid, _, _) = RenderSelectable();
        grid.WaitForAssertion(() => grid.Find("input[aria-label='Select message 8']"));

        grid.Find("input.select-all-messages").Attributes.Select(attribute => attribute.Name)
            .ShouldContain("blazor:onkeydown:stoppropagation");
    }

    [Fact]
    public void Select_all_is_disabled_when_the_page_has_no_row_with_a_checkbox()
    {
        PeekReturns(Summary(7) with { State = "Scheduled" });
        (IRenderedComponent<MessageGrid> grid, _, _) = RenderSelectable(message => message.State == "Active");

        grid.Find("input.select-all-messages").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public async Task Select_all_leaves_rows_checked_on_an_earlier_page()
    {
        PeekReturns(Summary(7), Summary(8));
        Messages.PeekAsync(Queue, SubQueueKind.Main, 9, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([Summary(9), Summary(10)]);
        (IRenderedComponent<MessageGrid> grid, _, List<long[]> checkedRows) = RenderSelectable();
        await grid.InvokeAsync(() => Checkbox(grid, 7).Change(true));
        await PeekNextAsync(grid);
        grid.WaitForAssertion(() => grid.SequenceNumbers().ShouldBe(["9", "10"]));

        await grid.InvokeAsync(() => grid.Find("input.select-all-messages").Change(true));
        checkedRows[^1].Order().ShouldBe([7, 9, 10]);

        await grid.InvokeAsync(() => grid.Find("input.select-all-messages").Change(false));
        checkedRows[^1].ShouldBe([7]);
    }

    [Fact]
    public async Task Every_peek_reports_the_number_of_rows_shown()
    {
        PeekReturns(Summary(7), Summary(8));
        List<int> rows = [];
        IRenderedComponent<MessageGrid> grid = Render<MessageGrid>(parameters => parameters
            .Add(component => component.Entity, Queue)
            .Add(component => component.SubQueue, SubQueueKind.Main)
            .Add(component => component.Selection, new MessageSelection())
            .Add(component => component.OnRowsChanged, count => rows.Add(count)));
        grid.WaitForAssertion(() => rows.ShouldBe([2]));

        PeekReturns();
        await grid.InvokeAsync(() => grid.FindComponents<FluentButton>()
            .First(button => button.Markup.Contains("Peek from start")).Instance.OnClick.InvokeAsync());

        grid.WaitForAssertion(() => rows.ShouldBe([2, 0]));
    }

    // The stylesheet finds the line of an empty list and the checkbox column by this markup of the grid.
    [Fact]
    public void An_empty_list_is_one_cell_in_a_row_marked_as_empty_content()
    {
        PeekReturns();
        IRenderedComponent<MessageGrid> grid = RenderGrid();

        grid.WaitForAssertion(() =>
            grid.Find("tr[row-state='empty-content'] > td").TextContent.Trim().ShouldBe("No messages."));
    }

    [Fact]
    public void The_checkboxes_are_direct_children_of_their_header_cell_and_row_cells()
    {
        PeekReturns(Summary(7));
        (IRenderedComponent<MessageGrid> grid, _, _) = RenderSelectable();

        grid.FindAll(".grid-scroll .fluent-data-grid th > input.select-all-messages").Count.ShouldBe(1);
        grid.FindAll(".grid-scroll .fluent-data-grid tr.message-row > td > input.select-message").Count.ShouldBe(1);
    }

    [Fact]
    public async Task Read_only_grid_has_no_checkboxes_and_rows_open()
    {
        PeekReturns(Summary(7), Summary(8));
        List<long?> opened = [];
        MessageSelection selection = new();
        IRenderedComponent<MessageGrid> grid = Render<MessageGrid>(parameters => parameters
            .Add(component => component.Entity, Queue)
            .Add(component => component.SubQueue, SubQueueKind.Main)
            .Add(component => component.Selection, selection)
            .Add(component => component.OnSelectionChanged, () => opened.Add(selection.Open)));
        grid.WaitForAssertion(() => grid.SequenceNumbers().ShouldBe(["7", "8"]));

        await grid.InvokeAsync(() => grid.Row(8).Click());

        opened.ShouldBe([8]);
        grid.FindAll("input[type=checkbox]").ShouldBeEmpty();
    }

    [Fact]
    public void Checked_rows_and_the_row_of_the_message_shown_stand_out()
    {
        PeekReturns(Summary(7), Summary(8), Summary(9));
        (IRenderedComponent<MessageGrid> grid, _, _) = RenderSelectable(selected: 9);

        grid.InvokeAsync(() => Checkbox(grid, 7).Change(true));

        grid.WaitForAssertion(() =>
        {
            grid.Row(7).ClassList.ShouldContain("selected-row");
            grid.Row(8).ClassList.ShouldNotContain("selected-row");
            grid.Row(9).ClassList.ShouldContain("selected-row");
        });
    }

    private void PeekReturns(params MessageSummary[] messages)
    {
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(messages);
    }

    private (IRenderedComponent<MessageGrid> Grid, List<long?> Opened, List<long[]> Checked) RenderSelectable(
        Func<MessageSummary, bool>? canCheck = null, long? selected = null)
    {
        List<long?> opened = [];
        List<long[]> checkedRows = [];
        MessageSelection selection = new();
        IRenderedComponent<MessageGrid> grid = Render<MessageGrid>(parameters => parameters
            .Add(component => component.Entity, Queue)
            .Add(component => component.SubQueue, SubQueueKind.Main)
            .Add(component => component.Selectable, true)
            .Add(component => component.CanCheck, canCheck)
            .Add(component => component.Selected, selected)
            .Add(component => component.Selection, selection)
            .Add(component => component.OnSelectionChanged, () =>
            {
                checkedRows.Add([.. selection.Checked]);
                opened.Add(selection.Open);
            }));
        grid.WaitForAssertion(() => grid.FindAll("tr.message-row").ShouldNotBeEmpty());
        return (grid, opened, checkedRows);
    }

    private static AngleSharp.Dom.IElement Checkbox(IRenderedComponent<MessageGrid> grid, long sequenceNumber)
    {
        return grid.Find($"input[aria-label='Select message {sequenceNumber}']");
    }

    private static MessageSummary Summary(long sequenceNumber)
    {
        return new MessageSummary(sequenceNumber, $"message-{sequenceNumber}", Enqueued, 0, "Active", 12, "subject");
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
            .Add(grid => grid.Selection, new MessageSelection())
            .Add(grid => grid.SubQueue, SubQueueKind.Main));
    }

    private static AngleSharp.Dom.IElement EnqueuedCell(IRenderedComponent<MessageGrid> grid)
    {
        return grid.Find("td span[title]");
    }
}
