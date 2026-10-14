using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;
using Spondere.Core.Persistence;
using Spondere.Server.Stores;

namespace Spondere.Server.Endpoints;

// Stream-specific HTTP endpoints. Stream creation is a compound act
// (entity + tape + StreamCreated), so it cannot go through the generic
// MapEntityStore<T> pattern. Append/read delegate to EventStreamService
// which holds the EventStream's tape store. User-scoped via User-Id header.
internal static class EventStreamEndpoints
{
    internal static void MapEventStreamEndpoints(this WebApplication app, EventStreamService service)
    {
        app.MapPost("/streams", CreateAsync);
        app.MapGet("/streams", ListAsync);
        app.MapGet("/streams/{eventStreamId}", ReadAsync);
        app.MapPost("/streams/{eventStreamId}/rename", RenameAsync);
        app.MapPost("/streams/{eventStreamId}/append", AppendAsync);
        app.MapGet("/streams/{eventStreamId}/read-after/{seq}", ReadAfterAsync);
        app.MapGet("/streams/{eventStreamId}/read-all", ReadAllAsync);
        app.MapDelete("/streams/{eventStreamId}", DeleteAsync);
    }

    // Create: compound act - entity + tape + StreamCreated.
    // Body: { "name": "...", "instance_ref": "..." }
    private static async Task<IResult> CreateAsync(
        CreateStreamRequest request,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = ContentStoreEndpoints.GetUserId(context);
        EventStream eventStream = await service.CreateAsync(userId, request.Name, request.InstanceRef, cancellationToken);
        return Results.Json(eventStream);
    }

    // List: all event streams for the user, optionally filtered.
    private static async Task<IResult> ListAsync(
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = ContentStoreEndpoints.GetUserId(context);
        StoreFilter? filter = BuildFilter(context);
        IReadOnlyList<EventStream> eventStreams = await service.ListAsync(userId, filter, cancellationToken);
        return Results.Json(eventStreams);
    }

    // Read metadata.
    private static async Task<IResult> ReadAsync(
        string eventStreamId,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = ContentStoreEndpoints.GetUserId(context);
        EventStream? eventStream = await service.ReadAsync(userId, eventStreamId, cancellationToken);
        return eventStream is not null ? Results.Json(eventStream) : Results.NotFound();
    }

    // Rename: mutates the metadata entity's name. Body: { "name": "..." }
    private static async Task<IResult> RenameAsync(
        string eventStreamId,
        RenameStreamRequest request,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = ContentStoreEndpoints.GetUserId(context);
        EventStream? renamed = await service.RenameAsync(userId, eventStreamId, request.Name, cancellationToken);
        return renamed is not null ? Results.Json(renamed) : Results.NotFound();
    }

    // Append an event to the stream's tape.
    private static async Task<IResult> AppendAsync(
        string eventStreamId,
        EventEnvelope envelope,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = ContentStoreEndpoints.GetUserId(context);
        EventEnvelope persisted = await service.AppendAsync(userId, eventStreamId, envelope, cancellationToken);
        return Results.Json(persisted);
    }

    // Read events after a seq (catch-up).
    private static async Task<IResult> ReadAfterAsync(
        string eventStreamId,
        long seq,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = ContentStoreEndpoints.GetUserId(context);
        IReadOnlyList<string> lines = await service.ReadAfterAsync(userId, eventStreamId, seq, cancellationToken);
        return Results.Json(lines);
    }

    // Read all events (full rebuild).
    private static async Task<IResult> ReadAllAsync(
        string eventStreamId,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = ContentStoreEndpoints.GetUserId(context);
        IReadOnlyList<string> lines = await service.ReadAllAsync(userId, eventStreamId, cancellationToken);
        return Results.Json(lines);
    }

    // Delete: removes the metadata entity. The tape file remains on disk
    // (audit trail is immutable).
    private static async Task<IResult> DeleteAsync(
        string eventStreamId,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = ContentStoreEndpoints.GetUserId(context);
        bool deleted = await service.DeleteAsync(userId, eventStreamId, cancellationToken);
        return deleted ? Results.Ok() : Results.NotFound();
    }

    private static StoreFilter? BuildFilter(HttpContext context)
    {
        if (context.Request.Query.Count == 0)
            return null;

        Dictionary<string, string> predicates = new();

        foreach (string key in context.Request.Query.Keys)
        {
            string? value = context.Request.Query[key];
            if (!string.IsNullOrEmpty(value))
                predicates[key] = value!;
        }

        return predicates.Count > 0 ? new StoreFilter(predicates) : null;
    }

    // Request body for stream creation. Only name and instance_ref are
    // caller-supplied; the id is server-minted by EventStreamService.
    private sealed class CreateStreamRequest
    {
        public string Name { get; set; } = string.Empty;

        public string? InstanceRef { get; set; }
    }

    // Request body for stream rename. Only the new name is caller-supplied;
    // the entity's other fields are preserved by the service.
    private sealed class RenameStreamRequest
    {
        public string Name { get; set; } = string.Empty;
    }
}