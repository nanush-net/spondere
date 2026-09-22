using Spondere.Core.Events;

namespace Spondere.Client.Events;

// Composition point for per-stream event buses. GetOrCreate returns an IEventBus
// (the engine receives it as IEventSink - the append-only seam). Internally holds
// IEventStore + one EventBus per stream. (D-ES-025)
internal sealed class EventBusRegistry
{
    private readonly IEventStore _store;
    private readonly Dictionary<string, EventBus> _buses = [];

    internal EventBusRegistry(IEventStore store)
    {
        _store = store;
    }

    // No lock: GetOrCreate is called during activate/deactivate, not concurrently.
    // Revisit if concurrent multi-projection activation arrives.
    internal IEventBus GetOrCreate(string streamId)
    {
        if (!_buses.TryGetValue(streamId, out EventBus? bus))
        {
            bus = new EventBus(_store, streamId);
            _buses[streamId] = bus;
        }

        return bus;
    }

    // Convenience for multi-stream projections: subscribe to multiple streams
    // with one handler. Returns a single subscription handle.
    internal IDisposable SubscribeMultiple(string[] streamIds, Action<string, EventEnvelope> handler)
    {
        List<IDisposable> subscriptions = new(streamIds.Length);
        foreach (string streamId in streamIds)
            subscriptions.Add(GetOrCreate(streamId).Subscribe(handler));

        return new CompositeSubscription(subscriptions);
    }

    // Future: subscribe to all streams of an instance, auto-subscribe new streams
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