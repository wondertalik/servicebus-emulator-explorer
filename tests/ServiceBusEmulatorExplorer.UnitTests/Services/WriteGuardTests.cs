using Microsoft.Extensions.Options;
using NSubstitute;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class WriteGuardTests(ITestContextAccessor testContextAccessor)
{
    private readonly IEntityService _entities = Substitute.For<IEntityService>();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void WriteGuard_refuses_a_missing_dead_letter_reason(string? reason)
    {
        Refusal(() => WriteGuard.ValidateDeadLetterText(reason, null)).ShouldBe(WriteRefusal.InvalidDeadLetterReason);
    }

    [Fact]
    public void WriteGuard_accepts_a_dead_letter_reason_and_description_of_4096_characters_and_no_more()
    {
        string atLimit = new('x', WriteGuard.MaxDeadLetterTextLength);
        string over = atLimit + "x";

        Should.NotThrow(() => WriteGuard.ValidateDeadLetterText(atLimit, atLimit));
        Should.NotThrow(() => WriteGuard.ValidateDeadLetterText(WriteGuard.DefaultDeadLetterReason, null));
        Refusal(() => WriteGuard.ValidateDeadLetterText(over, null)).ShouldBe(WriteRefusal.InvalidDeadLetterReason);
        Refusal(() => WriteGuard.ValidateDeadLetterText("reason", over))
            .ShouldBe(WriteRefusal.InvalidDeadLetterReason);
    }

    [Fact]
    public void WriteGuard_names_the_field_and_the_limit_of_a_dead_letter_text_but_not_its_value()
    {
        string over = "secret-" + new string('x', WriteGuard.MaxDeadLetterTextLength);

        WriteRefusedException reason =
            Should.Throw<WriteRefusedException>(() => WriteGuard.ValidateDeadLetterText(over, null));
        WriteRefusedException description =
            Should.Throw<WriteRefusedException>(() => WriteGuard.ValidateDeadLetterText("reason", over));

        reason.Message.ShouldBe("The dead-letter reason is 4103 characters; at most 4096 are allowed.");
        description.Message.ShouldBe("The dead-letter description is 4103 characters; at most 4096 are allowed.");
    }

    [Fact]
    public void WriteGuard_counts_the_256_KB_limit_in_utf8_bytes_not_characters()
    {
        OutgoingMessage fits = new() { Body = new string('x', WriteGuard.MaxMessageBytes - 10), ContentType = null };
        OutgoingMessage tooLarge = new() { Body = new string('é', 131_073), ContentType = null };

        WriteGuard.EncodedSize(tooLarge).ShouldBe(262_146);
        Should.NotThrow(() => WriteGuard.Validate(fits));
        Refusal(() => WriteGuard.Validate(tooLarge)).ShouldBe(WriteRefusal.TooLarge);
    }

    [Fact]
    public void WriteGuard_counts_reply_to_to_and_reply_to_session_id_towards_the_limit()
    {
        OutgoingMessage message = new()
        {
            Body = "", ContentType = null, ReplyTo = "replies", To = "billing", ReplyToSessionId = "reply-1"
        };

        WriteGuard.EncodedSize(message).ShouldBe("replies".Length + "billing".Length + "reply-1".Length);
    }

    [Fact]
    public void WriteGuard_counts_typed_property_values_as_their_text()
    {
        OutgoingMessage message = new()
        {
            Body = "", ContentType = null,
            ApplicationProperties = new Dictionary<string, object> { ["n"] = 42L, ["ok"] = true }
        };

        WriteGuard.EncodedSize(message).ShouldBe("n42".Length + "oktrue".Length);
    }

    [Fact]
    public void WriteGuard_counts_properties_towards_the_limit()
    {
        OutgoingMessage message = new()
        {
            Body = new string('x', WriteGuard.MaxMessageBytes - 5),
            ContentType = null,
            ApplicationProperties = new Dictionary<string, object> { ["key"] = "value" }
        };

        Refusal(() => WriteGuard.Validate(message)).ShouldBe(WriteRefusal.TooLarge);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(3601)]
    public void WriteGuard_refuses_a_time_to_live_outside_the_emulator_range(int seconds)
    {
        OutgoingMessage message = new() { Body = "{}", TimeToLive = TimeSpan.FromSeconds(seconds) };

        Refusal(() => WriteGuard.Validate(message)).ShouldBe(WriteRefusal.InvalidTimeToLive);
    }

    [Fact]
    public void WriteGuard_accepts_a_time_to_live_of_exactly_one_hour()
    {
        Should.NotThrow(() =>
            WriteGuard.Validate(new OutgoingMessage { Body = "{}", TimeToLive = TimeSpan.FromHours(1) }));
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("application/json; charset=utf-8")]
    [InlineData("application/cloudevents+json")]
    public void WriteGuard_validates_the_body_as_json_for_json_content_types(string contentType)
    {
        Refusal(() => WriteGuard.Validate(new OutgoingMessage { Body = "{\"a\":", ContentType = contentType }))
            .ShouldBe(WriteRefusal.InvalidJson);
    }

    [Theory]
    [InlineData("text/plain")]
    [InlineData(null)]
    public void WriteGuard_leaves_other_bodies_alone(string? contentType)
    {
        Should.NotThrow(() => WriteGuard.Validate(new OutgoingMessage { Body = "{\"a\":", ContentType = contentType }));
    }

    [Fact]
    public async Task Dead_letter_guard_reads_the_properties_once_and_refuses_a_session_entity()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        EntityAddress orders = EntityAddress.ForQueue("orders");
        EntityAddress carts = EntityAddress.ForQueue("carts");
        EntityProperties plain = new()
        {
            Kind = EntityKind.Queue, Status = "Active", DefaultMessageTimeToLive = TimeSpan.FromHours(1),
            RequiresSession = false, ForwardDeadLetteredMessagesTo = "orders-failed"
        };
        _entities.GetPropertiesAsync(orders, Arg.Any<CancellationToken>()).Returns(plain);
        _entities.GetPropertiesAsync(carts, Arg.Any<CancellationToken>())
            .Returns(plain with { RequiresSession = true });
        WriteGuard guard = Guard(false);

        EntityProperties read = await guard.EnsureCanDeadLetterAsync(orders, "TestReason", null, cancellationToken);

        read.ForwardDeadLetteredMessagesTo.ShouldBe("orders-failed");
        (await RefusalAsync(() => guard.EnsureCanDeadLetterAsync(carts, "TestReason", null, cancellationToken)))
            .ShouldBe(WriteRefusal.SessionEntity);
        // An invalid text is refused before the emulator is asked anything.
        (await RefusalAsync(() => guard.EnsureCanDeadLetterAsync(carts, " ", null, cancellationToken)))
            .ShouldBe(WriteRefusal.InvalidDeadLetterReason);
        await _entities.Received(2).GetPropertiesAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>());
        await _entities.DidNotReceive().GetRequiresSessionAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(100, 60)]
    public void WriteGuard_accepts_a_receive_at_the_limits(int maxMessages, int waitSeconds)
    {
        Should.NotThrow(() => WriteGuard.ValidateReceiveOptions(Receive(maxMessages, waitSeconds)));
    }

    [Theory]
    [InlineData(0, 10, "number of messages")]
    [InlineData(101, 10, "number of messages")]
    [InlineData(1, 0, "wait")]
    [InlineData(1, 61, "wait")]
    public void WriteGuard_refuses_a_receive_outside_the_limits_and_names_the_argument(int maxMessages,
        int waitSeconds, string named)
    {
        WriteRefusedException refused = Should.Throw<WriteRefusedException>(() =>
            WriteGuard.ValidateReceiveOptions(Receive(maxMessages, waitSeconds)));

        refused.Reason.ShouldBe(WriteRefusal.InvalidReceiveOptions);
        refused.Message.ShouldContain(named);
    }

    [Fact]
    public void WriteGuard_counts_the_locked_messages_already_held_towards_the_limit_of_a_receive()
    {
        WriteGuard.ReceiveOptionsError(10, TimeSpan.FromSeconds(10), 90).ShouldBeNull();
        WriteGuard.ReceiveOptionsError(11, TimeSpan.FromSeconds(10), 90).ShouldNotBeNull().ShouldContain("at most 10");
        WriteGuard.ReceiveOptionsError(1, TimeSpan.FromSeconds(10), 100).ShouldNotBeNull()
            .ShouldContain("complete or abandon");
    }

    [Fact]
    public async Task Receive_guard_refuses_read_only_and_invalid_options_before_it_asks_the_emulator()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        EntityAddress carts = EntityAddress.ForQueue("carts");
        _entities.GetRequiresSessionAsync(carts, Arg.Any<CancellationToken>()).Returns(true);

        (await RefusalAsync(() => Guard(true).EnsureCanReceiveAsync(carts, Receive(1, 10), cancellationToken)))
            .ShouldBe(WriteRefusal.ReadOnly);
        (await RefusalAsync(() => Guard(false).EnsureCanReceiveAsync(carts, Receive(0, 10), cancellationToken)))
            .ShouldBe(WriteRefusal.InvalidReceiveOptions);
        await _entities.DidNotReceive().GetRequiresSessionAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>());
        (await RefusalAsync(() => Guard(false).EnsureCanReceiveAsync(carts, Receive(1, 10), cancellationToken)))
            .ShouldBe(WriteRefusal.SessionEntity);
    }

    private static ReceiveOptions Receive(int maxMessages, int waitSeconds)
    {
        return new ReceiveOptions
        {
            Mode = ReceiveKind.PeekLock, MaxMessages = maxMessages, MaxWait = TimeSpan.FromSeconds(waitSeconds)
        };
    }

    [Fact]
    public async Task WriteGuard_refuses_every_write_in_read_only_mode()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        WriteGuard guard = Guard(true);

        Refusal(guard.EnsureWritable).ShouldBe(WriteRefusal.ReadOnly);
        (await RefusalAsync(() => guard.EnsureCanReceiveAsync(EntityAddress.ForQueue("orders"), cancellationToken)))
            .ShouldBe(WriteRefusal.ReadOnly);
        (await RefusalAsync(() =>
                guard.EnsureCanSendAsync(SendTarget.Queue("orders"), new OutgoingMessage { Body = "{}" },
                    cancellationToken)))
            .ShouldBe(WriteRefusal.ReadOnly);
        await _entities.DidNotReceive().GetRequiresSessionAsync(Arg.Any<EntityAddress>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WriteGuard_refuses_receives_on_a_session_entity_and_sends_without_a_session_id()
    {
        CancellationToken cancellationToken = testContextAccessor.Current.CancellationToken;
        _entities.GetRequiresSessionAsync(EntityAddress.ForQueue("carts"), Arg.Any<CancellationToken>()).Returns(true);
        WriteGuard guard = Guard(false);

        (await RefusalAsync(() => guard.EnsureCanReceiveAsync(EntityAddress.ForQueue("carts"), cancellationToken)))
            .ShouldBe(WriteRefusal.SessionEntity);
        (await RefusalAsync(() =>
                guard.EnsureCanSendAsync(SendTarget.Queue("carts"), new OutgoingMessage { Body = "{}" },
                    cancellationToken)))
            .ShouldBe(WriteRefusal.SessionIdRequired);
        await guard.EnsureCanSendAsync(SendTarget.Queue("carts"),
            new OutgoingMessage { Body = "{}", SessionId = "cart-1" }, cancellationToken);
        await guard.EnsureCanSendAsync(SendTarget.Topic("carts"), new OutgoingMessage { Body = "{}" },
            cancellationToken);
    }

    private WriteGuard Guard(bool readOnly)
    {
        return new WriteGuard(
            Options.Create(TestOptions.Explorer(readOnly)),
            _entities);
    }

    private static WriteRefusal Refusal(Action action)
    {
        return Should.Throw<WriteRefusedException>(action).Reason;
    }

    private static async Task<WriteRefusal> RefusalAsync(Func<Task> action)
    {
        return (await Should.ThrowAsync<WriteRefusedException>(action)).Reason;
    }
}
