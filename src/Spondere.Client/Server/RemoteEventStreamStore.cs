using System.Text.Json;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Server;

/// <summary>An event stream store backed by the server over HTTP.</summary>
/// <remarks>
/// Uses the shared transport and deserializes the event envelope from the response. The engine's sink seam is
/// unchanged: a console mirror wraps this the same way it wrapped a local store.
/// </remarks>
internal sealed class RemoteEventStreamStore : IEventStreamStore
{
    private readonly ServerTransport _transport;

    internal RemoteEventStreamStore(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <summary>Raised after the server confirms an append, with the persisted envelope.</summary>
    /// <remarks>The handler runs on the appending thread before the append returns.</remarks>
    internal event Action<string, EventEnvelope>? EventAppended;

    /// <summary>Appends one event to a stream.</summary>
    /// <param name="eventStreamId">Id of the stream to append to.</param>
    /// <param name="envelope">The event to append.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The appended event, carrying the sequence number the server assigned. Never null.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status.</exception>
    public async ValueTask<EventEnvelope> AppendAsync(string eventStreamId, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(envelope, SpondereJson.Options);
        string path = $"/streams/{eventStreamId}/append";

        string response = await _transport.PostAsync(path, body, cancellationToken);

        EventEnvelope persisted = JsonSerializer.Deserialize<EventEnvelope>(response, SpondereJson.Options)!;

        EventAppended?.Invoke(eventStreamId, persisted);

        return persisted;
    }

    /// <summary>Reads a stream's events after a sequence number.</summary>
    /// <param name="eventStreamId">Id of the stream to read.</param>
    /// <param name="seq">Sequence number to read after.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The serialized events after the sequence number. Empty when none follow. Never null.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status.</exception>
    public async ValueTask<IReadOnlyList<string>> ReadAfterAsync(string eventStreamId, long seq, CancellationToken cancellationToken)
    {
        string path = $"/streams/{eventStreamId}/read-after/{seq}";
        string response = await _transport.GetAsync(path, cancellationToken);

        return JsonSerializer.Deserialize<List<string>>(response, SpondereJson.Options)!;
    }

    /// <summary>Reads every event of a stream.</summary>
    /// <param name="eventStreamId">Id of the stream to read.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The stream's serialized events, in append order. Empty when the stream holds none. Never null.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status.</exception>
    public async ValueTask<IReadOnlyList<string>> ReadAllAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        string path = $"/streams/{eventStreamId}/read-all";
        string response = await _transport.GetAsync(path, cancellationToken);

        return JsonSerializer.Deserialize<List<string>>(response, SpondereJson.Options)!;
    }

    /// <summary>Reads the last event of a stream.</summary>
    /// <param name="eventStreamId">Id of the stream to read.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The last serialized event line, or null when the tape is empty or does not exist.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status.</exception>
    public async ValueTask<string?> ReadLastAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        string path = $"/streams/{eventStreamId}/read-last";
        string response = await _transport.GetAsync(path, cancellationToken);

        return JsonSerializer.Deserialize<string?>(response, SpondereJson.Options);
    }
}
