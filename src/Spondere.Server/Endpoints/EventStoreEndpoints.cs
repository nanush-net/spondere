using Spondere.Core.Events;
using Spondere.Server.Stores;

namespace Spondere.Server.Endpoints;

// Minimal HTTP endpoints mapping 1:1 to IEventStore. Each endpoint delegates
// to the store; the server owns seq assignment and durability. HTTP JSON
// options are configured globally in Program.cs (snake_case).
// User-scoped via User-Id header.
internal static class EventStoreEndpoints
{
    internal static void MapEventStoreEndpoints(this WebApplication app)
    {
        app.MapPost("/streams/{streamId}/append", AppendAsync);
        app.MapGet("/streams/{streamId}/read-after/{seq}", ReadAfterAsync);
        app.MapGet("/streams/{streamId}/read-all", ReadAllAsync);
    }

    private static async Task<IResult> AppendAsync(
        string streamId,
        EventEnvelope envelope,
        EventStoreRegistry registry,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = ContentStoreEndpoints.GetUserId(context);
        IEventStore store = registry.GetOrAdd(userId, streamId);
        EventEnvelope persisted = await store.AppendAsync(streamId, envelope, cancellationToken);

        return Results.Json(persisted);
    }

    private static async Task<IResult> ReadAfterAsync(
        string streamId,
        long seq,
        EventStoreRegistry registry,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = ContentStoreEndpoints.GetUserId(context);
        IEventStore store = registry.GetOrAdd(userId, streamId);
        IReadOnlyList<string> lines = await store.ReadAfterAsync(streamId, seq, cancellationToken);

        return Results.Json(lines);
    }

    private static async Task<IResult> ReadAllAsync(
        string streamId,
        EventStoreRegistry registry,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = ContentStoreEndpoints.GetUserId(context);
        IEventStore store = registry.GetOrAdd(userId, streamId);
        IReadOnlyList<string> lines = await store.ReadAllAsync(streamId, cancellationToken);

        return Results.Json(lines);
    }
}