using Spondere.Core.Config;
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
    internal static void MapStoreEndpoints(this WebApplication app, StoreRegistry registry)
    {
        MapEntityStore<Archetype>(app, "archetypes", registry.GetArchetypeStore, a => a.Id);
        MapEntityStore<Instance>(app, "instances", registry.GetInstanceStore, i => i.Id);
        MapEntityStore<Promoted>(app, "promoted", registry.GetPromotedStore, p => p.Id);
    }

    private static void MapEntityStore<T>(
        WebApplication app,
        string routePrefix,
        Func<string, IEntityStore<T>> getStore,
        Func<T, string> getId) where T : class
    {
        app.MapPost($"/{routePrefix}", async (T entity, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IEntityStore<T> entityStore = getStore(userId);
            T created = await entityStore.CreateAsync(entity, ct);
            return Results.Json(created);
        });

        app.MapGet($"/{routePrefix}", async (HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IEntityStore<T> entityStore = getStore(userId);
            EntityStoreFilter? filter = BuildFilter(ctx);
            IReadOnlyList<T> entities = await entityStore.ListAsync(filter, ct);
            return Results.Json(entities);
        });

        app.MapGet($"/{routePrefix}/{{id}}", async (string id, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IEntityStore<T> entityStore = getStore(userId);
            T? entity = await entityStore.ReadAsync(id, ct);
            return entity is not null ? Results.Json(entity) : Results.NotFound();
        });

        app.MapPut($"/{routePrefix}/{{id}}", async (string id, T entity, HttpContext ctx, CancellationToken ct) =>
        {
            string bodyId = getId(entity);

            if (bodyId != id)
                return Results.BadRequest($"Route ID '{id}' does not match entity ID '{bodyId}'.");

            string userId = AuthTokenValidator.UserIdOf(ctx);
            IEntityStore<T> entityStore = getStore(userId);
            T updated = await entityStore.UpdateAsync(entity, ct);
            return Results.Json(updated);
        });

        app.MapDelete($"/{routePrefix}/{{id}}", async (string id, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IEntityStore<T> entityStore = getStore(userId);
            bool deleted = await entityStore.DeleteAsync(id, ct);
            return deleted ? Results.Ok() : Results.NotFound();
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
