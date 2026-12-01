using Bogus;
using Bunit;
using Microsoft.FluentUI.AspNetCore.Components;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Components.Shared;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Shared;

public sealed class MessageDetailPanelTests : ExplorerComponentTest
{
    private static readonly EntityAddress Queue = EntityAddress.ForQueue("orders");

    private readonly Faker _faker = new() { Random = new Randomizer(1903) };

    [Fact]
    public void MessageDetail_body_that_looks_like_markup_is_shown_as_text()
    {
        const string body = "<script>alert('x')</script><b>not bold</b>";
        DetailReturns(Detail(BinaryData.FromString(body)));

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        panel.WaitForAssertion(() =>
        {
            panel.Find("pre.message-body").TextContent.ShouldBe(body);
            panel.FindAll("script").ShouldBeEmpty();
            panel.FindAll("pre.message-body b").ShouldBeEmpty();
        });
    }

    [Fact]
    public void MessageDetail_shows_properties_and_the_dead_letter_reason()
    {
        DetailReturns(Detail(BinaryData.FromString("""{"id":1}""")) with
        {
            CorrelationId = "corr-1",
            ApplicationProperties = new Dictionary<string, string> { ["priority"] = "high" },
            DeadLetterReason = "TTLExpiredException",
            DeadLetterErrorDescription = "Message expired"
        });

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel(SubQueueKind.DeadLetter);

        panel.WaitForAssertion(() =>
        {
            Properties(panel).ShouldContain(("Reason", "TTLExpiredException"));
            Properties(panel).ShouldContain(("Description", "Message expired"));
            Properties(panel).ShouldContain(("Correlation ID", "corr-1"));
            Properties(panel).ShouldContain(("priority", "high"));
            panel.Find("pre.message-body").TextContent.ShouldBe("{\n  \"id\": 1\n}");
        });
    }

    [Fact]
    public async Task MessageDetail_large_body_is_truncated_until_show_all()
    {
        string body = string.Concat(Enumerable.Range(0, 4000).Select(_ => _faker.Lorem.Word() + " "));
        body = body.PadRight(200 * 1024, 'x');
        DetailReturns(Detail(BinaryData.FromString(body)));
        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();
        panel.WaitForAssertion(() =>
            panel.Find("pre.message-body").TextContent.Length.ShouldBe(BodyFormatter.DisplayLimit));

        IRenderedComponent<FluentButton> showAll = panel.FindComponents<FluentButton>()
            .Single(button => button.Markup.Contains("Show all"));
        await panel.InvokeAsync(() => showAll.Instance.OnClick.InvokeAsync());

        panel.WaitForAssertion(() => panel.Find("pre.message-body").TextContent.Length.ShouldBe(body.Length));
    }

    [Fact]
    public void MessageDetail_without_its_own_time_to_live_shows_the_entity_default_and_the_expiry_it_gives()
    {
        DetailReturns(Detail(BinaryData.FromString("x")) with
        {
            TimeToLive = TimeSpan.MaxValue,
            ExpiresAt = DateTimeOffset.MaxValue
        });
        Entities.GetDefaultTimeToLiveAsync(Queue, Arg.Any<CancellationToken>()).Returns(TimeSpan.FromMinutes(30));

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        panel.WaitForAssertion(() =>
        {
            Properties(panel).ShouldContain(("Expires", "2026-12-01 10:30:00.000 UTC (entity default)"));
            Properties(panel)
                .ShouldContain(("Time to live", "Not set on the message; the entity default 00:30:00 applies"));
            panel.Markup.ShouldNotContain("Never");
        });
    }

    [Fact]
    public void MessageDetail_without_its_own_time_to_live_names_the_entity_default_when_it_cannot_be_read()
    {
        DetailReturns(Detail(BinaryData.FromString("x")) with
        {
            TimeToLive = TimeSpan.MaxValue,
            ExpiresAt = DateTimeOffset.MaxValue
        });
        Entities.GetDefaultTimeToLiveAsync(Queue, Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("Connection refused"));

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        panel.WaitForAssertion(() =>
        {
            Properties(panel).ShouldContain(("Expires", "By the entity's default time to live"));
            Properties(panel).ShouldContain(("Time to live", "Not set on the message; the entity's default applies"));
        });
    }

    [Fact]
    public void MessageDetail_with_its_own_time_to_live_shows_it()
    {
        DetailReturns(Detail(BinaryData.FromString("x")));

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        panel.WaitForAssertion(() =>
        {
            Properties(panel).ShouldContain(("Expires", "2026-12-01 11:00:00.000 UTC"));
            Properties(panel).ShouldContain(("Time to live", "01:00:00"));
        });
    }

    [Fact]
    public void MessageDetail_of_a_message_that_is_gone_says_so()
    {
        Messages.GetDetailAsync(Queue, SubQueueKind.Main, 42, Arg.Any<CancellationToken>())
            .Returns((MessageDetail?) null);

        IRenderedComponent<MessageDetailPanel> panel = RenderPanel();

        panel.WaitForAssertion(() => panel.Markup.ShouldContain("The message is no longer there"));
    }

    private IRenderedComponent<MessageDetailPanel> RenderPanel(SubQueueKind subQueue = SubQueueKind.Main)
    {
        return Render<MessageDetailPanel>(parameters => parameters
            .Add(component => component.Entity, Queue)
            .Add(component => component.SubQueue, subQueue)
            .Add(component => component.SequenceNumber, 42L));
    }

    private void DetailReturns(MessageDetail detail)
    {
        Messages.GetDetailAsync(Queue, Arg.Any<SubQueueKind>(), 42, Arg.Any<CancellationToken>()).Returns(detail);
    }

    private static IReadOnlyList<(string, string)> Properties(IRenderedComponent<MessageDetailPanel> panel)
    {
        return panel.FindAll("dl.properties dt")
            .Select(term => (term.TextContent.Trim(), term.NextElementSibling!.TextContent.Trim()))
            .ToArray();
    }

    private static MessageDetail Detail(BinaryData body)
    {
        DateTimeOffset enqueued = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        return new MessageDetail
        {
            SequenceNumber = 42,
            MessageId = "message-42",
            State = "Active",
            DeliveryCount = 0,
            EnqueuedTime = enqueued,
            ScheduledEnqueueTime = default,
            ExpiresAt = enqueued.AddHours(1),
            TimeToLive = TimeSpan.FromHours(1),
            ContentType = "application/json",
            CorrelationId = null,
            SessionId = null,
            PartitionKey = null,
            ReplyTo = null,
            To = null,
            Subject = "order-created",
            Body = body,
            ApplicationProperties = new Dictionary<string, string>(),
            DeadLetterReason = null,
            DeadLetterErrorDescription = null,
            DeadLetterSource = null
        };
    }
}
