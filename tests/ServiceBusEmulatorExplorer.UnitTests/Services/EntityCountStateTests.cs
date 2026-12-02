using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ServiceBusEmulatorExplorer.Models;
using ServiceBusEmulatorExplorer.Services;

namespace ServiceBusEmulatorExplorer.UnitTests.Services;

public sealed class EntityCountStateTests(ITestContextAccessor testContextAccessor) : IDisposable
{
    private readonly IEntityService _entities = Substitute.For<IEntityService>();

    private readonly List<EntityCountState> _states = [];

    private CancellationToken CancellationToken => testContextAccessor.Current.CancellationToken;

    [Fact]
    public void Counts_are_unknown_at_first()
    {
        EntityCountState state = NewState();

        state.Queues.ShouldBeNull();
        state.Topics.ShouldBeNull();
    }

    [Fact]
    public async Task Reading_the_queues_sets_the_queue_count_and_raises_changed()
    {
        EntityCountState state = NewState();
        _entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Queue("orders"), Queue("invoices")]);
        int changes = 0;
        state.Changed += () => changes++;

        IReadOnlyList<QueueSummary> queues = await state.GetQueuesAsync(CancellationToken);

        queues.Count.ShouldBe(2);
        state.Queues.ShouldBe(2);
        changes.ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_read_makes_the_count_unknown_again_and_passes_the_error_on()
    {
        EntityCountState state = NewState();
        _entities.GetTopicsAsync(Arg.Any<CancellationToken>()).Returns([Topic("events")], []);
        await state.GetTopicsAsync(CancellationToken);
        _entities.GetTopicsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("refused"));

        await Should.ThrowAsync<HttpRequestException>(() => state.GetTopicsAsync(CancellationToken));

        state.Topics.ShouldBeNull();
    }

    [Fact]
    public async Task A_read_while_one_is_running_shares_it_instead_of_calling_the_admin_api_again()
    {
        EntityCountState state = NewState();
        TaskCompletionSource<IReadOnlyList<QueueSummary>> reading = new();
        _entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns(reading.Task);

        Task<IReadOnlyList<QueueSummary>> first = state.GetQueuesAsync(CancellationToken);
        Task<IReadOnlyList<QueueSummary>> second = state.GetQueuesAsync(CancellationToken);
        reading.SetResult([Queue("orders")]);

        (await first).ShouldBe(await second);
        await _entities.Received(1).GetQueuesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Load_if_unknown_reads_both_once_and_then_not_again()
    {
        EntityCountState state = NewState();
        _entities.GetQueuesAsync(Arg.Any<CancellationToken>()).Returns([Queue("orders")]);
        _entities.GetTopicsAsync(Arg.Any<CancellationToken>()).Returns([Topic("events"), Topic("audit")]);

        await state.LoadIfUnknownAsync(true, true, CancellationToken);
        await state.LoadIfUnknownAsync(true, true, CancellationToken);

        state.Queues.ShouldBe(1);
        state.Topics.ShouldBe(2);
        await _entities.Received(1).GetQueuesAsync(Arg.Any<CancellationToken>());
        await _entities.Received(1).GetTopicsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Load_if_unknown_swallows_an_unreachable_emulator()
    {
        EntityCountState state = NewState();
        _entities.GetQueuesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("refused"));
        _entities.GetTopicsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("refused"));

        await state.LoadIfUnknownAsync(true, true, CancellationToken);

        state.Queues.ShouldBeNull();
        state.Topics.ShouldBeNull();
    }

    [Fact]
    public async Task Load_if_unknown_leaves_out_what_the_caller_does_not_ask_for()
    {
        EntityCountState state = NewState();
        _entities.GetTopicsAsync(Arg.Any<CancellationToken>()).Returns([Topic("events")]);

        await state.LoadIfUnknownAsync(false, true, CancellationToken);

        state.Topics.ShouldBe(1);
        await _entities.DidNotReceive().GetQueuesAsync(Arg.Any<CancellationToken>());
    }

    public void Dispose()
    {
        _states.ForEach(state => state.Dispose());
    }

    private EntityCountState NewState()
    {
        EntityCountState state = new(_entities, NullLogger<EntityCountState>.Instance);
        _states.Add(state);
        return state;
    }

    private static QueueSummary Queue(string name)
    {
        return new QueueSummary(name, "Active", 1024, false);
    }

    private static TopicSummary Topic(string name)
    {
        return new TopicSummary(name, "Active", 1024, 1);
    }
}
