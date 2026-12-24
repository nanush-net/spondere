using Spondere.Core.Entities;
using Spondere.Core.Persistence;
using Spondere.Server.Auth;
using Spondere.Server.Stores;

namespace Spondere.Server.Endpoints;

/// <summary>The HTTP endpoints that serve entity store operations.</summary>
/// <remarks>
/// One generic mapping serves every CRUD operation of an entity type, so adding an entity type is one line.
/// Every request is scoped to the user the request's auth token names. The HTTP JSON options are configured once
/// at startup and use snake-case naming.
/// </remarks>
internal static class EntityStoreEndpoints
{
    /// <summary>Maps the entity store endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="registry">The registry that supplies a store per user and entity type.</param>
    /// <param name="users">The user records, which are the authority for the admin role.</param>
    internal static void MapStoreEndpoints(this WebApplication app, StoreRegistry registry, UserStore users)
    {
        // Archetypes and instances read through the layered store, which merges the caller's private store with the
        // shared store and guards the shared side on writes.
        MapEntityStore<Archetype>(app, "archetypes",
            (userId, isAdmin) => new LayeredEntityStore<Archetype>(registry.GetArchetypeStore(userId), registry.GetSharedArchetypeStore(), userId, isAdmin),
            a => a.Id, users);
        MapEntityStore<Instance>(app, "instances",
            (userId, isAdmin) => new LayeredEntityStore<Instance>(registry.GetInstanceStore(userId), registry.GetSharedInstanceStore(), userId, isAdmin),
            i => i.Id, users);
        MapEntityStore<Promoted>(app, "promoted", (userId, _) => registry.GetPromotedStore(userId), p => p.Id, users);
        // The project's delete route belongs to the archive surface, because archiving a project cascades.
        MapEntityStore<Project>(app, "projects", (userId, _) => registry.GetProjectStore(userId), p => p.Id, users, mapsDelete: false);
        MapEntityStore<McpServerDefinition>(app, "mcp-servers", (userId, _) => registry.GetMcpServerStore(userId), s => s.Id, users);
        MapEntityStore<McpToolDefinition>(app, "mcp-tools", (userId, _) => registry.GetMcpToolStore(userId), t => t.Id, users);
    }

    /// <summary>Maps the project archive and restore endpoints.</summary>
    /// <remarks>
    /// Archiving a project cascades, so it does not follow the generic delete route. The route performs no
    /// active-run check: the client process is in the line of communication and refuses an archive while a run is
    /// in flight, and this route is user-scoped and not directly reachable.
    /// </remarks>
    /// <param name="app">The application to map onto.</param>
    /// <param name="archiveService">The service that owns archive semantics.</param>
    internal static void MapArchiveEndpoints(this WebApplication app, ArchiveService archiveService)
    {
        app.MapDelete("/projects/{id}", async (string id, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            bool archived = await archiveService.ArchiveProjectAsync(userId, id, ct);
            return archived ? Results.Ok() : Results.NotFound();
        });

        app.MapPost("/projects/{id}/restore", async (string id, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            bool restored = await archiveService.RestoreProjectAsync(userId, id, ct);
            return restored ? Results.Ok() : Results.NotFound();
        });
    }

    /// <summary>Maps the generic CRUD routes for one entity type.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="routePrefix">The route segment the entity type lives under.</param>
    /// <param name="getStore">Resolves the store for a user, given whether the user holds the admin role.</param>
    /// <param name="getId">Reads an entity's id.</param>
    /// <param name="users">The user records, which are the authority for the admin role.</param>
    /// <param name="mapsDelete">
    /// Whether this call registers the DELETE route. Pass false for an entity whose delete has side effects -
    /// deleting a project also deletes its streams - because that entity registers its own route instead.
    /// </param>
    private static void MapEntityStore<T>(
        WebApplication app,
        string routePrefix,
        Func<string, bool, IEntityStore<T>> getStore,
        Func<T, string> getId,
        UserStore users,
        bool mapsDelete = true) where T : class
    {
        app.MapPost($"/{routePrefix}", async (T entity, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IEntityStore<T> entityStore = getStore(userId, users.IsAdmin(userId));

            try
            {
                T created = await entityStore.CreateAsync(entity, ct);
                return Results.Json(created);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Json(new SharedEndpoints.SharedError(ex.Message), statusCode: StatusCodes.Status409Conflict);
            }
        });

        app.MapGet($"/{routePrefix}", async (HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IEntityStore<T> entityStore = getStore(userId, users.IsAdmin(userId));
            EntityStoreFilter? filter = BuildFilter(ctx);
            IReadOnlyList<T> entities = await entityStore.ListAsync(filter, ct);
            return Results.Json(entities);
        });

        app.MapGet($"/{routePrefix}/{{id}}", async (string id, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IEntityStore<T> entityStore = getStore(userId, users.IsAdmin(userId));
            T? entity = await entityStore.ReadAsync(id, ct);
            return entity is not null ? Results.Json(entity) : Results.NotFound();
        });

        app.MapPut($"/{routePrefix}/{{id}}", async (string id, T entity, HttpContext ctx, CancellationToken ct) =>
        {
            string bodyId = getId(entity);

            if (bodyId != id)
                return Results.BadRequest($"Route ID '{id}' does not match entity ID '{bodyId}'.");

            string userId = AuthTokenValidator.UserIdOf(ctx);
            IEntityStore<T> entityStore = getStore(userId, users.IsAdmin(userId));

            try
            {
                T updated = await entityStore.UpdateAsync(entity, ct);
                return Results.Json(updated);
            }
            catch (SharedEntityForbiddenException ex)
            {
                return Results.Json(new SharedEndpoints.SharedError(ex.Message), statusCode: StatusCodes.Status403Forbidden);
            }
        });

        if (!mapsDelete)
            return;

        // Delete is archive: the store moves the entity's file to the archive mirror and removes nothing. A
        // cascade belongs to the archive service, so a type that cascades maps its own delete route.
        app.MapDelete($"/{routePrefix}/{{id}}", async (string id, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IEntityStore<T> entityStore = getStore(userId, users.IsAdmin(userId));

            try
            {
                bool archived = await entityStore.DeleteAsync(id, ct);
                return archived ? Results.Ok() : Results.NotFound();
            }
            catch (SharedEntityForbiddenException ex)
            {
                return Results.Json(new SharedEndpoints.SharedError(ex.Message), statusCode: StatusCodes.Status403Forbidden);
            }
        });
    }

    /// <summary>Builds a store filter from a request's query parameters.</summary>
    /// <remarks>Each query key and value pair becomes a predicate, matched as equality.</remarks>
    /// <param name="context">The request context.</param>
    /// <returns>A filter over the non-empty query parameters, or null when the request carries none.</returns>
    private static EntityStoreFilter? BuildFilter(HttpContext context)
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

        return predicates.Count > 0 ? new EntityStoreFilter(predicates) : null;
    }
}
