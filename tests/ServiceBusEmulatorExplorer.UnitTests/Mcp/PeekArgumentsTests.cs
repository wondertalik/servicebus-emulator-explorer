using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ServiceBusEmulatorExplorer.Mcp;
using ServiceBusEmulatorExplorer.Mcp.Models;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Mcp;

public sealed class PeekArgumentsTests(ITestContextAccessor testContextAccessor)
{
    private readonly IMessageService _messages = Substitute.For<IMessageService>();

    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Theory]
    [InlineData(null, SubQueueKind.Main)]
    [InlineData("active", SubQueueKind.Main)]
    [InlineData(" Dead-Letter ", SubQueueKind.DeadLetter)]
    public void PeekMessages_subQueue_accepts_active_and_dead_letter(string? value, SubQueueKind expected)
    {
        ToolArguments.SubQueue(value).ShouldBe(expected);
    }

    [Theory]
    [InlineData("deadletter")]
    [InlineData("main")]
    [InlineData("")]
    public void PeekMessages_subQueue_refuses_anything_else(string value)
    {
        Should.Throw<ToolArgumentException>(() => ToolArguments.SubQueue(value)).Argument.ShouldBe("subQueue");
    }

    [Theory]
    [InlineData(null, 10)]
    [InlineData(1, 1)]
    [InlineData(100, 100)]
    public void PeekMessages_maxCount_defaults_and_limits(int? value, int expected)
    {
        ToolArguments.Range("maxCount", value, 1, 100, 10).ShouldBe(expected);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    [InlineData(-5)]
    public void PeekMessages_maxCount_out_of_range_names_it(int value)
    {
        ToolArgumentException exception =
            Should.Throw<ToolArgumentException>(() => ToolArguments.Range("maxCount", value, 1, 100, 10));

        exception.Message.ShouldBe("maxCount must be between 1 and 100.");
    }

    [Fact]
    public void PeekMessages_fromSequenceNumber_must_not_be_negative()
    {
        ToolArguments.SequenceNumber("fromSequenceNumber", null).ShouldBeNull();
        ToolArguments.SequenceNumber("fromSequenceNumber", 0).ShouldBe(0);
        Should.Throw<ToolArgumentException>(() => ToolArguments.SequenceNumber("fromSequenceNumber", -1))
            .Message.ShouldBe("fromSequenceNumber must not be negative.");
    }

    [Fact]
    public void Tool_results_name_entities_with_their_kind()
    {
        ToolArguments.Describe(EntityAddress.ForQueue("orders")).ShouldBe("queue orders");
        ToolArguments.Describe(EntityAddress.ForSubscription("events", "all"))
            .ShouldBe("topic events subscription all");
    }

    [Fact]
    public async Task PeekMessages_peeks_one_more_than_asked_to_find_the_next_page()
    {
        EntityAddress queue = EntityAddress.ForQueue("orders");
        _messages.PeekDetailsAsync(queue, SubQueueKind.Main, null, 3, Arg.Any<CancellationToken>())
            .Returns([Detail(5), Detail(6), Detail(9)]);

        PeekResult result = await Tools().PeekMessagesAsync(queue: "orders", maxCount: 2,
            cancellationToken: CancellationToken);

        result.Messages.Select(message => message.SequenceNumber).ShouldBe([5L, 6L]);
        result.NextSequenceNumber.ShouldBe(9);
    }

    [Fact]
    public async Task PeekMessages_last_page_has_no_next_sequence_number()
    {
        EntityAddress dead = EntityAddress.ForSubscription("events", "all");
        _messages.PeekDetailsAsync(dead, SubQueueKind.DeadLetter, 7, 11, Arg.Any<CancellationToken>())
            .Returns([Detail(7)]);

        PeekResult result = await Tools().PeekMessagesAsync(topic: "events", subscription: "all",
            subQueue: "dead-letter", fromSequenceNumber: 7, cancellationToken: CancellationToken);

        result.Entity.ShouldBe("topic events subscription all");
        result.SubQueue.ShouldBe("dead-letter");
        result.Messages.ShouldHaveSingleItem();
        result.NextSequenceNumber.ShouldBeNull();
    }

    [Fact]
    public async Task PeekMessages_validates_arguments_before_calling_the_service()
    {
        await Should.ThrowAsync<ToolArgumentException>(() =>
            Tools().PeekMessagesAsync(queue: "orders", maxBodyBytes: 0, cancellationToken: CancellationToken));

        await _messages.DidNotReceive().PeekDetailsAsync(Arg.Any<EntityAddress>(), Arg.Any<SubQueueKind>(),
            Arg.Any<long?>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    private MessageTools Tools()
    {
        return new MessageTools(_messages, NullLogger<MessageTools>.Instance);
    }

    private static MessageDetail Detail(long sequenceNumber)
    {
        return new MessageDetail
        {
            SequenceNumber = sequenceNumber,
            MessageId = $"m-{sequenceNumber}",
            State = "Active",
            DeliveryCount = 0,
            EnqueuedTime = DateTimeOffset.UnixEpoch,
            ScheduledEnqueueTime = DateTimeOffset.MinValue,
            ExpiresAt = DateTimeOffset.MaxValue,
            TimeToLive = TimeSpan.FromHours(1),
            ContentType = null,
            CorrelationId = null,
            SessionId = null,
            PartitionKey = null,
            ReplyTo = null,
            To = null,
            Subject = null,
            Body = BinaryData.FromString("x"),
            ApplicationProperties = new Dictionary<string, string>(),
            DeadLetterReason = null,
            DeadLetterErrorDescription = null,
            DeadLetterSource = null
        };
    }
}
