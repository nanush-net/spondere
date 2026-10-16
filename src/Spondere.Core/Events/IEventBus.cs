using Spondere.Abstractions.Events;

namespace Spondere.Core.Events;

/// <summary>An event sink that also notifies subscribers.</summary>
/// <remarks>
/// One object, two views: the engine sees the append-only sink, and projections see the bus that can be
/// subscribed to. The bus belongs to one stream and knows its identity, so a handler receives the stream
/// id alongside the envelope.
/// </remarks>
public interface IEventBus : IEventSink
{
    /// <summary>Subscribes to the stream's appended events.</summary>
    /// <param name="handler">Handler called with the stream id and the appended envelope.</param>
    /// <returns>A subscription. Dispose it to unsubscribe. Never null.</returns>
    IDisposable Subscribe(Action<string, EventEnvelope> handler);
}
