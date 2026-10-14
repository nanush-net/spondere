using Spondere.Abstractions.Events;

namespace Spondere.Core.Events;

// Extends IEventSink with subscriber notification. The engine sees IEventSink
// (append only); projections see IEventBus (subscribe). One object, two views.
// Subscribers receive (eventStreamId, envelope) - the bus is per-stream and
// knows its identity. stream_id stays implicit in the envelope (D-ES-006).
// (D-ES-025)
public interface IEventBus : IEventSink
{
    IDisposable Subscribe(Action<string, EventEnvelope> handler);
}