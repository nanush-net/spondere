using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;

namespace Spondere.Client.Events;

/// <summary>Holds one event bus per stream.</summary>
/// <remarks>
/// A projection receives a bus as the append-only sink, and subscribes through the same object.
/// Buses are created on first request and cached. Concurrent first callers get the same instance:
/// the lookup and creation are one atomic step, and a discarded factory product is never published.
/// </remarks>
internal sealed class EventBusRegistry
{
    private readonly IEventStreamStore _store;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ConcurrentDictionary<string, EventBus> _buses = new();

    internal EventBusRegistry(IEventStreamStore store, ILoggerFactory loggerFactory)
    {
        _store = store;
        _loggerFactory = loggerFactory;
    }

    /// <summary>Gets the bus for a stream, creating it when it does not exist.</summary>
    /// <remarks>Concurrent first callers for the same stream receive the same bus. The creation factory must stay free of side effects beyond constructing the bus.</remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <returns>The stream's bus. Never null.</returns>
    internal IEventBus GetOrCreate(string eventStreamId)
    {
        return _buses.GetOrAdd(eventStreamId, id => new EventBus(_store, id, _loggerFactory.CreateLogger<EventBus>()));
    }

    /// <summary>Subscribes one handler to several streams.</summary>
    /// <param name="eventStreamIds">Ids of the streams to subscribe to.</param>
    /// <param name="handler">Handler called with the stream id and the appended envelope.</param>
    /// <returns>One subscription covering every stream. Dispose it to unsubscribe from all. Never null.</returns>
    internal IDisposable SubscribeMultiple(string[] eventStreamIds, Action<string, EventEnvelope> handler)
    {
        List<IDisposable> subscriptions = new(eventStreamIds.Length);
        foreach (string eventStreamId in eventStreamIds)
            subscriptions.Add(GetOrCreate(eventStreamId).Subscribe(handler));

        return new CompositeSubscription(subscriptions);
    }

    /// <summary>Subscribes one handler to every stream of an instance.</summary>
    /// <remarks>Not built: instance-level subscription with live-join is a future direction.</remarks>
    /// <param name="instanceId">Id of the instance.</param>
    /// <param name="handler">Handler called with the stream id and the appended envelope.</param>
    /// <returns>One subscription covering the instance's streams.</returns>
    /// <exception cref="NotImplementedException">Instance-level subscription is not built.</exception>
    internal IDisposable SubscribeInstance(string instanceId, Action<string, EventEnvelope> handler)
    {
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
