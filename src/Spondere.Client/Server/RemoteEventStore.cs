using System.Text.Json;
using Spondere.Core.Events;

namespace Spondere.Client.Server;

// IEventStore backed by the Spondere server over HTTP. Calls ServerTransport
// and deserializes EventEnvelope from the response. The engine's IEventSink
// seam is unchanged - ConsoleEventSink wraps this the same way it wrapped
// the local store.
internal sealed class RemoteEventStore : IEventStore
{
    private readonly ServerTransport _transport;

    internal RemoteEventStore(ServerTransport transport)
    {
        _transport = transport;
    }

    public async ValueTask<EventEnvelope> AppendAsync(string streamId, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(envelope, EventStreamJson.Options);
        string path = $"/streams/{streamId}/append";

        string response = await _transport.PostAsync(path, body, cancellationToken);

        return JsonSerializer.Deserialize<EventEnvelope>(response, EventStreamJson.Options)!;
    }

    public async ValueTask<IReadOnlyList<string>> ReadAfterAsync(string streamId, long seq, CancellationToken cancellationToken)
    {
        string path = $"/streams/{streamId}/read-after/{seq}";
        string response = await _transport.GetAsync(path, cancellationToken);

        return JsonSerializer.Deserialize<List<string>>(response, EventStreamJson.Options)!;
    }

    public async ValueTask<IReadOnlyList<string>> ReadAllAsync(string streamId, CancellationToken cancellationToken)
    {
        string path = $"/streams/{streamId}/read-all";
        string response = await _transport.GetAsync(path, cancellationToken);

        return JsonSerializer.Deserialize<List<string>>(response, EventStreamJson.Options)!;
    }
}