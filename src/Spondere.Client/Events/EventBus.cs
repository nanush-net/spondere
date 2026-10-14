using Spondere.Abstractions.Events;
using Spondere.Core.Events;

namespace Spondere.Client.Events;

// Per-stream event fan-out. Implements IEventSink for the engine (append to
// server store, get seq back) and IEventBus for projections (notify subscribers
// after server confirmation). Server-first preserved (D-ES-012). (D-ES-025)
internal sealed class EventBus : IEventBus
{
    private readonly IEventStreamStore _store;
    private readonly string _eventStreamId;
    private readonly List<Action<string, EventEnvelope>> _subscribers = [];

    internal EventBus(IEventStreamStore store, string eventStreamId)
    {
        _store = store;
        _eventStreamId = eventStreamId;
    }

    public async ValueTask<EventEnvelope> AppendAsync(EventEnvelope envelope, CancellationToken cancellationToken)
    {
        EventEnvelope persisted = await _store.AppendAsync(_eventStreamId, envelope, cancellationToken);

        // No lock + snapshot: subscribers are added/removed only during activate/deactivate,
        // not during notification. Revisit if a handler ever subscribes/unsubscribes inside a callback.
        foreach (Action<string, EventEnvelope> handler in _subscribers)
            handler(_eventStreamId, persisted);

        return persisted;
    }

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