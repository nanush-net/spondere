using Spondere.Core.Entities;
using Spondere.Server.Auth;
using Spondere.Server.Stores;

namespace Spondere.Server.Endpoints;

/// <summary>The HTTP endpoints that serve publishing, copying, and archiving of shared entities.</summary>
/// <remarks>
/// Publish and copy are open to any signed-in user; the service decides what the caller may do with the entity.
/// Archive is admin-only: the archive routes sit in a group guarded by an admin check, and the role is
/// re-read from the user records on every request.
/// </remarks>
internal static class SharedEndpoints
{
    /// <summary>Maps the shared-entity endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="sharing">The sharing service that performs the publish, copy, and archive operations.</param>
    /// <param name="users">The user records, which are the authority for the admin role.</param>
    internal static void MapSharedEndpoints(this WebApplication app, SharingService sharing, UserStore users)
    {
        app.MapPost("/shared/archetypes/{id}/publish", (string id, HttpContext ctx, CancellationToken ct)
            => Publish(sharing, ctx, SharedEntityKind.Archetype, id, ct));

        app.MapPost("/shared/instances/{id}/publish", (string id, HttpContext ctx, CancellationToken ct)
            => Publish(sharing, ctx, SharedEntityKind.Instance, id, ct));

        app.MapPost("/shared/bundles/publish", (PublishBundleRequest body, HttpContext ctx, CancellationToken ct)
            => PublishBundle(sharing, ctx, body, ct));

        app.MapPost("/shared/archetypes/{id}/copy", (string id, HttpContext ctx, CancellationToken ct)
            => Copy(sharing, ctx, SharedEntityKind.Archetype, id, copyArchetype: false, ct));

        app.MapPost("/shared/instances/{id}/copy", (string id, CopyToPrivateRequest body, HttpContext ctx, CancellationToken ct)
            => Copy(sharing, ctx, SharedEntityKind.Instance, id, body.CopyArchetype, ct));

        // One group carries the requirement for every archive route, so a route added later is guarded by
        // belonging to the group rather than by its author remembering to guard it.
        RouteGroupBuilder archives = app.MapGroup("/shared");
        archives.AddEndpointFilter(async (context, next) =>
        {
            HttpContext http = context.HttpContext;

            if (users.IsAdmin(AuthTokenValidator.UserIdOf(http)))
                return await next(context);

            return Results.Json(
                new SharedError("Archiving a shared entity belongs to the installation's admin."),
                statusCode: StatusCodes.Status403Forbidden);
        });

        archives.MapPost("/archetypes/{id}/archive", (string id, HttpContext ctx, CancellationToken ct)
            => Archive(sharing, users, ctx, SharedEntityKind.Archetype, id, ct));

        archives.MapPost("/instances/{id}/archive", (string id, HttpContext ctx, CancellationToken ct)
            => Archive(sharing, users, ctx, SharedEntityKind.Instance, id, ct));
    }

    /// <summary>Runs a publish and maps the outcome to a response.</summary>
    /// <param name="sharing">The sharing service.</param>
    /// <param name="ctx">The request context.</param>
    /// <param name="kind">The kind of entity to publish.</param>
    /// <param name="id">Id of the entity to publish.</param>
    /// <param name="ct">Cancels the publish.</param>
    /// <returns>The published entity, or the refusal that applies.</returns>
    private static async Task<IResult> Publish(
        SharingService sharing, HttpContext ctx, SharedEntityKind kind, string id, CancellationToken ct)
    {
        string userId = AuthTokenValidator.UserIdOf(ctx);
        PublishResult result = await sharing.PublishAsync(userId, kind, id, ct);

        return result switch
        {
            PublishResult.Published published => Results.Json(published.Entity),
            PublishResult.RefusedLocalPoolRefs refused => Results.Json(
                new SharedError($"The {Label(kind)} profile references client-scope pool entries: {string.Join(", ", refused.OffendingKeys)}. Replace them with server-scope entries before publishing."),
                statusCode: StatusCodes.Status422UnprocessableEntity),
            PublishResult.NotFound => Results.Json(
                new SharedError($"No {Label(kind)} with id '{id}' exists in this account."),
                statusCode: StatusCodes.Status404NotFound),
            PublishResult.NotOwner => Results.Json(
                new SharedError($"The {Label(kind)} carries an owner id naming another user."),
                statusCode: StatusCodes.Status403Forbidden),
            PublishResult.Failed failed => Results.Json(
                new SharedError(failed.Reason),
                statusCode: StatusCodes.Status500InternalServerError),
            _ => throw new InvalidOperationException("Unknown publish outcome."),
        };
    }

