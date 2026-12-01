using Bunit;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using ServiceBusEmulatorExplorer.Components.Pages;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.UnitTests.Pages;

public sealed class ExplorerPageTests : ExplorerComponentTest
{
    private static readonly EntityAddress Queue = EntityAddress.ForQueue("orders");

    [Fact]
    public async Task Explorer_peeks_from_start_then_next_and_says_when_there_are_no_more()
    {
        Messages.CountAsync(Queue, Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(2, false), MessageCount.Zero, new MessageCount(1, false)));
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(7), Summary(8)]);
        Messages.PeekAsync(Queue, SubQueueKind.Main, 9, 25, Arg.Any<CancellationToken>()).Returns([]);
        Messages.PeekAsync(Queue, SubQueueKind.DeadLetter, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(3)]);

        IRenderedComponent<Explorer> page =
            Render<Explorer>(parameters => parameters.Add(explorer => explorer.QueueName, "orders"));
        page.WaitForAssertion(() =>
        {
            page.Markup.ShouldContain("Messages (2)");
            page.Markup.ShouldContain("Dead-letter (1)");
            SequenceNumbers(page.FindComponents<MessageGrid>()[0]).ShouldBe(["7", "8"]);
            SequenceNumbers(page.FindComponents<MessageGrid>()[1]).ShouldBe(["3"]);
        });

        IRenderedComponent<MessageGrid> main = page.FindComponents<MessageGrid>()[0];
        IRenderedComponent<FluentButton> next = main.FindComponents<FluentButton>()
            .Single(button => button.Markup.Contains("Peek next"));
        await page.InvokeAsync(() => next.Instance.OnClick.InvokeAsync());

        page.WaitForAssertion(() =>
        {
            main.Markup.ShouldContain("There are no more messages.");
            SequenceNumbers(main).ShouldBe(["7", "8"]);
        });
    }

    [Fact]
    public async Task Explorer_opens_the_detail_panel_for_the_selected_message()
    {
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns([Summary(7)]);
        IRenderedComponent<Explorer> page =
            Render<Explorer>(parameters => parameters.Add(explorer => explorer.QueueName, "orders"));
        page.WaitForAssertion(() => SequenceNumbers(page.FindComponents<MessageGrid>()[0]).ShouldBe(["7"]));

        await page.InvokeAsync(() => page.Find("button[title='Show message 7']").Click());

        page.WaitForAssertion(() =>
        {
            IRenderedComponent<MessageDetailPanel> panel = page.FindComponent<MessageDetailPanel>();
            panel.Instance.SequenceNumber.ShouldBe(7);
            panel.Instance.SubQueue.ShouldBe(SubQueueKind.Main);
        });
        await Messages.Received().GetDetailAsync(Queue, SubQueueKind.Main, 7, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Changing_the_queue_in_the_route_resets_counts_selection_and_messages()
    {
        EntityAddress invoices = EntityAddress.ForQueue("invoices");
        Messages.CountAsync(Queue, Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(2, false), MessageCount.Zero, new MessageCount(1, false)));
        Messages.CountAsync(invoices, Arg.Any<CancellationToken>())
            .Returns(new MessageCounts(new MessageCount(9, false), MessageCount.Zero, new MessageCount(4, false)));
        Messages.PeekAsync(Queue, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns([Summary(7)]);
        Messages.PeekAsync(invoices, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>()).Returns([Summary(40)]);
        IRenderedComponent<Explorer> page =
            Render<Explorer>(parameters => parameters.Add(explorer => explorer.QueueName, "orders"));
        page.WaitForAssertion(() => page.Markup.ShouldContain("Messages (2)"));
        await page.InvokeAsync(() => page.Find("button[title='Show message 7']").Click());
        page.WaitForAssertion(() => page.FindComponents<MessageDetailPanel>().Count.ShouldBe(1));

        page.Render(parameters => parameters.Add(explorer => explorer.QueueName, "invoices"));

        page.WaitForAssertion(() =>
        {
            page.Find("h1").TextContent.ShouldBe("invoices");
            page.Markup.ShouldContain("Messages (9)");
            page.Markup.ShouldContain("Dead-letter (4)");
            page.FindComponents<MessageDetailPanel>().ShouldBeEmpty();
            SequenceNumbers(page.FindComponents<MessageGrid>()[0]).ShouldBe(["40"]);
        });
    }

    [Fact]
    public void Explorer_for_a_subscription_peeks_the_subscription()
    {
        EntityAddress subscription = EntityAddress.ForSubscription("events", "all");
        Messages.PeekAsync(subscription, SubQueueKind.Main, null, 25, Arg.Any<CancellationToken>())
            .Returns([Summary(11)]);

        IRenderedComponent<Explorer> page = Render<Explorer>(parameters => parameters
            .Add(explorer => explorer.TopicName, "events")
            .Add(explorer => explorer.SubscriptionName, "all"));

        page.WaitForAssertion(() =>
        {
            page.Find("h1").TextContent.ShouldBe("all");
            page.Find("a[href='topics/events']").TextContent.ShouldBe("events");
            SequenceNumbers(page.FindComponents<MessageGrid>()[0]).ShouldBe(["11"]);
        });
    }

    private static string[] SequenceNumbers(IRenderedComponent<MessageGrid> grid)
    {
        return grid.FindAll("button.link-button").Select(button => button.TextContent.Trim()).ToArray();
    }

    private static MessageSummary Summary(long sequenceNumber)
    {
        return new MessageSummary(sequenceNumber, $"message-{sequenceNumber}", DateTimeOffset.UtcNow, 0, "Active", 12,
            "subject");
    }
}
