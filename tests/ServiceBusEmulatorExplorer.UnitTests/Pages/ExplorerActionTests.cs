using System.Text.RegularExpressions;
using Bunit;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using ServiceBusEmulatorExplorer.Components.Pages;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.UnitTests.Pages;

public sealed class ExplorerActionTests : ExplorerComponentTest
{
    private static readonly EntityAddress Orders = EntityAddress.ForQueue("orders");

    private static readonly EntityAddress EventsAll = EntityAddress.ForSubscription("events", "all");

    [Fact]
    public void ReadOnly_mode_renders_no_send_purge_or_resend_control()
    {
        UseReadOnlyMode();
        Messages.PeekAsync(Orders, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);

        UseRenderer();
        IRenderedComponent<Explorer> page =
            Render<Explorer>(parameters => parameters.Add(explorer => explorer.QueueName, "orders"));
        IRenderedComponent<Topic> topic =
            Render<Topic>(parameters => parameters.Add(component => component.TopicName, "events"));

        page.WaitForAssertion(() => page.FindAll("button.link-button").Count.ShouldBe(1));
        ButtonTexts(page)
            .ShouldNotContain(text => text.StartsWith("Send") || text == "Purge" || text.StartsWith("Re-send"));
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
    public void Session_entity_disables_purge_and_resend_and_says_why()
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
            page.FindAll("span[title*='requires sessions']").Count.ShouldBe(3);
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
    public async Task Send_dialog_refuses_invalid_json_without_calling_the_service()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        await ClickAsync(page, "Send message");
        IRenderedComponent<SendDialog> dialog = page.FindComponent<SendDialog>();

        await page.InvokeAsync(() =>
            dialog.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{\"orderId\":"));
        await ClickAsync(page, "Send", inDialog: true);

        dialog.WaitForAssertion(() => dialog.Markup.ShouldContain("not valid JSON"));
        await Messages.DidNotReceive()
            .SendAsync(Arg.Any<SendTarget>(), Arg.Any<OutgoingMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Send_dialog_sends_the_body_and_fields_and_reports_it()
    {
        IRenderedComponent<Explorer> page = RenderOrders();
        await ClickAsync(page, "Send message");
        IRenderedComponent<SendDialog> dialog = page.FindComponent<SendDialog>();
        IReadOnlyList<IRenderedComponent<FluentTextInput>> inputs = dialog.FindComponents<FluentTextInput>();

        await page.InvokeAsync(() =>
            dialog.FindComponent<FluentTextArea>().Instance.ValueChanged.InvokeAsync("{\"orderId\":7}"));
        await page.InvokeAsync(() =>
            inputs.Single(input => input.Instance.Label == "Subject").Instance.ValueChanged
                .InvokeAsync("order-created"));
        await page.InvokeAsync(() =>
            inputs.Single(input => input.Instance.Label?.StartsWith("Time to live") == true).Instance.ValueChanged
                .InvokeAsync("00:10:00"));
        await ClickAsync(page, "Send", inDialog: true);

        await Messages.Received(1).SendAsync(
            SendTarget.Queue("orders"),
            Arg.Is<OutgoingMessage>(message => message.Body == "{\"orderId\":7}" && message.Subject == "order-created"
                && message.ContentType == "application/json" && message.TimeToLive == TimeSpan.FromMinutes(10)),
            Arg.Any<CancellationToken>());
        page.WaitForAssertion(() =>
        {
            page.FindComponents<SendDialog>().ShouldBeEmpty();
            page.Find(".action-result").TextContent.ShouldContain("Message sent to queue orders.");
        });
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
        where T : class, Microsoft.AspNetCore.Components.IComponent
    {
        // bUnit parses each component's markup on its own, so buttons are told apart by the component they sit in.
        List<IRenderedComponent<FluentButton>> dialogButtons =
        [
            .. page.FindComponents<ConfirmDialog>().SelectMany(dialog => Buttons(dialog, text)),
            .. page.FindComponents<SendDialog>().SelectMany(dialog => Buttons(dialog, text))
        ];
        IRenderedComponent<FluentButton> button = inDialog
            ? dialogButtons.First()
            : Buttons(page, text)
                .First(candidate => dialogButtons.All(inside => inside.Instance != candidate.Instance));
        await page.InvokeAsync(() => button.Instance.OnClick.InvokeAsync());
    }

    private static IReadOnlyList<IRenderedComponent<FluentButton>> Buttons<T>(IRenderedComponent<T> page, string text)
        where T : class, Microsoft.AspNetCore.Components.IComponent
    {
        return page.FindComponents<FluentButton>()
            .Where(button => button.Find("fluent-button").TextContent.Trim() == text).ToList();
    }

    private static IReadOnlyList<string> ButtonTexts<T>(IRenderedComponent<T> page)
        where T : class, Microsoft.AspNetCore.Components.IComponent
    {
        return page.FindComponents<FluentButton>().Select(button => button.Find("fluent-button").TextContent.Trim())
            .ToList();
    }

    private static MessageSummary Summary(long sequenceNumber)
    {
        return new MessageSummary(sequenceNumber, $"message-{sequenceNumber}", DateTimeOffset.UtcNow, 0, "Active", 12,
            "subject");
    }
}
