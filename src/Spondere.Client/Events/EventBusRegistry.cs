using Spondere.Abstractions.Events;
using Spondere.Core.Events;

namespace Spondere.Client.Events;

// Composition point for per-stream event buses. GetOrCreate returns an IEventBus
// (the engine receives it as IEventSink - the append-only seam). Internally holds
// IEventStreamStore + one EventBus per event stream. (D-ES-025)
internal sealed class EventBusRegistry
{
    private readonly IEventStreamStore _store;
    private readonly Dictionary<string, EventBus> _buses = [];

    internal EventBusRegistry(IEventStreamStore store)
    {
        _store = store;
    }

    // No lock: GetOrCreate is called during activate/deactivate, not concurrently.
    // Revisit if concurrent multi-projection activation arrives.
    internal IEventBus GetOrCreate(string eventStreamId)
    {
        if (!_buses.TryGetValue(eventStreamId, out EventBus? bus))
        {
            bus = new EventBus(_store, eventStreamId);
            _buses[eventStreamId] = bus;
        }

        return bus;
    }

    // Convenience for multi-stream projections: subscribe to multiple event streams
    // with one handler. Returns a single subscription handle.
    internal IDisposable SubscribeMultiple(string[] eventStreamIds, Action<string, EventEnvelope> handler)
    {
        List<IDisposable> subscriptions = new(eventStreamIds.Length);
        foreach (string eventStreamId in eventStreamIds)
            subscriptions.Add(GetOrCreate(eventStreamId).Subscribe(handler));

        return new CompositeSubscription(subscriptions);
    }

    // Future: subscribe to all event streams of an instance, auto-subscribe new streams
    // as they are created (live-join). (D-ES-025)
    internal IDisposable SubscribeInstance(string instanceId, Action<string, EventEnvelope> handler)
    {
        // placeholder - instance-level subscription with live-join (D-ES-025 future)
        throw new NotImplementedException();
    }

    private sealed class CompositeSubscription(List<IDisposable> subscriptions) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;

            foreach (IDisposable subscription in subscriptions)
                subscription.Dispose();

            _disposed = true;
        }
    }
}