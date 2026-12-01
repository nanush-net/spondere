using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;

namespace Spondere.Client.Events;

/// <summary>Appends a stream's events to the server and fans them out to subscribers.</summary>
/// <remarks>
/// One object, two views: the engine appends through the sink, and projections subscribe through the bus. The
/// event is persisted first, so a subscriber is notified only after the server confirmed the append and
/// assigned the sequence number.
/// Appends are serialized per stream by a semaphore held across the store append, so subscribers are notified
/// in the order the server assigns sequence numbers. The semaphore deliberately spans the store await: the
/// hold is the ordering mechanism.
/// Subscribers are added and removed under a small lock; AppendAsync notifies a snapshot taken under that
/// lock, so a handler never observes a half-updated list and the lock is never held across a handler call.
/// </remarks>
internal sealed class EventBus : IEventBus
{
    private readonly IEventStreamStore _store;
    private readonly string _eventStreamId;
    private readonly ILogger<EventBus> _logger;
    private readonly SemaphoreSlim _appendSemaphore;
    private readonly object _subscribersLock = new();
    private readonly List<Action<string, EventEnvelope>> _subscribers = [];

    internal EventBus(IEventStreamStore store, string eventStreamId, ILogger<EventBus> logger)
    {
        _store = store;
        _eventStreamId = eventStreamId;
        _logger = logger;
        _appendSemaphore = new SemaphoreSlim(1, 1);
    }

    /// <summary>Appends one event and notifies every subscriber.</summary>
    /// <remarks>One append is in flight per bus at a time. Subscribers are notified after the store assigns the sequence number, in that order.</remarks>
    /// <param name="envelope">The event to append.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>The appended event, carrying the sequence number the store assigned. Never null.</returns>
    public async ValueTask<EventEnvelope> AppendAsync(EventEnvelope envelope, CancellationToken cancellationToken)
    {
        await _appendSemaphore.WaitAsync(cancellationToken);
        try
        {
            EventEnvelope persisted = await _store.AppendAsync(_eventStreamId, envelope, cancellationToken);

            Action<string, EventEnvelope>[] handlers = SnapshotSubscribers();
            foreach (Action<string, EventEnvelope> handler in handlers)
            {
                try
                {
                    handler(_eventStreamId, persisted);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Event subscriber threw while handling {EventType} on stream {EventStreamId}", persisted.Type, _eventStreamId);
                }
            }

            return persisted;
        }
        finally
        {
            _appendSemaphore.Release();
        }
    }

    /// <summary>Subscribes to the stream's appended events.</summary>
    /// <param name="handler">Handler called with the stream id and the appended envelope.</param>
    /// <returns>A subscription. Dispose it to unsubscribe. Never null.</returns>
    public IDisposable Subscribe(Action<string, EventEnvelope> handler)
    {
        lock (_subscribersLock)
            _subscribers.Add(handler);

        return new Subscription(_subscribersLock, _subscribers, handler);
    }

    private Action<string, EventEnvelope>[] SnapshotSubscribers()
    {
        lock (_subscribersLock)
            return _subscribers.ToArray();
    }

    private sealed class Subscription(object subscribersLock, List<Action<string, EventEnvelope>> subscribers, Action<string, EventEnvelope> handler) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;

            lock (subscribersLock)
                subscribers.Remove(handler);

            _disposed = true;
        }
    }
}
