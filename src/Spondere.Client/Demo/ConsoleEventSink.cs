using System.Text.Json;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Demo;

/// <summary>Appends events to a stream and mirrors each one to the console.</summary>
/// <remarks>
/// The event is persisted first, with its authoritative sequence number, and the persisted line is then
/// printed. The console text is therefore the persisted stream text, serialized with the same settings.
/// </remarks>
internal sealed class ConsoleEventSink : IEventSink
{
    private readonly IEventStreamStore _store;
    private readonly string _eventStreamId;

    public ConsoleEventSink(IEventStreamStore store, string eventStreamId)
    {
        _store = store;
        _eventStreamId = eventStreamId;
    }

    /// <summary>Appends one event and prints the persisted line.</summary>
    /// <param name="envelope">The event to append.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>The appended event, carrying the sequence number the store assigned. Never null.</returns>
    public async ValueTask<EventEnvelope> AppendAsync(EventEnvelope envelope, CancellationToken cancellationToken)
    {
        EventEnvelope persisted = await _store.AppendAsync(_eventStreamId, envelope, cancellationToken);
        Console.WriteLine(JsonSerializer.Serialize(persisted, SpondereJson.Options));
        return persisted;
    }
}
