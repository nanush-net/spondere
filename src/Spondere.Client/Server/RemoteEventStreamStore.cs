using System.Text.Json;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Server;

// IEventStreamStore backed by the Spondere server over HTTP. Calls ServerTransport
// and deserializes EventEnvelope from the response. The engine's IEventSink
// seam is unchanged - ConsoleEventSink wraps this the same way it wrapped
// the local store.
internal sealed class RemoteEventStreamStore : IEventStreamStore
{
    private readonly ServerTransport _transport;

    internal RemoteEventStreamStore(ServerTransport transport)
    {
        _transport = transport;
    }

    public async ValueTask<EventEnvelope> AppendAsync(string eventStreamId, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(envelope, SpondereJson.Options);
        string path = $"/streams/{eventStreamId}/append";

        string response = await _transport.PostAsync(path, body, cancellationToken);

        return JsonSerializer.Deserialize<EventEnvelope>(response, SpondereJson.Options)!;
    }

    public async ValueTask<IReadOnlyList<string>> ReadAfterAsync(string eventStreamId, long seq, CancellationToken cancellationToken)
    {
        string path = $"/streams/{eventStreamId}/read-after/{seq}";
        string response = await _transport.GetAsync(path, cancellationToken);

        return JsonSerializer.Deserialize<List<string>>(response, SpondereJson.Options)!;
    }

    public async ValueTask<IReadOnlyList<string>> ReadAllAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        string path = $"/streams/{eventStreamId}/read-all";
        string response = await _transport.GetAsync(path, cancellationToken);

        return JsonSerializer.Deserialize<List<string>>(response, SpondereJson.Options)!;
    }
}