using ServiceBusEmulatorExplorer.Models;

namespace ServiceBusEmulatorExplorer.Services;

/// <summary>
/// The queue and topic counts the navigation bar shows, one per browser tab. The list pages read their entities
/// through it, so the bar never needs a second admin call for what a page has just read.
/// </summary>
public sealed class EntityCountState : IDisposable
{
    private readonly CancellationTokenSource _disposed = new();

    private readonly ILogger<EntityCountState> _logger;

    private readonly SharedRead<QueueSummary> _queues;

    private readonly SharedRead<TopicSummary> _topics;

    public EntityCountState(IEntityService entities, ILogger<EntityCountState> logger)
    {
        _logger = logger;
        _queues = new SharedRead<QueueSummary>(entities.GetQueuesAsync, OnRead);
        _topics = new SharedRead<TopicSummary>(entities.GetTopicsAsync, OnRead);
    }

    /// <summary>
    /// Number of queues, or null while unknown or after a failed read.
    /// </summary>
    public int? Queues => _queues.Count;

    /// <summary>
    /// Number of topics, or null while unknown or after a failed read.
    /// </summary>
    public int? Topics => _topics.Count;

    public event Action? Changed;

    /// <summary>
    /// Reads the queues and keeps their count; a caller arriving while a read runs shares that read.
    /// </summary>
    public Task<IReadOnlyList<QueueSummary>> GetQueuesAsync(CancellationToken cancellationToken)
    {
        return _queues.ReadAsync(_disposed.Token).WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Reads the topics and keeps their count; a caller arriving while a read runs shares that read.
    /// </summary>
    public Task<IReadOnlyList<TopicSummary>> GetTopicsAsync(CancellationToken cancellationToken)
    {
        return _topics.ReadAsync(_disposed.Token).WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Reads the counts asked for that are still unknown; a failure leaves them unknown and is not passed on.
    /// </summary>
    public async Task LoadIfUnknownAsync(bool queues, bool topics, CancellationToken cancellationToken)
    {
        Task queuesRead = queues && Queues is null ? GetQueuesAsync(cancellationToken) : Task.CompletedTask;
        Task topicsRead = topics && Topics is null ? GetTopicsAsync(cancellationToken) : Task.CompletedTask;
        try
        {
            await Task.WhenAll(queuesRead, topicsRead);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogDebug(exception, "Reading the entity counts failed");
        }
    }

    public void Dispose()
    {
        _disposed.Cancel();
        _disposed.Dispose();
    }

    private void OnRead()
    {
        Changed?.Invoke();
    }

    /// <summary>
    /// One admin read at a time: callers arriving while it runs get the same task.
    /// </summary>
    private sealed class SharedRead<T>(Func<CancellationToken, Task<IReadOnlyList<T>>> read, Action onRead)
    {
        private Task<IReadOnlyList<T>>? _running;

        public int? Count { get; private set; }

        public Task<IReadOnlyList<T>> ReadAsync(CancellationToken cancellationToken)
        {
            if (_running is not null)
            {
                return _running;
            }

            Task<IReadOnlyList<T>> reading = RunAsync(cancellationToken);
            if (!reading.IsCompleted)
            {
                _running = reading;
            }

            return reading;
        }

        private async Task<IReadOnlyList<T>> RunAsync(CancellationToken cancellationToken)
        {
            try
            {
                IReadOnlyList<T> items = await read(cancellationToken);
                Count = items.Count;
                return items;
            }
            catch
            {
                Count = null;
                throw;
            }
            finally
            {
                _running = null;
                onRead();
            }
        }
    }
}
