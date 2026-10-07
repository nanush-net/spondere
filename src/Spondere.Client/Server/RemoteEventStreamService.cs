using System.Text.Json;
using Spondere.Core;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Server;

// Client-side access to the server's EventStreamService. Handles stream
// creation (compound act on the server), metadata read/list. The append
// and read paths go through RemoteEventStreamStore (shared transport).
internal sealed class RemoteEventStreamService
{
    private readonly ServerTransport _transport;

    internal RemoteEventStreamService(ServerTransport transport)
    {
        _transport = transport;
    }

    // Create: POST /streams with name and instance_ref. Server mints id,
    // persists entity, initializes tape, writes StreamCreated.
    internal async Task<EventStream> CreateAsync(string name, string? instanceRef, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(new { name, instance_ref = instanceRef }, SpondereJson.Options);
        string response = await _transport.PostAsync("/streams", body, cancellationToken);
        return JsonSerializer.Deserialize<EventStream>(response, SpondereJson.Options)!;
    }

    // List: GET /streams. Optionally filtered (e.g., by instance_ref).
    internal async Task<IReadOnlyList<EventStream>> ListAsync(string? instanceRef, CancellationToken cancellationToken)
    {
        string path = instanceRef is not null
            ? $"/streams?instance_ref={Uri.EscapeDataString(instanceRef)}"
            : "/streams";

        string response = await _transport.GetAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<EventStream>>(response, SpondereJson.Options)!;
    }

    // Rename: POST /streams/{eventStreamId}/rename with the new name.
    // Server mutates the metadata entity, preserving instance_ref.
    internal async Task<EventStream?> RenameAsync(string eventStreamId, string name, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(new { name }, SpondereJson.Options);
        string? response = await _transport.TryPostAsync($"/streams/{eventStreamId}/rename", body, cancellationToken);

        if (response is null)
            return null;

        return JsonSerializer.Deserialize<EventStream>(response, SpondereJson.Options);
    }

    // Read metadata: GET /streams/{eventStreamId}.
    internal async Task<EventStream?> ReadAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        string? response = await _transport.TryGetAsync($"/streams/{eventStreamId}", cancellationToken);

        if (response is null)
            return null;

        return JsonSerializer.Deserialize<EventStream>(response, SpondereJson.Options);
    }

    // Delete: DELETE /streams/{eventStreamId}. Server removes the metadata
    // entity; the tape file remains on disk (audit trail is immutable).
    internal Task<bool> DeleteAsync(string eventStreamId, CancellationToken cancellationToken)
        => _transport.DeleteAsync($"/streams/{eventStreamId}", cancellationToken);
}