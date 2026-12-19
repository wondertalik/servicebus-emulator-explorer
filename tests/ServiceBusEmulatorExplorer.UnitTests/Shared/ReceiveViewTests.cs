using Bunit;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;
using static ServiceBusEmulatorExplorer.UnitTests.ReceivedMessages;

namespace ServiceBusEmulatorExplorer.UnitTests.Shared;

public sealed class ReceiveViewTests : ExplorerComponentTest
{
    private static readonly EntityAddress Orders = EntityAddress.ForQueue("orders");

    private IReadOnlyList<ReceivedMessage> _rows = [];

    private int _changed;

    [Fact]
    public async Task The_receive_options_open_in_a_side_panel_that_closes_without_receiving()
    {
        IRenderedComponent<ReceiveView> view = RenderView();
        await ClickAsync(view, "Receive messages");
        IRenderedComponent<ReceivePanel> panel = view.FindComponent<ReceivePanel>();

        string? label = panel.Find("aside.side-panel").GetAttribute("aria-labelledby");
        string title = panel.Find("aside.side-panel h2").TextContent;
        string? titleId = panel.Find("aside.side-panel h2").GetAttribute("id");
        int backdrops = panel.FindAll(".dialog-backdrop").Count;
        await ClickAsync(panel, "Close");

        title.ShouldBe("Receive messages");
        label.ShouldNotBeNull().ShouldBe(titleId);
        backdrops.ShouldBe(0);
        view.FindComponents<ReceivePanel>().ShouldBeEmpty();
        await Messages.DidNotReceiveWithAnyArgs().ReceiveAsync(null!, default, null!, CancellationToken.None);
    }

    [Fact]
    public async Task Opening_the_receive_panel_moves_focus_to_the_panel_itself_not_to_a_field()
    {
        IRenderedComponent<ReceiveView> view = RenderView();

        await ClickAsync(view, "Receive messages");

        // A field focused from code shows its focus ring at once; the panel is reached by Escape and Tab alike.
        IRenderedComponent<ReceivePanel> panel = view.FindComponent<ReceivePanel>();
        JSInterop.VerifyFocusAsyncInvoke().Arguments[0].ShouldBeElementReferenceTo(panel.Find("aside.side-panel"));
        panel.Find("aside.side-panel").GetAttribute("tabindex").ShouldBe("-1");
    }

    [Fact]
    public async Task The_cross_of_the_side_panel_closes_it()
    {
        IRenderedComponent<ReceiveView> view = RenderView();
        await ClickAsync(view, "Receive messages");

        await view.InvokeAsync(() => view.Find("button.side-panel-close").Click());

        view.FindComponents<ReceivePanel>().ShouldBeEmpty();
    }

    [Fact]
    public async Task Panel_starts_with_one_message_and_ten_seconds_and_says_what_a_lock_means()
    {
        IRenderedComponent<ReceiveView> view = RenderView();

        await ClickAsync(view, "Receive messages");

        IRenderedComponent<ReceivePanel> panel = view.FindComponent<ReceivePanel>();
        panel.Find("input.receive-count").GetAttribute("value").ShouldBe("1");
        panel.Find("input.receive-wait").GetAttribute("value").ShouldBe("10");
        string text = string.Join(' ', panel.Find(".side-panel-body").TextContent
            .Split((char[]?) null, StringSplitOptions.RemoveEmptyEntries));
        text.ShouldContain("next messages of orders");
        text.ShouldContain("locked for 1 minute, the entity's lock duration");
        text.ShouldContain("no other consumer receives them");
        text.ShouldContain("received 3 times without being completed is dead-lettered");
        await Messages.DidNotReceive().ReceiveAsync(Arg.Any<EntityAddress>(), Arg.Any<SubQueueKind>(),
            Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("0", "10", "between 1 and 100")]
    [InlineData("101", "10", "between 1 and 100")]
    [InlineData("", "10", "whole number")]
    [InlineData("1", "61", "between 1 and 60 seconds")]
    [InlineData("1", "1.5", "whole number of seconds")]
    public async Task Panel_shows_an_invalid_value_as_it_is_typed_and_cannot_be_confirmed(string count, string wait,
        string expected)
    {
        IRenderedComponent<ReceiveView> view = RenderView();
        await ClickAsync(view, "Receive messages");
        IRenderedComponent<ReceivePanel> panel = view.FindComponent<ReceivePanel>();

        await view.InvokeAsync(() => panel.Find("input.receive-count").Input(count));
        await view.InvokeAsync(() => panel.Find("input.receive-wait").Input(wait));

        panel.Find(".field-error").TextContent.ShouldContain(expected);
        Buttons(panel, "Receive").ShouldHaveSingleItem().Instance.Disabled.ShouldBe(true);
    }

    [Fact]
    public async Task Receive_asks_the_service_with_the_typed_values_and_shows_the_locked_messages()
    {
        IReceivedBatch batch = Batch(() => _rows);
        Messages.ReceiveAsync(Orders, SubQueueKind.Main, Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _rows = [Received(7), Received(8)];
                return batch;
            });
        IRenderedComponent<ReceiveView> view = RenderView();

        await ReceiveAsync(view, "2", "5");

        await Messages.Received(1).ReceiveAsync(Orders, SubQueueKind.Main,
            new ReceiveOptions { Mode = ReceiveKind.PeekLock, MaxMessages = 2, MaxWait = TimeSpan.FromSeconds(5) },
            Arg.Any<CancellationToken>());
        view.FindComponents<ReceivePanel>().ShouldBeEmpty();
        view.Find(".receive-result").TextContent.ShouldContain("Received 2 messages.");
        view.FindAll(".received-status").Select(status => status.TextContent).ShouldBe(["Locked", "Locked"]);
        view.FindAll(".locked-until").Count.ShouldBe(2);
        view.FindAll("input.select-received").Count.ShouldBe(2);
        _changed.ShouldBe(1);
    }

