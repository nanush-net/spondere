using Spondere.Abstractions.Types;
using Spondere.Core.Persistence;

namespace Spondere.Server.Endpoints;

/// <summary>The HTTP endpoints that serve the server-scope credential store.</summary>
/// <remarks>
/// A server-scope endpoint dispatches on this server, so its credential belongs to this server. The client writes
/// it here rather than to its own directory, which is what keeps the credential on the host that uses it.
/// <para>
/// A credential crosses this boundary in a request body and is never returned: the exists route reports presence
/// only.
/// </para>
/// <para>
/// The credential is sealed before it reaches the disk, so a copy of the data directory does not carry a provider
/// key in the clear. The request itself does: this endpoint accepts any caller, so do not expose this process
/// beyond loopback.
/// </para>
/// </remarks>
internal static class SecretEndpoints
{
    /// <summary>Maps the credential endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="store">The server-scope credential store.</param>
    internal static void MapSecretEndpoints(this WebApplication app, ProtectedSecretStore store)
    {
        app.MapPost("/secrets/{entryId}", async (string entryId, SecretBody body, CancellationToken ct) =>
        {
            if (!PoolReferenceId.IsValidEntryId(entryId))
                return Results.BadRequest(PoolReferenceId.EntryIdRuleMessage(entryId));

            try
            {
                await store.SetAsync(entryId, body.ApiKey, ct);
                return Results.Ok();
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(ex.Message);
            }
        });

        app.MapGet("/secrets/{entryId}/exists", async (string entryId, CancellationToken ct) =>
        {
            if (!PoolReferenceId.IsValidEntryId(entryId))
                return Results.BadRequest(PoolReferenceId.EntryIdRuleMessage(entryId));

            bool exists = await store.HasAsync(entryId, ct);
            return Results.Json(new SecretExistsBody(exists));
        });

        // The move exists because the value never leaves this process. A client renaming an endpoint entry cannot
        // carry the credential with it, so the server performs the rename on its own copy.
        app.MapPost("/secrets/{entryId}/move", async (string entryId, SecretMoveBody body, CancellationToken ct) =>
        {
            if (!PoolReferenceId.IsValidEntryId(entryId) || !PoolReferenceId.IsValidEntryId(body.ToEntryId))
                return Results.BadRequest(PoolReferenceId.EntryIdRuleMessage(
                    PoolReferenceId.IsValidEntryId(entryId) ? body.ToEntryId : entryId));

            bool moved = await store.MoveAsync(entryId, body.ToEntryId, ct);
            return Results.Json(new SecretMovedBody(moved));
        });

        app.MapDelete("/secrets/{entryId}", async (string entryId, CancellationToken ct) =>
        {
            if (!PoolReferenceId.IsValidEntryId(entryId))
                return Results.BadRequest(PoolReferenceId.EntryIdRuleMessage(entryId));

            bool removed = await store.DeleteAsync(entryId, ct);
            return Results.Json(new SecretRemovedBody(removed));
        });
    }

    /// <summary>Request body carrying a credential.</summary>
    internal sealed record SecretBody(string ApiKey);

    /// <summary>Request body naming the id a credential moves to.</summary>
    internal sealed record SecretMoveBody(string ToEntryId);

    /// <summary>Response body reporting credential presence.</summary>
    internal sealed record SecretExistsBody(bool Exists);

    /// <summary>Response body reporting whether a credential moved.</summary>
    internal sealed record SecretMovedBody(bool Moved);

    /// <summary>Response body reporting whether a credential was removed.</summary>
    internal sealed record SecretRemovedBody(bool Removed);
}
