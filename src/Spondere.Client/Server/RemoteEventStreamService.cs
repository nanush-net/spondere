using System.Text.Json;
using Spondere.Core;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Server;

/// <summary>Reaches the server's event stream service from the client.</summary>
/// <remarks>
/// Covers stream creation, which is a compound act on the server, along with metadata read and list. The append
/// and read paths go through the remote event stream store over the shared transport.
/// </remarks>
internal sealed class RemoteEventStreamService
{
    private readonly ServerTransport _transport;

    internal RemoteEventStreamService(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <summary>Creates a stream.</summary>
    /// <remarks>The server mints the id, persists the metadata entity, initializes the tape, and writes the stream-created event.</remarks>
    /// <param name="name">The stream's display name.</param>
    /// <param name="instanceRef">The instance the stream relates to, or null.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The created stream. Never null.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status.</exception>
    internal async Task<EventStream> CreateAsync(string name, string? instanceRef, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(new { name, instance_ref = instanceRef }, SpondereJson.Options);
        string response = await _transport.PostAsync("/streams", body, cancellationToken);
        return JsonSerializer.Deserialize<EventStream>(response, SpondereJson.Options)!;
    }

    /// <summary>Lists streams, optionally filtered by instance.</summary>
    /// <param name="instanceRef">Instance reference to filter by, or null to list every stream.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The matching streams. Empty when none match. Never null.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status.</exception>
    internal async Task<IReadOnlyList<EventStream>> ListAsync(string? instanceRef, CancellationToken cancellationToken)
    {
        string path = instanceRef is not null
            ? $"/streams?instance_ref={Uri.EscapeDataString(instanceRef)}"
            : "/streams";

        string response = await _transport.GetAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<EventStream>>(response, SpondereJson.Options)!;
    }

    /// <summary>Renames a stream.</summary>
    /// <remarks>The server mutates the metadata entity and preserves the instance reference.</remarks>
    /// <param name="eventStreamId">Id of the stream to rename.</param>
    /// <param name="name">The new display name.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The renamed stream, or null when the stream does not exist.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status other than not found.</exception>
    internal async Task<EventStream?> RenameAsync(string eventStreamId, string name, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(new { name }, SpondereJson.Options);
        string? response = await _transport.TryPostAsync($"/streams/{eventStreamId}/rename", body, cancellationToken);

        if (response is null)
            return null;

        return JsonSerializer.Deserialize<EventStream>(response, SpondereJson.Options);
    }

    /// <summary>Saves a stream's pane arrangement.</summary>
    /// <remarks>The server mutates the metadata entity and preserves its other fields.</remarks>
    /// <param name="eventStreamId">Id of the stream to update.</param>
    /// <param name="paneLayout">The arrangement as an opaque JSON string, or null to clear it.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The updated stream, or null when the stream does not exist.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status other than not found.</exception>
    internal async Task<EventStream?> UpdatePaneLayoutAsync(
        string eventStreamId,
        string? paneLayout,
        CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(new { pane_layout = paneLayout }, SpondereJson.Options);
        string? response = await _transport.TryPostAsync($"/streams/{eventStreamId}/layout", body, cancellationToken);

        if (response is null)
            return null;

        return JsonSerializer.Deserialize<EventStream>(response, SpondereJson.Options);
    }

    /// <summary>Reads a stream's metadata.</summary>
    /// <param name="eventStreamId">Id of the stream to read.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The stream, or null when it does not exist.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status other than not found.</exception>
    internal async Task<EventStream?> ReadAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        string? response = await _transport.TryGetAsync($"/streams/{eventStreamId}", cancellationToken);

        if (response is null)
            return null;

        return JsonSerializer.Deserialize<EventStream>(response, SpondereJson.Options);
    }

    /// <summary>Deletes a stream's metadata entity.</summary>
    /// <remarks>The tape file remains on disk, because the audit trail is immutable.</remarks>
    /// <param name="eventStreamId">Id of the stream to delete.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the entity was deleted; false when it did not exist.</returns>
    internal Task<bool> DeleteAsync(string eventStreamId, CancellationToken cancellationToken)
        => _transport.DeleteAsync($"/streams/{eventStreamId}", cancellationToken);
}