    [Fact]
    public async Task An_empty_receive_says_so_and_is_not_an_error()
    {
        IReceivedBatch batch = Batch(() => []);
        Messages.ReceiveAsync(Orders, SubQueueKind.Main, Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>())
            .Returns(batch);
        IRenderedComponent<ReceiveView> view = RenderView();

        await ReceiveAsync(view);

        view.Find(".receive-result").TextContent.ShouldContain("No messages received within 10 s.");
        view.FindComponents<ErrorBar>().ShouldBeEmpty();
    }

    [Fact]
    public async Task Receiving_again_goes_through_the_handle_and_remembers_the_values()
    {
        IReceivedBatch batch = Batch(() => _rows);
        Messages.ReceiveAsync(Orders, SubQueueKind.Main, Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _rows = [Received(7)];
                return batch;
            });
        batch.ReceiveMoreAsync(Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _rows = [Received(7), Received(8)];
            return 1;
        });
        IRenderedComponent<ReceiveView> view = RenderView();
        await ReceiveAsync(view, "3", "20");

        await ClickAsync(view, "Receive messages");
        IRenderedComponent<ReceivePanel> panel = view.FindComponent<ReceivePanel>();
        string count = panel.Find("input.receive-count").GetAttribute("value")!;
        await ClickAsync(panel, "Receive");

        count.ShouldBe("3");
        await batch.Received(1).ReceiveMoreAsync(
            new ReceiveOptions { Mode = ReceiveKind.PeekLock, MaxMessages = 3, MaxWait = TimeSpan.FromSeconds(20) },
            Arg.Any<CancellationToken>());
        await Messages.Received(1).ReceiveAsync(Arg.Any<EntityAddress>(), Arg.Any<SubQueueKind>(),
            Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>());
        view.Find(".receive-result").TextContent.ShouldContain("Received 1 message.");
        view.FindAll(".received-status").Count.ShouldBe(2);
    }

    [Fact]
    public async Task Complete_settles_the_checked_messages_and_lets_the_page_count_again()
    {
        IReceivedBatch batch = await ViewWithAsync(Received(7), Received(8), Received(9));
        batch.CompleteAsync(Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _rows = [Received(7, ReceivedStatus.Completed), Received(8, ReceivedStatus.Completed), Received(9)];
            return [new SettleOutcome(7, ReceivedStatus.Completed), new SettleOutcome(8, ReceivedStatus.Completed)];
        });
        await CheckAsync(7, 8);
        _changed = 0;

        await ClickAsync(View, "Complete (2)");

        await batch.Received(1).CompleteAsync(
            Arg.Is<IReadOnlyCollection<long>>(selected => selected.SequenceEqual(new long[] { 7, 8 })),
            Arg.Any<CancellationToken>());
        View.Find(".receive-result").TextContent.ShouldContain("Completed 2 messages.");
        View.FindAll(".received-status").Select(status => status.TextContent)
            .ShouldBe(["Completed", "Completed", "Locked"]);
        View.FindAll("input.select-received").ShouldHaveSingleItem();
        Buttons(View, "Complete (0)").ShouldHaveSingleItem().Instance.Disabled.ShouldBe(true);
        _changed.ShouldBe(1);
    }

    [Fact]
    public async Task Abandon_reports_a_message_whose_lock_was_lost_with_its_text()
    {
        IReceivedBatch batch = await ViewWithAsync(Received(7), Received(8));
        batch.AbandonAsync(Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _rows =
            [
                Received(7, ReceivedStatus.Abandoned), Received(8, ReceivedStatus.LockExpired, "Its lock expired.")
            ];
            return
            [
                new SettleOutcome(7, ReceivedStatus.Abandoned),
                new SettleOutcome(8, ReceivedStatus.LockExpired, "Its lock expired.")
            ];
        });
        await CheckAsync(7, 8);

        await ClickAsync(View, "Abandon (2)");

        View.Find(".receive-result").TextContent.ShouldContain("Abandoned 1 of 2 messages.");
        View.FindAll(".receive-outcomes li").ShouldHaveSingleItem().TextContent.Trim()
            .ShouldBe("Message 8: Its lock expired.");
        View.FindAll(".received-status").Select(status => status.TextContent)
            .ShouldBe(["Abandoned", "Lock expired"]);
        View.FindAll("input.select-received").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refusal_by_the_service_is_shown_with_its_text()
    {
        Messages.ReceiveAsync(Orders, SubQueueKind.Main, Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new WriteRefusedException(WriteRefusal.SessionEntity, "orders requires sessions."));
        IRenderedComponent<ReceiveView> view = RenderView();

        await ReceiveAsync(view);

        view.Find(".receive-result").TextContent.ShouldContain("orders requires sessions.");
        view.FindAll(".received-status").ShouldBeEmpty();
    }

    [Fact]
    public async Task An_error_from_the_emulator_is_shown_and_the_view_stays_usable()
    {
        Messages.ReceiveAsync(Orders, SubQueueKind.Main, Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("link closed"));
        IRenderedComponent<ReceiveView> view = RenderView();

        await ReceiveAsync(view);

        view.FindComponent<ErrorBar>().Markup.ShouldContain("link closed");
        Buttons(view, "Receive messages").ShouldHaveSingleItem().Instance.Disabled.ShouldBe(false);
    }

    [Fact]
    public async Task A_row_opens_the_received_message()
    {
        await ViewWithAsync(Received(7), Received(8));

        await View.InvokeAsync(() => View.Row(8).Click());

        _listState.ShouldNotBeNull().Open.ShouldNotBeNull().SequenceNumber.ShouldBe(8);
        _listState.RowCount.ShouldBe(2);
    }

    [Fact]
    public async Task An_abandoned_message_that_was_open_does_not_open_by_itself_when_it_is_received_again()
    {
        IReceivedBatch batch = await ViewWithAsync(Received(7, ReceivedStatus.Abandoned), Received(9));
        IReadOnlyList<ReceivedMessage>[] next = [[Received(9)], [Received(9), Received(7)]];
        int receives = 0;
        batch.ReceiveMoreAsync(Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _rows = next[receives++];
            return 1;
        });
        await View.InvokeAsync(() => View.Row(7).Click());
        long? openAtFirst = _listState.ShouldNotBeNull().Open?.SequenceNumber;

        await ReceiveAsync(View);
        await ReceiveAsync(View);

        openAtFirst.ShouldBe(7);
        _listState.RowCount.ShouldBe(2);
        _listState.Open.ShouldBeNull();
        _listState.CheckedCount.ShouldBe(0);
    }

    [Fact]
    public async Task Row_click_opens_the_message_and_checks_only_that_row()
    {
        await ViewWithAsync(Received(7), Received(8), Received(9));
        await CheckAsync(7, 8);

        await View.InvokeAsync(() => View.Row(9).Click());

        _listState.ShouldNotBeNull().Open.ShouldNotBeNull().SequenceNumber.ShouldBe(9);
        _listState.CheckedCount.ShouldBe(1);
        View.FindAll("input.select-received").Select(box => box.HasAttribute("checked"))
            .ShouldBe([false, false, true]);
        View.Row(9).ClassList.ShouldContain("selected-row");
        View.Row(7).ClassList.ShouldNotContain("selected-row");
    }

    [Fact]
    public async Task Checkbox_click_keeps_the_other_rows_checked_and_two_checked_rows_show_no_message()
    {
        await ViewWithAsync(Received(7), Received(8));

        await CheckAsync(7);
        _listState.ShouldNotBeNull().Open.ShouldNotBeNull().SequenceNumber.ShouldBe(7);
        await CheckAsync(8);

        _listState.Open.ShouldBeNull();
        _listState.CheckedCount.ShouldBe(2);
        Buttons(View, "Complete (2)").ShouldHaveSingleItem();
        string[] attributes = View.Find("input[aria-label='Select message 8']").Attributes
            .Select(attribute => attribute.Name).ToArray();
        attributes.ShouldContain("blazor:onclick:stoppropagation");
        attributes.ShouldContain("blazor:onkeydown:stoppropagation");
    }

    [Fact]
    public async Task Unchecking_down_to_one_row_shows_that_message_and_unchecking_the_last_shows_none()
    {
        await ViewWithAsync(Received(7), Received(8));
        await CheckAsync(7, 8);

        await View.InvokeAsync(() => View.Find("input[aria-label='Select message 7']").Change(false));
        _listState.ShouldNotBeNull().Open.ShouldNotBeNull().SequenceNumber.ShouldBe(8);

        await View.InvokeAsync(() => View.Find("input[aria-label='Select message 8']").Change(false));
        _listState.Open.ShouldBeNull();
        _listState.CheckedCount.ShouldBe(0);
    }

    [Fact]
    public async Task Select_all_checks_every_locked_row()
    {
        await ViewWithAsync(Received(7), Received(8));
        AngleSharp.Dom.IElement all = View.Find("input.select-all-messages");
        all.GetAttribute("aria-label").ShouldBe("Select all messages");

        await View.InvokeAsync(() => all.Change(true));

        _listState.ShouldNotBeNull().CheckedCount.ShouldBe(2);
        _listState.Open.ShouldBeNull();
        View.Find("input.select-all-messages").HasAttribute("checked").ShouldBeTrue();

        await View.InvokeAsync(() => View.Find("input.select-all-messages").Change(false));

        _listState.CheckedCount.ShouldBe(0);
    }

    [Fact]
    public void Select_all_is_disabled_without_a_locked_row()
    {
        RenderView();

        View.Find("input.select-all-messages").HasAttribute("disabled").ShouldBeTrue();
        // A key on it is not a key on a row.
        View.Find("input.select-all-messages").Attributes.Select(attribute => attribute.Name)
            .ShouldContain("blazor:onkeydown:stoppropagation");
    }

    [Fact]
    public async Task Disposing_the_view_disposes_the_handle_once()
    {
        IReceivedBatch batch = await ViewWithAsync(Received(7));

        await DisposeComponentsAsync();

        await batch.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task A_handle_that_arrives_after_the_view_was_disposed_is_disposed_at_once()
    {
        TaskCompletionSource<IReceivedBatch> arriving = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Messages.ReceiveAsync(Orders, SubQueueKind.Main, Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>())
            .Returns(arriving.Task);
        IReceivedBatch batch = Batch(() => [Received(7)]);
        IRenderedComponent<ReceiveView> view = RenderView();
        await ClickAsync(view, "Receive messages");
        Task receiving = view.InvokeAsync(() =>
            Buttons(view.FindComponent<ReceivePanel>(), "Receive").Single().Instance.OnClick.InvokeAsync());

        await DisposeComponentsAsync();
        arriving.SetResult(batch);
        await receiving;

        await batch.Received(1).DisposeAsync();
        _changed.ShouldBe(0);
    }

    [Fact]
    public async Task DeadLetter_asks_for_a_reason_without_the_front_of_queue_rule_and_names_the_forwarding_target()
    {
        IReceivedBatch batch = await ViewWithAsync(Received(7), Received(8));
        batch.DeadLetterAsync(Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<string>(), Arg.Any<string?>(),
            Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _rows = [Received(7), Received(8, ReceivedStatus.DeadLettered)];
            return new HeldDeadLetterResult([new SettleOutcome(8, ReceivedStatus.DeadLettered)], "orders-failed");
        });
        await CheckAsync(8);

        await ClickAsync(View, "Dead-letter (1)");
        IRenderedComponent<ConfirmDialog> dialog = View.FindComponent<ConfirmDialog>();
        string text = dialog.Find(".dialog-body").TextContent;
        string title = dialog.Instance.Title;
        string reason = dialog.Find("input.dead-letter-reason").GetAttribute("value")!;
        await View.InvokeAsync(() => dialog.Find("input.dead-letter-reason").Input("ValidationFailed"));
        await View.InvokeAsync(() => dialog.Find("textarea.dead-letter-description").Input("price is missing"));
        await ClickAsync(dialog, "Dead-letter");

        title.ShouldBe("Dead-letter 1 message?");
        reason.ShouldBe(WriteGuard.DefaultDeadLetterReason);
        text.ShouldNotContain("front of the queue");
        text.ShouldContain("orders-failed");
        await batch.Received(1).DeadLetterAsync(
            Arg.Is<IReadOnlyCollection<long>>(selected => selected.SequenceEqual(new long[] { 8 })),
            "ValidationFailed", "price is missing", Arg.Any<CancellationToken>());
        View.FindComponents<ConfirmDialog>().ShouldBeEmpty();
        string result = View.Find(".receive-result").TextContent;
        result.ShouldContain("Dead-lettered 1 message.");
        result.ShouldContain("forwards its dead-lettered messages to orders-failed");
        View.FindAll(".received-status").Select(status => status.TextContent).ShouldBe(["Locked", "Dead-lettered"]);
    }

    [Fact]
    public async Task DeadLetter_sends_no_description_when_the_field_is_empty_and_cannot_be_confirmed_without_a_reason()
    {
        IReceivedBatch batch = await ViewWithAsync(Received(7));
        batch.DeadLetterAsync(Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<string>(), Arg.Any<string?>(),
                Arg.Any<CancellationToken>())
            .Returns(new HeldDeadLetterResult([new SettleOutcome(7, ReceivedStatus.DeadLettered)], null));
        await CheckAsync(7);
        await ClickAsync(View, "Dead-letter (1)");
        IRenderedComponent<ConfirmDialog> dialog = View.FindComponent<ConfirmDialog>();

        await View.InvokeAsync(() => dialog.Find("input.dead-letter-reason").Input("  "));
        string error = dialog.Find(".field-error").TextContent;
        bool? disabled = Buttons(dialog, "Dead-letter").ShouldHaveSingleItem().Instance.Disabled;
        await View.InvokeAsync(() => dialog.Find("input.dead-letter-reason").Input("TestReason"));
        await ClickAsync(dialog, "Dead-letter");

        error.ShouldContain("reason is required");
        disabled.ShouldBe(true);
        await batch.Received(1).DeadLetterAsync(Arg.Any<IReadOnlyCollection<long>>(), "TestReason", null,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void DeadLetter_is_not_offered_for_messages_received_from_the_dead_letter_queue()
    {
        UseRenderer();

        IRenderedComponent<ReceiveView> view = Render<ReceiveView>(parameters => parameters
            .Add(component => component.Entity, Orders)
            .Add(component => component.SubQueue, SubQueueKind.DeadLetter));

        Buttons(view, "Complete (0)").ShouldHaveSingleItem();
        Buttons(view, "Dead-letter (0)").ShouldBeEmpty();
    }

    [Fact]
    public async Task Receive_and_delete_warns_names_its_button_and_shows_the_messages_as_removed()
    {
        IReceivedBatch batch = Batch(() => _rows);
        Messages.ReceiveAsync(Orders, SubQueueKind.Main, Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _rows = [Received(7, ReceivedStatus.Removed), Received(8, ReceivedStatus.Removed)];
                return batch;
            });
        IRenderedComponent<ReceiveView> view = RenderView();
        await ClickAsync(view, "Receive messages");
        IRenderedComponent<ReceivePanel> panel = view.FindComponent<ReceivePanel>();
        bool lockedByDefault = panel.Find("input[value='PeekLock']").HasAttribute("checked");

        await view.InvokeAsync(() => panel.Find("input[value='ReceiveAndDelete']").Change("ReceiveAndDelete"));
        string text = panel.Find(".side-panel-body").TextContent;
        await view.InvokeAsync(() => panel.Find("input.receive-count").Input("2"));
        await ClickAsync(panel, "Receive and delete");

        lockedByDefault.ShouldBeTrue();
        text.ShouldContain("removed from");
        text.ShouldContain("cannot be undone");
        text.ShouldNotContain("locked for");
        await Messages.Received(1).ReceiveAsync(Orders, SubQueueKind.Main,
            new ReceiveOptions
            {
                Mode = ReceiveKind.ReceiveAndDelete, MaxMessages = 2, MaxWait = TimeSpan.FromSeconds(10)
            },
            Arg.Any<CancellationToken>());
        view.Find(".receive-result").TextContent.ShouldContain("Received and removed 2 messages.");
        view.FindAll(".received-status").Select(status => status.TextContent).ShouldBe(["Removed", "Removed"]);
        view.FindAll("input.select-received").ShouldBeEmpty();
        view.FindAll(".locked-until").ShouldBeEmpty();
        // A row without a checkbox still opens, and checks nothing.
        await view.InvokeAsync(() => view.Row(7).Click());
        _listState.ShouldNotBeNull().Open.ShouldNotBeNull().SequenceNumber.ShouldBe(7);
        _listState.CheckedCount.ShouldBe(0);
    }

    [Fact]
    public async Task The_panel_opens_in_peek_lock_again_after_a_receive_and_delete()
    {
        IReceivedBatch batch = Batch(() => []);
        Messages.ReceiveAsync(Orders, SubQueueKind.Main, Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>())
            .Returns(batch);
        IRenderedComponent<ReceiveView> view = RenderView();
        await ClickAsync(view, "Receive messages");
        IRenderedComponent<ReceivePanel> panel = view.FindComponent<ReceivePanel>();
        await view.InvokeAsync(() => panel.Find("input[value='ReceiveAndDelete']").Change("ReceiveAndDelete"));
        await ClickAsync(panel, "Receive and delete");

        await ClickAsync(view, "Receive messages");

        view.FindComponent<ReceivePanel>().Find("input[value='PeekLock']").HasAttribute("checked").ShouldBeTrue();
    }

    [Fact]
    public async Task The_number_of_messages_is_capped_by_the_locked_messages_already_held()
    {
        await ViewWithAsync(Received(7), Received(8), Received(9, ReceivedStatus.Completed));

        await ClickAsync(View, "Receive messages");
        IRenderedComponent<ReceivePanel> panel = View.FindComponent<ReceivePanel>();
        await View.InvokeAsync(() => panel.Find("input.receive-count").Input("99"));

        panel.Find("input.receive-count").GetAttribute("max").ShouldBe("98");
        panel.Find(".field-error").TextContent.ShouldContain("at most 98");
        await View.InvokeAsync(() => panel.Find("input[value='ReceiveAndDelete']").Change("ReceiveAndDelete"));
        panel.FindAll(".field-error").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_lock_that_runs_out_turns_its_row_to_lock_expired_and_takes_its_check_mark()
    {
        await ViewWithLocksAsync();
        await CheckAsync(7, 8);
        Buttons(View, "Complete (2)").ShouldHaveSingleItem();

        Time.Advance(TimeSpan.FromSeconds(61));

        View.WaitForAssertion(() =>
            View.FindAll(".received-status").Select(status => status.TextContent)
                .ShouldBe(["Lock expired", "Locked"]));
        View.FindAll("input.select-received").ShouldHaveSingleItem();
        Buttons(View, "Complete (1)").ShouldHaveSingleItem();
        Time.Timers.ShouldBe(1);
    }

    [Fact]
    public async Task Nothing_is_rendered_for_a_lock_that_runs_out_after_the_view_was_disposed()
    {
        int asked = 0;
        IReceivedBatch batch = Batch(() =>
        {
            asked++;
            return [Received(7)];
        });
        Messages.ReceiveAsync(Orders, SubQueueKind.Main, Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>())
            .Returns(batch);
        await ReceiveAsync(RenderView());
        int renders = View.RenderCount;
        int timers = Time.Timers;

        await DisposeComponentsAsync();
        int askedAtDispose = asked;
        Time.Advance(TimeSpan.FromMinutes(2));

        timers.ShouldBe(1);
        Time.Timers.ShouldBe(0);
        asked.ShouldBe(askedAtDispose);
        View.RenderCount.ShouldBe(renders);
    }

    [Fact]
    public async Task A_lock_that_already_ran_out_but_still_shows_as_locked_is_not_waited_for()
    {
        await ViewWithAsync(Received(7) with { LockedUntil = Time.GetUtcNow().AddSeconds(-5) });

        Time.Timers.ShouldBe(0);
    }

    [Fact]
    public async Task The_dead_letter_dialog_closes_when_the_locks_of_all_ticked_messages_ran_out()
    {
        IReceivedBatch batch = await ViewWithLocksAsync();
        await CheckAsync(7);
        await ClickAsync(View, "Dead-letter (1)");

        Time.Advance(TimeSpan.FromSeconds(61));

        View.WaitForAssertion(() => View.FindComponents<ConfirmDialog>().ShouldBeEmpty());
        View.Find(".receive-result").TextContent.ShouldContain("ran out; nothing was dead-lettered");
        await batch.DidNotReceiveWithAnyArgs().DeadLetterAsync(null!, null!, null, CancellationToken.None);
    }

    [Fact]
    public async Task The_panels_receive_button_is_off_while_an_action_runs()
    {
        IReceivedBatch batch = await ViewWithAsync(Received(7));
        TaskCompletionSource<IReadOnlyList<SettleOutcome>> completing = new();
        batch.CompleteAsync(Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>())
            .Returns(completing.Task);
        await ClickAsync(View, "Receive messages");
        await CheckAsync(7);

        Task click = ClickAsync(View, "Complete (1)");
        bool? whileRunning = Buttons(View.FindComponent<ReceivePanel>(), "Receive").Single().Instance.Disabled;
        completing.SetResult([new SettleOutcome(7, ReceivedStatus.Completed)]);
        await click;

        whileRunning.ShouldBe(true);
        Buttons(View.FindComponent<ReceivePanel>(), "Receive").Single().Instance.Disabled.ShouldBe(false);
        await batch.DidNotReceiveWithAnyArgs().ReceiveMoreAsync(null!, CancellationToken.None);
    }

    [Fact]
    public async Task The_panel_says_that_removed_messages_on_the_page_are_cleared_by_the_next_receive()
    {
        await ViewWithAsync(Received(7, ReceivedStatus.Removed), Received(8, ReceivedStatus.Removed), Received(9));

        await ClickAsync(View, "Receive messages");

        string text = string.Join(' ', View.FindComponent<ReceivePanel>().Find(".receive-clear-note").TextContent
            .Split((char[]?) null, StringSplitOptions.RemoveEmptyEntries));
        text.ShouldContain("2 removed messages");
        text.ShouldContain("cleared from this page");
    }

    [Fact]
    public async Task The_panel_speaks_of_one_removed_message_in_the_singular()
    {
        await ViewWithAsync(Received(7, ReceivedStatus.Removed), Received(9));

        await ClickAsync(View, "Receive messages");

        string text = string.Join(' ', View.FindComponent<ReceivePanel>().Find(".receive-clear-note").TextContent
            .Split((char[]?) null, StringSplitOptions.RemoveEmptyEntries));
        text.ShouldContain("The 1 removed message shown now will be cleared");
    }

    [Fact]
    public async Task The_panel_has_no_note_on_clearing_when_the_page_shows_no_removed_message()
    {
        await ViewWithAsync(Received(7));

        await ClickAsync(View, "Receive messages");

        View.FindComponent<ReceivePanel>().FindAll(".receive-clear-note").ShouldBeEmpty();
    }

    [Fact]
    public async Task Cancelling_the_dead_letter_dialog_closes_it_and_changes_nothing()
    {
        IReceivedBatch batch = await ViewWithAsync(Received(7));
        await CheckAsync(7);
        await ClickAsync(View, "Dead-letter (1)");

        await ClickAsync(View.FindComponent<ConfirmDialog>(), "Cancel");

        View.FindComponents<ConfirmDialog>().ShouldBeEmpty();
        Buttons(View, "Dead-letter (1)").ShouldHaveSingleItem();
        await batch.DidNotReceiveWithAnyArgs().DeadLetterAsync(null!, null!, null, CancellationToken.None);
    }

    [Fact]
    public async Task Unticking_a_message_takes_it_out_of_the_selection()
    {
        await ViewWithAsync(Received(7), Received(8));
        await CheckAsync(7, 8);

        await View.InvokeAsync(() => View.Find("input[aria-label='Select message 7']").Change(false));

        Buttons(View, "Complete (1)").ShouldHaveSingleItem();
        Buttons(View, "Abandon (1)").ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Going_back_to_peek_lock_in_the_panel_brings_its_text_and_button_back()
    {
        IRenderedComponent<ReceiveView> view = RenderView();
        await ClickAsync(view, "Receive messages");
        IRenderedComponent<ReceivePanel> panel = view.FindComponent<ReceivePanel>();
        await view.InvokeAsync(() => panel.Find("input[value='ReceiveAndDelete']").Change("ReceiveAndDelete"));

        await view.InvokeAsync(() => panel.Find("input[value='PeekLock']").Change("PeekLock"));

        panel.Find(".side-panel-body").TextContent.ShouldContain("locked for");
        panel.FindAll(".receive-delete-note").ShouldBeEmpty();
        Buttons(panel, "Receive and delete").ShouldBeEmpty();
        Buttons(panel, "Receive").ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Escape_closes_the_side_panel()
    {
        IRenderedComponent<ReceiveView> view = RenderView();
        await ClickAsync(view, "Receive messages");

        await view.InvokeAsync(() => view.Find("aside.side-panel").KeyDown("Escape"));

        view.FindComponents<ReceivePanel>().ShouldBeEmpty();
    }

    private IRenderedComponent<ReceiveView>? _view;

    private ReceivedListState? _listState;

    private IRenderedComponent<ReceiveView> View => _view ?? throw new InvalidOperationException("Not rendered");

    private IRenderedComponent<ReceiveView> RenderView()
    {
        UseRenderer();
        _view = Render<ReceiveView>(parameters => parameters
            .Add(view => view.Entity, Orders)
            .Add(view => view.SubQueue, SubQueueKind.Main)
            .Add(view => view.LockDuration, TimeSpan.FromMinutes(1))
            .Add(view => view.MaxDeliveryCount, 3)
            .Add(view => view.ForwardDeadLetteredMessagesTo, "orders-failed")
            .Add(view => view.OnListStateChanged, state => _listState = state)
            .Add(view => view.OnChanged, () => _changed++));
        return _view;
    }

    /// <summary>
    /// A view that has received these messages; returns the handle that holds them.
    /// </summary>
    /// <summary>
    /// Message 7 locked for one more minute and message 8 for five; the handle reports 7 as expired once the
    /// clock has passed its lock.
    /// </summary>
    private async Task<IReceivedBatch> ViewWithLocksAsync()
    {
        DateTimeOffset first = Time.GetUtcNow().AddMinutes(1);
        IReceivedBatch batch = Batch(() =>
        [
            Received(7) with
            {
                LockedUntil = first,
                Status = Time.GetUtcNow() >= first ? ReceivedStatus.LockExpired : ReceivedStatus.Locked
            },
            Received(8) with { LockedUntil = first.AddMinutes(4) }
        ]);
        Messages.ReceiveAsync(Orders, SubQueueKind.Main, Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>())
            .Returns(batch);
        await ReceiveAsync(RenderView());
        return batch;
    }

    private async Task<IReceivedBatch> ViewWithAsync(params ReceivedMessage[] received)
    {
        IReceivedBatch batch = Batch(() => _rows);
        Messages.ReceiveAsync(Orders, SubQueueKind.Main, Arg.Any<ReceiveOptions>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                _rows = received;
                return batch;
            });
        await ReceiveAsync(RenderView());
        return batch;
    }

    private static async Task ReceiveAsync(IRenderedComponent<ReceiveView> view, string? count = null,
        string? wait = null)
    {
        await ClickAsync(view, "Receive messages");
        IRenderedComponent<ReceivePanel> panel = view.FindComponent<ReceivePanel>();
        if (count is not null)
        {
            await view.InvokeAsync(() => panel.Find("input.receive-count").Input(count));
        }

        if (wait is not null)
        {
            await view.InvokeAsync(() => panel.Find("input.receive-wait").Input(wait));
        }

        await ClickAsync(panel, "Receive");
    }

    private async Task CheckAsync(params long[] sequenceNumbers)
    {
        foreach (long sequenceNumber in sequenceNumbers)
        {
            await View.InvokeAsync(() =>
                View.Find($"input[aria-label='Select message {sequenceNumber}']").Change(true));
        }
    }

    private static async Task ClickAsync<T>(IRenderedComponent<T> component, string text)
        where T : class, Microsoft.AspNetCore.Components.IComponent
    {
        IRenderedComponent<FluentButton> button = Buttons(component, text).First();
        await component.InvokeAsync(() => button.Instance.OnClick.InvokeAsync());
    }

    private static IReadOnlyList<IRenderedComponent<FluentButton>> Buttons<T>(IRenderedComponent<T> component,
        string text)
        where T : class, Microsoft.AspNetCore.Components.IComponent
    {
        return component.FindComponents<FluentButton>()
            .Where(button => button.Find("fluent-button").TextContent.Trim() == text).ToList();
    }
}