    /// <summary>Runs a bundle publish and maps the outcome to a response.</summary>
    /// <param name="sharing">The sharing service.</param>
    /// <param name="ctx">The request context.</param>
    /// <param name="body">The bundle to publish: the archetype and the instances to publish with it.</param>
    /// <param name="ct">Cancels the publish.</param>
    /// <returns>The published bundle, or the refusal that applies.</returns>
    private static async Task<IResult> PublishBundle(
        SharingService sharing, HttpContext ctx, PublishBundleRequest body, CancellationToken ct)
    {
        string userId = AuthTokenValidator.UserIdOf(ctx);
        PublishBundleResult result = await sharing.PublishBundleAsync(userId, body.ArchetypeId, body.InstanceIds ?? [], ct);

        return result switch
        {
            PublishBundleResult.Published published => Results.Json(
                new PublishBundleResponse(published.Archetype, published.Instances)),
            PublishBundleResult.Refused refused => Results.Json(
                new SharedError(refused.Reason),
                statusCode: StatusCodes.Status422UnprocessableEntity),
            PublishBundleResult.RolledBack rolledBack => Results.Json(
                new SharedError(rolledBack.Reason),
                statusCode: StatusCodes.Status422UnprocessableEntity),
            PublishBundleResult.RollbackFailed rollbackFailed => Results.Json(
                new SharedError(rollbackFailed.Reason),
                statusCode: StatusCodes.Status500InternalServerError),
            _ => throw new InvalidOperationException("Unknown bundle publish outcome."),
        };
    }

    /// <summary>Runs a copy-to-private and maps the outcome to a response.</summary>
    /// <param name="sharing">The sharing service.</param>
    /// <param name="ctx">The request context.</param>
    /// <param name="kind">The kind of entity to copy.</param>
    /// <param name="id">Id of the shared entity to copy.</param>
    /// <param name="copyArchetype">Whether an instance copy also copies the referenced archetype. Ignored for archetypes.</param>
    /// <param name="ct">Cancels the copy.</param>
    /// <returns>The copied entity, or a not-found refusal.</returns>
    private static async Task<IResult> Copy(
        SharingService sharing, HttpContext ctx, SharedEntityKind kind, string id, bool copyArchetype, CancellationToken ct)
    {
        string userId = AuthTokenValidator.UserIdOf(ctx);
        CopyEntityResult result = await sharing.CopyToPrivateAsync(userId, kind, id, copyArchetype, ct);

        return result switch
        {
            CopyEntityResult.Copied copied => Results.Json(copied.Entity),
            CopyEntityResult.NotFound => Results.Json(
                new SharedError($"No shared {Label(kind)} with id '{id}' exists."),
                statusCode: StatusCodes.Status404NotFound),
            _ => throw new InvalidOperationException("Unknown copy outcome."),
        };
    }

    /// <summary>Runs an admin archive and maps the outcome to a response.</summary>
    /// <param name="sharing">The sharing service.</param>
    /// <param name="users">The user records, which are the authority for the admin role.</param>
    /// <param name="ctx">The request context.</param>
    /// <param name="kind">The kind of entity to archive.</param>
    /// <param name="id">Id of the shared entity to archive.</param>
    /// <param name="ct">Cancels the archive.</param>
    /// <returns>Ok when an entity was archived; not found when none held the id.</returns>
    private static async Task<IResult> Archive(
        SharingService sharing, UserStore users, HttpContext ctx, SharedEntityKind kind, string id, CancellationToken ct)
    {
        string userId = AuthTokenValidator.UserIdOf(ctx);
        bool isAdmin = users.IsAdmin(userId);

        try
        {
            bool archived = await sharing.ArchiveSharedAsync(isAdmin, kind, id, ct);
            return archived ? Results.Ok() : Results.NotFound();
        }
        catch (SharedEntityForbiddenException ex)
        {
            return Results.Json(new SharedError(ex.Message), statusCode: StatusCodes.Status403Forbidden);
        }
    }

    /// <summary>The user-facing noun for a shared entity kind.</summary>
    /// <param name="kind">The kind of entity.</param>
    /// <returns>The noun used in refusal messages.</returns>
    private static string Label(SharedEntityKind kind) => kind switch
    {
        SharedEntityKind.Archetype => "archetype",
        SharedEntityKind.Instance => "instance",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown shared entity kind."),
    };

    /// <summary>Request body for copying a shared entity into the caller's private store.</summary>
    /// <param name="CopyArchetype">Whether an instance copy also copies the referenced archetype.</param>
    internal sealed record CopyToPrivateRequest(bool CopyArchetype);

    /// <summary>Request body for publishing a bundle.</summary>
    /// <param name="ArchetypeId">Id of the archetype to publish.</param>
    /// <param name="InstanceIds">Ids of the instances to publish with it. May be empty.</param>
    internal sealed record PublishBundleRequest(string ArchetypeId, string[]? InstanceIds);

    /// <summary>Response body for a published bundle.</summary>
    /// <param name="Archetype">The published archetype, with its owner stamped.</param>
    /// <param name="Instances">The published instances, with their owners stamped.</param>
    private sealed record PublishBundleResponse(Archetype Archetype, IReadOnlyList<Instance> Instances);

    /// <summary>Response body carrying a refusal message.</summary>
    /// <param name="Error">What was refused and why.</param>
    internal sealed record SharedError(string Error);
}
