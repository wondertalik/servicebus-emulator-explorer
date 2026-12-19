using Azure.Messaging.ServiceBus;
using System.Text.RegularExpressions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using ServiceBusEmulatorExplorer.Components.Pages;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Pages;

public sealed class ExplorerActionTests : ExplorerComponentTest
{
    private static readonly EntityAddress Orders = EntityAddress.ForQueue("orders");

    private static readonly EntityAddress EventsAll = EntityAddress.ForSubscription("events", "all");

    [Fact]
    public void ReadOnly_mode_renders_no_send_purge_resend_or_dead_letter_control()
    {
        UseReadOnlyMode();
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);
        Messages.PeekAsync(Orders, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(1)]);

        UseRenderer();
        IRenderedComponent<Explorer> page =
            Render<Explorer>(parameters => parameters.Add(explorer => explorer.QueueName, "orders"));
        IRenderedComponent<Topic> topic =
            Render<Topic>(parameters => parameters.Add(component => component.TopicName, "events"));

        page.WaitForAssertion(() => page.FindAll("tr.message-row").Count.ShouldBe(2));
        ButtonTexts(page).ShouldNotContain(text =>
            text.StartsWith("Send") || text == "Purge" || text.StartsWith("Re-send") || text.StartsWith("Dead-letter"));
        page.FindAll("input.select-message").ShouldBeEmpty();
        ButtonTexts(topic).ShouldNotContain("Send to topic");
    }

    [Fact]
    public async Task Purge_confirmation_names_the_entity_the_sub_queue_and_the_count_and_cancel_changes_nothing()
    {
        Messages.CountAsync(Orders, Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(120, false), MessageCount.Zero, new MessageCount(2, false)));
        IRenderedComponent<Explorer> page = RenderOrders();

        await ClickAsync(page, "Purge");
        IRenderedComponent<ConfirmDialog> dialog = page.FindComponent<ConfirmDialog>();
        dialog.Instance.Title.ShouldBe("Purge orders?");
        dialog.Find(".dialog-body").TextContent.ShouldContain("removes 120 messages from orders.");
        dialog.Find(".dialog-body").TextContent.ShouldContain("orders");
        await ClickAsync(page, "Cancel", inDialog: true);

        page.FindComponents<ConfirmDialog>().ShouldBeEmpty();
        await Messages.DidNotReceive()
            .PurgeAsync(Arg.Any<EntityAddress>(), Arg.Any<SubQueueKind>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Confirmed_purge_reports_the_number_removed_and_counts_again()
    {
        Messages.CountAsync(Orders, Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(1000, true), MessageCount.Zero, MessageCount.Zero));
        Messages.PurgeAsync(Orders, SubQueueKind.Main, Arg.Any<CancellationToken>())
            .Returns(new PurgeResult(1250, false));
        IRenderedComponent<Explorer> page = RenderOrders();
        await ClickAsync(page, "Purge");
        page.FindComponent<ConfirmDialog>().Find(".dialog-body").TextContent.ShouldContain("at least 1000 messages");
        Messages.ClearReceivedCalls();

        await ClickAsync(page, "Purge", inDialog: true);

        page.WaitForAssertion(() =>
            page.Find(".action-result").TextContent
                .ShouldContain("Removed 1250 messages from orders."));
        await Messages.Received(1).PurgeAsync(Orders, SubQueueKind.Main, Arg.Any<CancellationToken>());
        await Messages.Received().CountAsync(Orders, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Select_column_comes_first_when_the_entity_settings_arrive_after_the_grid()
    {
        TaskCompletionSource<EntityProperties> loading = new();
        Entities.GetPropertiesAsync(Orders, Arg.Any<CancellationToken>()).Returns(loading.Task);
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);
        UseRenderer();
        IRenderedComponent<Explorer> page =
            Render<Explorer>(parameters => parameters.Add(explorer => explorer.QueueName, "orders"));

        await page.InvokeAsync(() => loading.SetResult(new EntityProperties
        {
            Kind = EntityKind.Queue, Status = "Active", DefaultMessageTimeToLive = TimeSpan.FromHours(1),
            RequiresSession = false
        }));

        page.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement row = page.Find("input[aria-label='Select message 3']").Closest("tr")!;
            row.QuerySelector("td")!.QuerySelector("input.select-message").ShouldNotBeNull();
        });
    }

    [Fact]
    public void Session_entity_disables_purge_resend_and_dead_letter_and_says_why()
    {
        Entities.GetPropertiesAsync(Orders, Arg.Any<CancellationToken>()).Returns(new EntityProperties
        {
            Kind = EntityKind.Queue, Status = "Active", DefaultMessageTimeToLive = TimeSpan.FromHours(1),
            RequiresSession = true
        });
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);

        IRenderedComponent<Explorer> page = RenderOrders();

        page.WaitForAssertion(() =>
        {
            Buttons(page, "Purge").ShouldAllBe(button => button.Instance.Disabled == true);
            Buttons(page, "Re-send selected (0)").ShouldAllBe(button => button.Instance.Disabled == true);
            Buttons(page, "Dead-letter selected (0)").ShouldHaveSingleItem().Instance.Disabled.ShouldBe(true);
            // The three actions of the two tabs, and the mode switch.
            page.FindAll("span[title*='requires sessions']").Count.ShouldBe(5);
            page.FindAll("input.select-message").ShouldBeEmpty();
            ButtonTexts(page).ShouldContain("Send message");
        });
    }

    [Fact]
    public async Task Resend_sends_the_checked_messages_to_the_topic_and_lists_each_outcome()
    {
        Messages.PeekAsync(EventsAll, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3), Summary(4), Summary(5)]);
        Messages.ResendDeadLettersAsync(EventsAll, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>())
            .Returns(new ResendResult([
                new ResendOutcome(3, ResendStatus.Resent), new ResendOutcome(5, ResendStatus.NotFound)
            ]));
        UseRenderer();
        IRenderedComponent<Explorer> page = Render<Explorer>(parameters => parameters
            .Add(explorer => explorer.TopicName, "events")
            .Add(explorer => explorer.SubscriptionName, "all"));
        page.WaitForAssertion(() => page.FindAll("input.select-message").Count.ShouldBe(3));

        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 3']").Change(true));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 5']").Change(true));
        await ClickAsync(page, "Re-send selected (2)");
        page.FindComponent<ConfirmDialog>().Find(".dialog-body").TextContent.ShouldContain("topic events");
        await ClickAsync(page, "Re-send", inDialog: true);

        await Messages.Received(1).ResendDeadLettersAsync(
            EventsAll,
            Arg.Is<IReadOnlyCollection<long>>(selected => selected.Order().SequenceEqual(new long[] { 3, 5 })),
            Arg.Any<CancellationToken>());
        page.WaitForAssertion(() =>
        {
            page.Find(".action-result").TextContent.ShouldContain("Re-sent 1 of 2 messages to topic events.");
            page.FindAll(".resend-outcomes li").Select(item => item.TextContent.Trim())
                .ShouldBe(["Message 3: re-sent", "Message 5: not found in the dead-letter queue; nothing changed"]);
        });
    }

    [Fact]
    public async Task After_a_resend_nothing_stays_checked_while_the_other_tab_still_peeks()
    {
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3), Summary(5)]);
        Messages.ResendDeadLettersAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>())
            .Returns(new ResendResult([new ResendOutcome(3, ResendStatus.Resent)]));
        IRenderedComponent<Explorer> page = RenderOrders();
        page.WaitForAssertion(() => page.Find("input[aria-label='Select message 3']"));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 3']").Change(true));
        // The Messages tab reloads first; its peek does not come back while the test looks at the other tab.
        TaskCompletionSource<IReadOnlyList<MessageSummary>> mainPeek = new();
        Messages.PeekAsync(Orders, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns(mainPeek.Task);

        await ClickAsync(page, "Re-send selected (1)");
        Task confirmed = ClickAsync(page, "Re-send", inDialog: true);

        page.WaitForAssertion(() => ButtonTexts(page).ShouldContain("Re-send selected (0)"));
        mainPeek.SetResult([]);
        await confirmed;
    }

    [Fact]
    public async Task Resend_result_explains_a_kept_original_and_messages_not_processed()
    {
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3), Summary(4)]);
        Messages.ResendDeadLettersAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>())
            .Returns(new ResendResult(
                [
                    new ResendOutcome(3, ResendStatus.ResentOriginalKept, "The lock supplied is invalid"),
                    new ResendOutcome(4, ResendStatus.NotProcessed)
                ],
                Cancelled: true));
        IRenderedComponent<Explorer> page = RenderOrders();
        page.WaitForAssertion(() => page.FindAll("input.select-message").Count.ShouldBe(2));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 3']").Change(true));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 4']").Change(true));
        await ClickAsync(page, "Re-send selected (2)");
        page.FindComponent<ConfirmDialog>().Find(".dialog-body").TextContent
            .ShouldContain("still in the dead-letter queue");

        await ClickAsync(page, "Re-send", inDialog: true);

        page.WaitForAssertion(() =>
        {
            page.Find(".action-result").TextContent
                .ShouldContain("Re-send stopped: 1 of 2 messages re-sent to queue orders.");
            page.FindAll(".resend-outcomes li").Select(item => item.TextContent.Trim()).ShouldBe(
            [
                "Message 3: re-sent, but the dead-lettered original could not be removed; it is now on the entity and still in the dead-letter queue (The lock supplied is invalid)",
                "Message 4: not processed: the re-send was stopped first; it stays dead-lettered"
            ]);
        });
    }

    [Fact]
    public async Task Resend_result_says_when_it_stopped_on_an_error_and_why_a_message_was_not_processed()
    {
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3), Summary(4)]);
        Messages.ResendDeadLettersAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>())
            .Returns(new ResendResult(
                [
                    new ResendOutcome(3, ResendStatus.Resent),
                    new ResendOutcome(4, ResendStatus.NotProcessed, "still dead-lettered; re-send it again.")
                ],
                Error: "Connection lost"));
        IRenderedComponent<Explorer> page = RenderOrders();
        page.WaitForAssertion(() => page.FindAll("input.select-message").Count.ShouldBe(2));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 3']").Change(true));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 4']").Change(true));
        await ClickAsync(page, "Re-send selected (2)");

        await ClickAsync(page, "Re-send", inDialog: true);

        page.WaitForAssertion(() =>
        {
            page.Find(".action-result").TextContent.ShouldContain(
                "Re-send stopped on an error: 1 of 2 messages re-sent to queue orders (Connection lost).");
            page.FindComponent<FluentMessageBar>().Instance.Intent
                .ShouldBe(MessageBarIntent.Warning);
            page.FindAll(".resend-outcomes li").Select(item => item.TextContent.Trim()).ShouldBe(
            [
                "Message 3: re-sent",
                "Message 4: not processed: still dead-lettered; re-send it again."
            ]);
        });
    }

    [Fact]
    public async Task Purge_that_stopped_on_an_error_reports_the_number_removed_as_a_warning()
    {
        Messages.PurgeAsync(Orders, SubQueueKind.Main, Arg.Any<CancellationToken>())
            .Returns(new PurgeResult(40, false, false, "Connection lost"));
        IRenderedComponent<Explorer> page = RenderOrders();
        await ClickAsync(page, "Purge");

        await ClickAsync(page, "Purge", inDialog: true);

        page.WaitForAssertion(() =>
        {
            page.Find(".action-result").TextContent.ShouldContain(
                "Purge stopped on an error after removing 40 messages from orders (Connection lost). Purge again to remove the rest.");
            page.FindComponent<FluentMessageBar>().Instance.Intent
                .ShouldBe(MessageBarIntent.Warning);
        });
    }

    [Fact]
    public async Task Resend_confirmation_says_copies_get_new_ids_when_the_target_has_duplicate_detection()
    {
        Entities.GetResendTargetRequiresDuplicateDetectionAsync(Orders, Arg.Any<CancellationToken>()).Returns(true);
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);
        Messages.ResendDeadLettersAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>())
            .Returns(new ResendResult([
                new ResendOutcome(3, ResendStatus.Resent, NewMessageId: "5f1c2d7e-8a43-4b8e-9d2a-6c0e1f3b7a90")
            ]));
        IRenderedComponent<Explorer> page = RenderOrders();
        page.WaitForAssertion(() => page.FindAll("input.select-message").Count.ShouldBe(1));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 3']").Change(true));

        await ClickAsync(page, "Re-send selected (1)");

        string dialog = Regex.Replace(page.FindComponent<ConfirmDialog>().Find(".dialog-body").TextContent, @"\s+",
            " ");
        dialog.ShouldContain("queue orders has duplicate detection, so each copy gets a new message ID");
        dialog.ShouldContain("the broker would silently drop a copy that keeps the original ID");
        dialog.ShouldContain("The original ID is kept in the application property OriginalMessageId.");
        await ClickAsync(page, "Re-send", inDialog: true);
        page.WaitForAssertion(() =>
            page.FindAll(".resend-outcomes li").Select(item => item.TextContent.Trim())
                .ShouldBe(["Message 3: re-sent as 5f1c2d7e-8a43-4b8e-9d2a-6c0e1f3b7a90"]));
    }

    [Fact]
    public async Task Resend_confirmation_does_not_mention_new_ids_without_duplicate_detection()
    {
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);
        IRenderedComponent<Explorer> page = RenderOrders();
        page.WaitForAssertion(() => page.FindAll("input.select-message").Count.ShouldBe(1));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 3']").Change(true));

        await ClickAsync(page, "Re-send selected (1)");

        string dialog = page.FindComponent<ConfirmDialog>().Find(".dialog-body").TextContent;
        dialog.ShouldNotContain("duplicate detection");
        dialog.ShouldNotContain("OriginalMessageId");
    }

    [Fact]
    public async Task Resend_button_clicked_twice_reads_the_target_once_and_opens_one_dialog()
    {
        TaskCompletionSource<bool> reading = new();
        Entities.GetResendTargetRequiresDuplicateDetectionAsync(Orders, Arg.Any<CancellationToken>())
            .Returns(reading.Task);
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);
        IRenderedComponent<Explorer> page = RenderOrders();
        page.WaitForAssertion(() => page.FindAll("input.select-message").Count.ShouldBe(1));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 3']").Change(true));
        IRenderedComponent<FluentButton> button = Buttons(page, "Re-send selected (1)").Single();

        Task first = page.InvokeAsync(() => button.Instance.OnClick.InvokeAsync());
        page.WaitForAssertion(() =>
            Buttons(page, "Re-send selected (1)").Single().Instance.Disabled.ShouldBe(true));
        Task second = page.InvokeAsync(() => button.Instance.OnClick.InvokeAsync());
        await page.InvokeAsync(() => reading.SetResult(false));
        await first;
        await second;

        await Entities.Received(1)
            .GetResendTargetRequiresDuplicateDetectionAsync(Orders, Arg.Any<CancellationToken>());
        page.WaitForAssertion(() =>
        {
            page.FindComponents<ConfirmDialog>().Count.ShouldBe(1);
            Buttons(page, "Re-send selected (1)").Single().Instance.Disabled.ShouldBe(false);
        });
    }

    [Fact]
    public async Task Resend_confirmation_opened_and_cancelled_keeps_the_previous_result()
    {
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);
        Messages.PurgeAsync(Orders, SubQueueKind.Main, Arg.Any<CancellationToken>())
            .Returns(new PurgeResult(7, false));
        IRenderedComponent<Explorer> page = RenderOrders();
        await ClickAsync(page, "Purge");
        await ClickAsync(page, "Purge", inDialog: true);
        page.WaitForAssertion(() =>
            page.Find(".action-result").TextContent.ShouldContain("Removed 7 messages from orders."));
        page.WaitForAssertion(() => page.FindAll("input.select-message").Count.ShouldBe(1));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 3']").Change(true));

        await ClickAsync(page, "Re-send selected (1)");
        page.FindComponents<ConfirmDialog>().Count.ShouldBe(1);
        page.Find(".action-result").TextContent.ShouldContain("Removed 7 messages from orders.");
        await ClickAsync(page, "Cancel", inDialog: true);

        page.FindComponents<ConfirmDialog>().ShouldBeEmpty();
        page.Find(".action-result").TextContent.ShouldContain("Removed 7 messages from orders.");
    }

    [Fact]
    public async Task Resend_does_not_open_when_duplicate_detection_of_the_target_cannot_be_read()
    {
        Entities.GetResendTargetRequiresDuplicateDetectionAsync(Orders, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<bool>(new InvalidOperationException("admin API unavailable")));
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);
        IRenderedComponent<Explorer> page = RenderOrders();
        page.WaitForAssertion(() => page.FindAll("input.select-message").Count.ShouldBe(1));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 3']").Change(true));

        await ClickAsync(page, "Re-send selected (1)");

        page.FindComponents<ConfirmDialog>().ShouldBeEmpty();
        page.Find(".action-result").TextContent
            .ShouldContain(
                "Re-send not started: the explorer could not read whether queue orders has duplicate detection");
        await Messages.DidNotReceive().ResendDeadLettersAsync(Arg.Any<EntityAddress>(),
            Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_selection_made_in_peek_mode_is_gone_after_a_visit_to_receive_mode()
    {
        Messages.PeekAsync(Orders, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(1)]);
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);
        IRenderedComponent<Explorer> page = RenderOrders();
        page.WaitForAssertion(() => page.Find("input[aria-label='Select message 3']"));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 1']").Change(true));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 3']").Change(true));
        ButtonTexts(page).ShouldContain("Dead-letter selected (1)");
        ButtonTexts(page).ShouldContain("Re-send selected (1)");

        await SwitchModeAsync(page, "Receive mode");
        await SwitchModeAsync(page, "Peek mode");
        page.WaitForAssertion(() => page.Find("input[aria-label='Select message 3']"));

        // The lists are peeked anew without ticks, so no action may still count the old ones.
        page.Find("input[aria-label='Select message 1']").HasAttribute("checked").ShouldBe(false);
        ButtonTexts(page).ShouldContain("Dead-letter selected (0)");
        ButtonTexts(page).ShouldContain("Re-send selected (0)");
    }

    private static Task SwitchModeAsync(IRenderedComponent<Explorer> page, string option)
    {
        return page.InvokeAsync(() =>
            page.FindComponent<FluentSelect<string, string>>().Instance.ValueChanged.InvokeAsync(option));
    }

    [Fact]
    public async Task Closing_the_send_panel_moves_focus_back_to_the_send_button()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        await ClickAsync(page, "Send message");
        page.FindComponent<SendPanel>();
        int focusCalls = FocusCalls();

        await ClickAsync(page, "Cancel", inDialog: true);

        page.WaitForAssertion(() =>
        {
            page.FindComponents<SendPanel>().ShouldBeEmpty();
            FocusCalls().ShouldBe(focusCalls + 1);
        });
    }

    private int FocusCalls()
    {
        return JSInterop.Invocations.Count(invocation =>
            invocation.Identifier.Contains("focus", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Send_panel_refuses_invalid_json_without_calling_the_service()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        await ClickAsync(page, "Send message");
        IRenderedComponent<SendPanel> dialog = page.FindComponent<SendPanel>();

        await page.InvokeAsync(() =>
            dialog.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{\"orderId\":"));
        await ClickAsync(page, "Send", inDialog: true);

        dialog.WaitForAssertion(() => dialog.Markup.ShouldContain("not valid JSON"));
        await Messages.DidNotReceive()
            .SendAsync(Arg.Any<SendTarget>(), Arg.Any<OutgoingMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Send_panel_sends_the_body_and_fields_and_reports_it()
    {
        IRenderedComponent<FluentToastProvider> toasts = RenderToasts();
        IRenderedComponent<Explorer> page = RenderOrders();
        await ClickAsync(page, "Send message");
        IRenderedComponent<SendPanel> dialog = page.FindComponent<SendPanel>();
        IReadOnlyList<IRenderedComponent<FluentTextInput>> inputs = dialog.FindComponents<FluentTextInput>();

        await page.InvokeAsync(() =>
            dialog.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{\"orderId\":7}"));
        await page.InvokeAsync(() =>
            inputs.Single(input => input.Instance.Label == "Label / Subject").Instance.ValueChanged
                .InvokeAsync("order-created"));
        dialog.Find("input.set-time-to-live").Change(true);
        await page.InvokeAsync(() =>
            dialog.FindComponents<FluentTextInput>()
                .Single(input => input.Instance.Label?.StartsWith("Time to live") == true).Instance.ValueChanged
                .InvokeAsync("00:10:00"));
        await ClickAsync(page, "Send", inDialog: true);

        await Messages.Received(1).SendAsync(
            SendTarget.Queue("orders"),
            Arg.Is<OutgoingMessage>(message => message.Body == "{\"orderId\":7}" && message.Subject == "order-created"
                && message.ContentType == "application/json" && message.TimeToLive == TimeSpan.FromMinutes(10)),
            Arg.Any<CancellationToken>());
        page.WaitForAssertion(() =>
        {
            page.FindComponents<SendPanel>().ShouldBeEmpty();
            page.FindAll(".action-result").ShouldBeEmpty();
        });
        toasts.WaitForAssertion(() =>
        {
            toasts.Markup.ShouldContain("Message sent");
            toasts.Markup.ShouldContain("Sent a message to queue orders.");
        });
    }

    [Fact]
    public async Task Opening_another_entity_closes_the_send_panel()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        await ClickAsync(page, "Send message");
        page.FindComponent<SendPanel>();

        page.Render(parameters => parameters.Add(explorer => explorer.QueueName, "invoices"));

        page.WaitForAssertion(() => page.FindComponents<SendPanel>().ShouldBeEmpty());
    }

    [Fact]
    public async Task Opening_another_subscription_of_the_same_topic_closes_the_send_panel()
    {
        UseRenderer();
        IRenderedComponent<Explorer> page = Render<Explorer>(parameters => parameters
            .Add(explorer => explorer.TopicName, "events").Add(explorer => explorer.SubscriptionName, "all"));
        page.WaitForAssertion(() => Buttons(page, "Send to topic events").ShouldNotBeEmpty());
        await ClickAsync(page, "Send to topic events");
        page.FindComponent<SendPanel>();

        page.Render(parameters => parameters
            .Add(explorer => explorer.TopicName, "events").Add(explorer => explorer.SubscriptionName, "by-subject"));

        page.WaitForAssertion(() => page.FindComponents<SendPanel>().ShouldBeEmpty());
    }

    [Fact]
    public async Task A_repeat_run_that_stops_on_an_error_reloads_the_page_and_keeps_the_panel_open()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        int sends = 0;
        Messages.SendAsync(Arg.Any<SendTarget>(), Arg.Any<OutgoingMessage>(), Arg.Any<CancellationToken>())
            .Returns(_ => ++sends == 2
                ? throw new ServiceBusException("quota", ServiceBusFailureReason.QuotaExceeded)
                : new SentMessage("id", null));
        await ClickAsync(page, "Send message");
        IRenderedComponent<SendPanel> panel = page.FindComponent<SendPanel>();
        await page.InvokeAsync(() => panel.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{}"));
        panel.Find("input.repeat-send").Change(true);
        await page.InvokeAsync(() => panel.FindComponents<FluentTextInput>()
            .Single(input => input.Instance.Label == "Number of messages").Instance.ValueChanged.InvokeAsync("3"));
        int counts = CountCalls();

        await ClickAsync(page, "Send", inDialog: true);

        page.WaitForAssertion(() => CountCalls().ShouldBeGreaterThan(counts));
        page.FindComponents<SendPanel>().ShouldHaveSingleItem();
    }

    private int CountCalls()
    {
        return Messages.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IMessageService.CountAsync));
    }

    [Fact]
    public async Task Messages_tab_offers_a_checkbox_for_active_messages_only()
    {
        Messages.PeekAsync(Orders, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(1), Summary(2, "Scheduled"), Summary(3, "Deferred"), Summary(4)]);

        IRenderedComponent<Explorer> page = RenderOrders();

        page.WaitForAssertion(() => page.FindAll("input.select-message")
            .Select(box => box.GetAttribute("aria-label")).ShouldBe(["Select message 1", "Select message 4"]));
        Buttons(page, "Dead-letter selected (0)").ShouldHaveSingleItem().Instance.Disabled.ShouldBe(true);
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 1']").Change(true));
        Buttons(page, "Dead-letter selected (1)").ShouldHaveSingleItem().Instance.Disabled.ShouldBe(false);
    }

    [Fact]
    public async Task DeadLetter_confirmation_states_the_rule_and_sends_the_reason_and_description()
    {
        Messages.PeekAsync(Orders, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(1), Summary(2), Summary(3)]);
        Messages.DeadLetterAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<string>(),
                Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new DeadLetterResult([
                new DeadLetterOutcome(1, DeadLetterStatus.DeadLettered),
                new DeadLetterOutcome(2, DeadLetterStatus.NotFound)
            ], [], null));
        IRenderedComponent<Explorer> page = await OrdersWithCheckedAsync(1, 2);

        await ClickAsync(page, "Dead-letter selected (2)");
        IRenderedComponent<ConfirmDialog> dialog = page.FindComponent<ConfirmDialog>();
        dialog.Instance.Title.ShouldBe("Dead-letter 2 messages?");
        dialog.Find(".dialog-body").TextContent.ShouldContain("Only the messages at the front of the queue");
        dialog.Find("input.dead-letter-reason").GetAttribute("value").ShouldBe("DeadLetteredByExplorer");
        // Only the reason is marked as required.
        dialog.FindAll(".native-field .required").ShouldHaveSingleItem().TextContent.ShouldBe("Reason");
        dialog.Find("input.dead-letter-reason").HasAttribute("required").ShouldBeTrue();
        await page.InvokeAsync(() => dialog.Find("input.dead-letter-reason").Input("ValidationFailed"));
        await page.InvokeAsync(() => dialog.Find("textarea.dead-letter-description").Input("price is missing"));
        Messages.ClearReceivedCalls();
        await ClickAsync(page, "Dead-letter", inDialog: true);

        await Messages.Received(1).DeadLetterAsync(Orders,
            Arg.Is<IReadOnlyCollection<long>>(selected => selected.Order().SequenceEqual(new long[] { 1, 2 })),
            "ValidationFailed", "price is missing", Arg.Any<CancellationToken>());
        page.WaitForAssertion(() =>
        {
            page.FindComponents<ConfirmDialog>().ShouldBeEmpty();
            page.Find(".action-result").TextContent.ShouldContain("Dead-lettered 1 of 2 messages on orders.");
            page.FindAll(".dead-letter-outcomes li").Select(item => item.TextContent.Trim()).ShouldBe(
                ["Message 1: dead-lettered", "Message 2: not found in the queue; nothing changed"]);
        });
        await Messages.Received().PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>());
        await Messages.Received().CountAsync(Orders, Arg.Any<CancellationToken>());
        Buttons(page, "Dead-letter selected (0)").ShouldHaveSingleItem();
    }

    [Fact]
    public async Task An_action_closes_the_open_message_with_the_ticks()
    {
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        Messages.PeekAsync(Orders, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(1), Summary(2)]);
        Messages.DeadLetterAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<string>(),
                Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new DeadLetterResult([new DeadLetterOutcome(1, DeadLetterStatus.DeadLettered)], [], null));
        navigation.NavigateTo("queues/orders");
        IRenderedComponent<Explorer> page = RenderOrders();
        page.WaitForAssertion(() => page.FindAll("input.select-message").ShouldNotBeEmpty());
        await page.InvokeAsync(() => page.Row(1).Click());
        navigation.Uri.ShouldEndWith("/queues/orders?message=1");

        await ClickAsync(page, "Dead-letter selected (1)");
        await ClickAsync(page, "Dead-letter", inDialog: true);

        page.WaitForAssertion(() =>
        {
            navigation.Uri.ShouldEndWith("/queues/orders");
            page.Find(".message-detail").TextContent.ShouldContain("Select a message to see its details.");
            page.Markup.ShouldNotContain("is no longer here");
        });
    }

    [Fact]
    public async Task Resend_ignores_a_second_confirm_while_the_first_runs_and_keeps_the_dialog()
    {
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);
        TaskCompletionSource<ResendResult> running = new();
        Messages.ResendDeadLettersAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<CancellationToken>())
            .Returns(running.Task);
        IRenderedComponent<Explorer> page = RenderOrders();
        page.WaitForAssertion(() => page.FindAll("input.select-message").Count.ShouldBe(1));
        await page.InvokeAsync(() => page.Find("input[aria-label='Select message 3']").Change(true));
        await ClickAsync(page, "Re-send selected (1)");
        IRenderedComponent<ConfirmDialog> dialog = page.FindComponent<ConfirmDialog>();

        // The second click arrives before the disabled button reached the browser.
        Task first = page.InvokeAsync(() => dialog.Instance.OnConfirm.InvokeAsync());
        await page.InvokeAsync(() => dialog.Instance.OnConfirm.InvokeAsync());

        page.FindComponents<ConfirmDialog>().ShouldHaveSingleItem().Instance.Busy.ShouldBeTrue();
        await Messages.Received(1).ResendDeadLettersAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(),
            Arg.Any<CancellationToken>());
        running.SetResult(new ResendResult([new ResendOutcome(3, ResendStatus.Resent)]));
        await first;
        page.WaitForAssertion(() => page.FindComponents<ConfirmDialog>().ShouldBeEmpty());
        await Messages.Received(1).ResendDeadLettersAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeadLetter_ignores_a_second_confirm_while_the_first_runs_and_keeps_the_dialog()
    {
        Messages.PeekAsync(Orders, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns([Summary(1)]);
        TaskCompletionSource<DeadLetterResult> running = new();
        Messages.DeadLetterAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<string>(),
                Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(running.Task);
        IRenderedComponent<Explorer> page = await OrdersWithCheckedAsync(1);
        await ClickAsync(page, "Dead-letter selected (1)");
        IRenderedComponent<ConfirmDialog> dialog = page.FindComponent<ConfirmDialog>();

        // The second click arrives before the disabled button reached the browser.
        Task first = page.InvokeAsync(() => dialog.Instance.OnConfirm.InvokeAsync());
        await page.InvokeAsync(() => dialog.Instance.OnConfirm.InvokeAsync());

        page.FindComponents<ConfirmDialog>().ShouldHaveSingleItem().Instance.Busy.ShouldBeTrue();
        await Messages.Received(1).DeadLetterAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<string>(),
            Arg.Any<string?>(), Arg.Any<CancellationToken>());
        running.SetResult(new DeadLetterResult([new DeadLetterOutcome(1, DeadLetterStatus.DeadLettered)], [], null));
        await first;
        page.WaitForAssertion(() => page.FindComponents<ConfirmDialog>().ShouldBeEmpty());
        await Messages.Received(1).DeadLetterAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<string>(),
            Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeadLetter_sends_no_description_when_the_field_is_left_empty()
    {
        Messages.PeekAsync(Orders, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns([Summary(1)]);
        Messages.DeadLetterAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<string>(),
                Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new DeadLetterResult([new DeadLetterOutcome(1, DeadLetterStatus.DeadLettered)], [], null));
        IRenderedComponent<Explorer> page = await OrdersWithCheckedAsync(1);

        await ClickAsync(page, "Dead-letter selected (1)");
        await ClickAsync(page, "Dead-letter", inDialog: true);

        await Messages.Received(1).DeadLetterAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(),
            "DeadLetteredByExplorer", null, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("  ", 0, "The dead-letter reason is required.")]
    [InlineData("x", 4097, "The dead-letter description is 4097 characters; at most 4096 are allowed.")]
    public async Task DeadLetter_confirmation_shows_an_invalid_text_and_cannot_be_confirmed(string reason,
        int descriptionLength, string error)
    {
        Messages.PeekAsync(Orders, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns([Summary(1)]);
        IRenderedComponent<Explorer> page = await OrdersWithCheckedAsync(1);
        await ClickAsync(page, "Dead-letter selected (1)");
        IRenderedComponent<ConfirmDialog> dialog = page.FindComponent<ConfirmDialog>();
        dialog.FindAll(".field-error").ShouldBeEmpty();

        await page.InvokeAsync(() => dialog.Find("input.dead-letter-reason").Input(reason));
        await page.InvokeAsync(() =>
            dialog.Find("textarea.dead-letter-description").Input(new string('d', descriptionLength)));

        dialog.Find(".field-error").TextContent.ShouldBe(error);
        Buttons(dialog, "Dead-letter").ShouldHaveSingleItem().Instance.Disabled.ShouldBe(true);
        Buttons(dialog, "Cancel").ShouldHaveSingleItem().Instance.Disabled.ShouldBe(false);
    }

    [Fact]
    public async Task DeadLetter_refused_by_the_service_shows_why_and_keeps_the_selection()
    {
        Messages.PeekAsync(Orders, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(1), Summary(2)]);
        Messages.DeadLetterAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<string>(),
                Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns<DeadLetterResult>(_ => throw new WriteRefusedException(WriteRefusal.NotAtFront,
                "Only the messages at the front of orders can be dead-lettered. 1 message is in front."));
        IRenderedComponent<Explorer> page = await OrdersWithCheckedAsync(2);
        await ClickAsync(page, "Dead-letter selected (1)");
        Messages.ClearReceivedCalls();

        await ClickAsync(page, "Dead-letter", inDialog: true);

        page.WaitForAssertion(() =>
        {
            page.FindComponents<ConfirmDialog>().ShouldBeEmpty();
            page.Find(".action-result").TextContent.ShouldContain("1 message is in front.");
        });
        Buttons(page, "Dead-letter selected (1)").ShouldHaveSingleItem();
        page.Find("input[aria-label='Select message 2']").HasAttribute("checked").ShouldBeTrue();
        await Messages.DidNotReceive().PeekAsync(Arg.Any<EntityAddress>(), Arg.Any<SubQueueKind>(), Arg.Any<long?>(),
            Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeadLetter_says_where_forwarded_dead_letters_go_and_which_messages_were_put_back()
    {
        Entities.GetPropertiesAsync(Orders, Arg.Any<CancellationToken>()).Returns(new EntityProperties
        {
            Kind = EntityKind.Queue, Status = "Active", DefaultMessageTimeToLive = TimeSpan.FromHours(1),
            RequiresSession = false, ForwardDeadLetteredMessagesTo = "orders-failed"
        });
        Messages.PeekAsync(Orders, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns([Summary(1)]);
        Messages.DeadLetterAsync(Orders, Arg.Any<IReadOnlyCollection<long>>(), Arg.Any<string>(),
                Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new DeadLetterResult([new DeadLetterOutcome(1, DeadLetterStatus.DeadLettered)], [7],
                "orders-failed"));
        IRenderedComponent<Explorer> page = await OrdersWithCheckedAsync(1);

        await ClickAsync(page, "Dead-letter selected (1)");
        page.FindComponent<ConfirmDialog>().Find(".dialog-body").TextContent.ShouldContain("orders-failed");
        await ClickAsync(page, "Dead-letter", inDialog: true);

        page.WaitForAssertion(() =>
        {
            string result = page.Find(".action-result").TextContent;
            result.ShouldContain("orders forwards its dead-lettered messages to orders-failed");
            result.ShouldContain("1 message not selected (7) came out of the receive and went back at once");
        });
    }

    private async Task<IRenderedComponent<Explorer>> OrdersWithCheckedAsync(params long[] sequenceNumbers)
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        page.WaitForAssertion(() => page.FindAll("input.select-message").ShouldNotBeEmpty());
        foreach (long sequenceNumber in sequenceNumbers)
        {
            await page.InvokeAsync(() =>
                page.Find($"input[aria-label='Select message {sequenceNumber}']").Change(true));
        }

        return page;
    }

    private IRenderedComponent<Explorer> RenderOrders()
    {
        UseRenderer();
        IRenderedComponent<Explorer> page =
            Render<Explorer>(parameters => parameters.Add(explorer => explorer.QueueName, "orders"));
        page.WaitForAssertion(() => Buttons(page, "Purge").ShouldNotBeEmpty());
        return page;
    }

    private static async Task ClickAsync<T>(IRenderedComponent<T> page, string text, bool inDialog = false)
        where T : class, IComponent
    {
        // bUnit parses each component's markup on its own, so buttons are told apart by the component they sit in.
        List<IRenderedComponent<FluentButton>> dialogButtons =
        [
            .. page.FindComponents<ConfirmDialog>().SelectMany(dialog => Buttons(dialog, text)),
            .. page.FindComponents<SendPanel>().SelectMany(dialog => Buttons(dialog, text))
        ];
        IRenderedComponent<FluentButton> button = inDialog
            ? dialogButtons.First()
            : Buttons(page, text)
                .First(candidate => dialogButtons.All(inside => inside.Instance != candidate.Instance));
        await page.InvokeAsync(() => button.Instance.OnClick.InvokeAsync());
    }

    private static IReadOnlyList<IRenderedComponent<FluentButton>> Buttons<T>(IRenderedComponent<T> page, string text)
        where T : class, IComponent
    {
        return page.FindComponents<FluentButton>()
            .Where(button => button.Find("fluent-button").TextContent.Trim() == text).ToList();
    }

    private static IReadOnlyList<string> ButtonTexts<T>(IRenderedComponent<T> page)
        where T : class, IComponent
    {
        return page.FindComponents<FluentButton>().Select(button => button.Find("fluent-button").TextContent.Trim())
            .ToList();
    }

    private static MessageSummary Summary(long sequenceNumber, string state = "Active")
    {
        return new MessageSummary(sequenceNumber, $"message-{sequenceNumber}", DateTimeOffset.UtcNow, 0, state, 12,
            "subject");
    }
}
