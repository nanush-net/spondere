using System.Text.Json;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Demo;

// Console mirror over the event stream store: append persists first with the
// authoritative seq, then the persisted line prints - console text is the
// persisted stream text, same serialization settings.
internal sealed class ConsoleEventSink : IEventSink
{
    private readonly IEventStreamStore _store;
    private readonly string _eventStreamId;

    public ConsoleEventSink(IEventStreamStore store, string eventStreamId)
    {
        _store = store;
        _eventStreamId = eventStreamId;
    }

    public async ValueTask<EventEnvelope> AppendAsync(EventEnvelope envelope, CancellationToken cancellationToken)
    {
        EventEnvelope persisted = await _store.AppendAsync(_eventStreamId, envelope, cancellationToken);
        Console.WriteLine(JsonSerializer.Serialize(persisted, SpondereJson.Options));
        return persisted;
    }
}