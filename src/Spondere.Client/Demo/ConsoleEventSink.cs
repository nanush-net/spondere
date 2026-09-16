using System.Text.Json;
using Spondere.Core.Events;

namespace Spondere.Client.Demo;

// Console mirror over the event store: append persists first with the
// authoritative seq, then the persisted line prints - console text is the
// persisted stream text, same serialization settings.
internal sealed class ConsoleEventSink : IEventSink
{
    private readonly IEventStore _store;
    private readonly string _streamId;

    public ConsoleEventSink(IEventStore store, string streamId)
    {
        _store = store;
        _streamId = streamId;
    }

    public async ValueTask<EventEnvelope> AppendAsync(EventEnvelope envelope, CancellationToken cancellationToken)
    {
        EventEnvelope persisted = await _store.AppendAsync(_streamId, envelope, cancellationToken);
        Console.WriteLine(JsonSerializer.Serialize(persisted, EventStreamJson.Options));
        return persisted;
    }
}