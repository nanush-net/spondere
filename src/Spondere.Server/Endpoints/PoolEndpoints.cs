using Spondere.Abstractions;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;
using Spondere.Core.Persistence;
using Spondere.Inference;

namespace Spondere.Server.Endpoints;

/// <summary>The HTTP endpoints that serve the server-scope pool.</summary>
/// <remarks>
/// The pool is one catalog shared by every client, so a request here names no user: a pool is curated catalog
/// data, not user data. The store owns the directory and its atomic writes; these endpoints are thin delegates
/// over it.
/// </remarks>
internal static class PoolEndpoints
{
    /// <summary>Maps the pool endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="store">The server-scope pool store.</param>
    internal static void MapPoolEndpoints(this WebApplication app, FilePoolStore store)
    {
        app.MapPost("/pools", async (CreatePoolRequest body, CancellationToken ct) =>
        {
            PoolDescriptor created = await store.CreatePoolAsync(
                body.Name, body.TypeName, body.ComponentScope, ct);

            return Results.Json(created);
        });

        app.MapGet("/pools", async (string? type_name, CancellationToken ct) =>
        {
            IReadOnlyList<PoolDescriptor> pools = type_name is null
                ? await store.ListAllPoolsAsync(ct)
                : await store.ListPoolsAsync(type_name, ct);

            return Results.Json(pools);
        });

        app.MapPost("/pools/{poolId}/rename", async (string poolId, RenamePoolRequest body, CancellationToken ct) =>
        {
            try
            {
                await store.RenamePoolAsync(poolId, body.Name, ct);
                return Results.Ok();
            }
            catch (InvalidOperationException ex)
            {
                return Results.NotFound(ex.Message);
            }
        });

        app.MapDelete("/pools/{poolId}", async (string poolId, CancellationToken ct) =>
        {
            await store.DeletePoolAsync(poolId, ct);
            return Results.Ok();
        });

        app.MapGet("/pools/{poolId}/entries", async (string poolId, CancellationToken ct) =>
        {
            IReadOnlyList<PoolEntry> entries = await store.GetEntriesAsync(poolId, ct);
            return Results.Json(entries);
        });

        app.MapGet("/pools/{poolId}/entries/{entryId}", async (string poolId, string entryId, CancellationToken ct) =>
        {
            PoolEntry? entry = await store.GetEntryAsync(poolId, entryId, ct);
            return entry is not null ? Results.Json(entry) : Results.NotFound();
        });

        app.MapPost("/pools/{poolId}/entries", async (string poolId, PoolEntry entry, CancellationToken ct) =>
        {
            // The id is checked here as well as in the client's pool facade: this endpoint is reachable directly,
            // so it cannot rely on a caller having validated anything.
            if (!PoolReferenceId.IsValidEntryId(entry.Id))
                return Results.BadRequest(PoolReferenceId.EntryIdRuleMessage(entry.Id));

            if (!TryNormalize(entry, out PoolEntry normalized, out string? rejected))
                return Results.BadRequest(rejected);

            try
            {
                await store.AddEntryAsync(poolId, normalized, ct);
                return Results.Json(normalized);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(ex.Message);
            }
        });

        app.MapPut("/pools/{poolId}/entries/{entryId}", async (string poolId, string entryId, PoolEntry entry, CancellationToken ct) =>
        {
            if (entry.Id != entryId)
                return Results.BadRequest($"Route id '{entryId}' does not match entry id '{entry.Id}'.");

            if (!PoolReferenceId.IsValidEntryId(entry.Id))
                return Results.BadRequest(PoolReferenceId.EntryIdRuleMessage(entry.Id));

            if (!TryNormalize(entry, out PoolEntry normalized, out string? rejected))
                return Results.BadRequest(rejected);

            try
            {
                await store.UpdateEntryAsync(poolId, normalized, ct);
                return Results.Json(normalized);
            }
            catch (InvalidOperationException ex)
            {
                return Results.NotFound(ex.Message);
            }
        });

        app.MapPost("/pools/{poolId}/entries/{entryId}/rename", async (string poolId, string entryId, PoolEntry entry, CancellationToken ct) =>
        {
            if (!PoolReferenceId.IsValidEntryId(entry.Id))
                return Results.BadRequest(PoolReferenceId.EntryIdRuleMessage(entry.Id));

            if (!TryNormalize(entry, out PoolEntry normalized, out string? rejected))
                return Results.BadRequest(rejected);

            try
            {
                await store.RenameEntryAsync(poolId, entryId, normalized, ct);
                return Results.Json(normalized);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(ex.Message);
            }
        });

        app.MapDelete("/pools/{poolId}/entries/{entryId}", async (string poolId, string entryId, CancellationToken ct) =>
        {
            await store.RemoveEntryAsync(poolId, entryId, ct);
            return Results.Ok();
        });
    }

    /// <summary>Rewrites an entry into the form it is stored in, reporting a base URL that cannot be used.</summary>
    /// <remarks>
    /// A rejected address is a request defect, not a conflict, so it answers as a bad request with the message the
    /// rule produced. The client applies the same rule before it gets here; this path is reachable directly.
    /// </remarks>
    /// <param name="entry">The entry a request carried.</param>
    /// <param name="normalized">The entry to store, when the rule accepts it.</param>
    /// <param name="rejected">The reason the entry was refused, when it was.</param>
    /// <returns>True when the entry was normalized; false when it must be refused.</returns>
    private static bool TryNormalize(PoolEntry entry, out PoolEntry normalized, out string? rejected)
    {
        try
        {
            normalized = EndpointPoolTypeDefinition.NormalizeEntry(entry);
            rejected = null;
            return true;
        }
        catch (InvalidOperationException ex)
        {
            normalized = entry;
            rejected = ex.Message;
            return false;
        }
    }

    /// <summary>Request body for creating a pool.</summary>
    internal sealed record CreatePoolRequest(string Name, string TypeName, ComponentScope ComponentScope);

    /// <summary>Request body for renaming a pool.</summary>
    internal sealed record RenamePoolRequest(string Name);
}
