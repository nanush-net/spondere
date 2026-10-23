using Spondere.Abstractions.Types;
using Spondere.Core.Persistence;
using Spondere.Server.Auth;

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
/// key in the clear.
/// </para>
/// <para>
/// The store is the installation's, not a user's, so these routes are the admin's alone: a valid token is not
/// enough, the user that token names has to hold the admin role.
/// </para>
/// </remarks>
internal static class SecretEndpoints
{
    private const string AdminRole = "admin";

    /// <summary>Maps the credential endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="store">The server-scope credential store.</param>
    /// <param name="users">The user records, which are the authority for a role.</param>
    internal static void MapSecretEndpoints(
        this WebApplication app,
        ProtectedSecretStore store,
        UserStore users)
    {
        // One group carries the requirement for every route under it, so a route added later is guarded by
        // belonging to the group rather than by its author remembering to guard it.
        RouteGroupBuilder secrets = app.MapGroup("/secrets");
        secrets.AddEndpointFilter(async (context, next) =>
        {
            HttpContext http = context.HttpContext;
            Guid userId = Guid.Parse(AuthTokenValidator.UserIdOf(http));
            UserRecord? user = users.FindById(userId);

            if (user is not null && user.Role == AdminRole)
                return await next(context);

            return Results.Json(
                new SecretRefusedBody("The credential store belongs to the installation and only an admin can reach it."),
                statusCode: StatusCodes.Status403Forbidden);
        });

        secrets.MapPost("/{entryId}", async (string entryId, SecretBody body, CancellationToken ct) =>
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

        secrets.MapGet("/{entryId}/exists", async (string entryId, CancellationToken ct) =>
        {
            if (!PoolReferenceId.IsValidEntryId(entryId))
                return Results.BadRequest(PoolReferenceId.EntryIdRuleMessage(entryId));

            bool exists = await store.HasAsync(entryId, ct);
            return Results.Json(new SecretExistsBody(exists));
        });

        // The move exists because the value never leaves this process. A client renaming an endpoint entry cannot
        // carry the credential with it, so the server performs the rename on its own copy.
        secrets.MapPost("/{entryId}/move", async (string entryId, SecretMoveBody body, CancellationToken ct) =>
        {
            if (!PoolReferenceId.IsValidEntryId(entryId) || !PoolReferenceId.IsValidEntryId(body.ToEntryId))
                return Results.BadRequest(PoolReferenceId.EntryIdRuleMessage(
                    PoolReferenceId.IsValidEntryId(entryId) ? body.ToEntryId : entryId));

            bool moved = await store.MoveAsync(entryId, body.ToEntryId, ct);
            return Results.Json(new SecretMovedBody(moved));
        });

        secrets.MapDelete("/{entryId}", async (string entryId, CancellationToken ct) =>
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

    /// <summary>Response body reporting that the caller is not an admin.</summary>
    internal sealed record SecretRefusedBody(string Error);
}
