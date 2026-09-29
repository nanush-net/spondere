using Spondere.Core.Config;
using Spondere.Core.Persistence;
using Spondere.Server.Stores;

namespace Spondere.Server.Endpoints;

// HTTP endpoints for Store<T> operations. One generic method maps
// all five CRUD operations per entity type. Adding a new entity type
// is one line in MapStoreEndpoints. User-scoped via User-Id header.
// HTTP JSON options are configured globally in Program.cs (snake_case).
internal static class StoreEndpoints
{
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
            string userId = ContentStoreEndpoints.GetUserId(ctx);
            IEntityStore<T> entityStore = getStore(userId);
            T created = await entityStore.CreateAsync(entity, ct);
            return Results.Json(created);
        });

        app.MapGet($"/{routePrefix}", async (HttpContext ctx, CancellationToken ct) =>
        {
            string userId = ContentStoreEndpoints.GetUserId(ctx);
            IEntityStore<T> entityStore = getStore(userId);
            StoreFilter? filter = BuildFilter(ctx);
            IReadOnlyList<T> entities = await entityStore.ListAsync(filter, ct);
            return Results.Json(entities);
        });

        app.MapGet($"/{routePrefix}/{{id}}", async (string id, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = ContentStoreEndpoints.GetUserId(ctx);
            IEntityStore<T> entityStore = getStore(userId);
            T? entity = await entityStore.ReadAsync(id, ct);
            return entity is not null ? Results.Json(entity) : Results.NotFound();
        });

        app.MapPut($"/{routePrefix}/{{id}}", async (string id, T entity, HttpContext ctx, CancellationToken ct) =>
        {
            string bodyId = getId(entity);

            if (bodyId != id)
                return Results.BadRequest($"Route ID '{id}' does not match entity ID '{bodyId}'.");

            string userId = ContentStoreEndpoints.GetUserId(ctx);
            IEntityStore<T> entityStore = getStore(userId);
            T updated = await entityStore.UpdateAsync(entity, ct);
            return Results.Json(updated);
        });

        app.MapDelete($"/{routePrefix}/{{id}}", async (string id, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = ContentStoreEndpoints.GetUserId(ctx);
            IEntityStore<T> entityStore = getStore(userId);
            bool deleted = await entityStore.DeleteAsync(id, ct);
            return deleted ? Results.Ok() : Results.NotFound();
        });
    }

    // Build a StoreFilter from query parameters. Each query key-value pair
    // becomes a predicate. v1: simple equality matching.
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
}
