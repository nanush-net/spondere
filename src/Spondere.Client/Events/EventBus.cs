using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;

namespace Spondere.Client.Events;

/// <summary>Appends a stream's events to the server and fans them out to subscribers.</summary>
/// <remarks>
/// One object, two views: the engine appends through the sink, and projections subscribe through the bus. The
/// event is persisted first, so a subscriber is notified only after the server confirmed the append and
/// assigned the sequence number.
/// Subscribers are added and removed during activation and deactivation, not during notification, so
/// notification reads the subscriber list without locking. That assumption breaks if a handler subscribes or
/// unsubscribes from inside a callback.
/// </remarks>
internal sealed class EventBus : IEventBus
{
    private readonly IEventStreamStore _store;
    private readonly string _eventStreamId;
    private readonly ILogger<EventBus> _logger;
    private readonly List<Action<string, EventEnvelope>> _subscribers = [];

    internal EventBus(IEventStreamStore store, string eventStreamId, ILogger<EventBus> logger)
    {
        _store = store;
        _eventStreamId = eventStreamId;
        _logger = logger;
    }

    /// <summary>Appends one event and notifies every subscriber.</summary>
    /// <param name="envelope">The event to append.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>The appended event, carrying the sequence number the store assigned. Never null.</returns>
    public async ValueTask<EventEnvelope> AppendAsync(EventEnvelope envelope, CancellationToken cancellationToken)
    {
        EventEnvelope persisted = await _store.AppendAsync(_eventStreamId, envelope, cancellationToken);

        foreach (Action<string, EventEnvelope> handler in _subscribers)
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

    /// <summary>Subscribes to the stream's appended events.</summary>
    /// <param name="handler">Handler called with the stream id and the appended envelope.</param>
    /// <returns>A subscription. Dispose it to unsubscribe. Never null.</returns>
    public IDisposable Subscribe(Action<string, EventEnvelope> handler)
    {
        _subscribers.Add(handler);

        return new Subscription(_subscribers, handler);
    }

    private sealed class Subscription(List<Action<string, EventEnvelope>> subscribers, Action<string, EventEnvelope> handler) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;

            subscribers.Remove(handler);
            _disposed = true;
        }
    }
}
