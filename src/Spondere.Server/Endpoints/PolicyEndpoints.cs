using Spondere.Core.Content;
using Spondere.Core.Persistence;
using Spondere.Core.Policy;
using Spondere.Server.Auth;
using Spondere.Server.Stores;

namespace Spondere.Server.Endpoints;

/// <summary>The HTTP endpoints that serve policy store operations.</summary>
/// <remarks>
/// Every request is scoped to the user the request's auth token names. The HTTP JSON options are configured
/// once at startup and use snake-case naming.
/// </remarks>
internal static class PolicyEndpoints
{
    /// <summary>Maps the policy endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="registry">The registry that holds one tool policy store per user.</param>
    internal static void MapPolicyEndpoints(this WebApplication app, PolicyStoreRegistry registry)
    {
        app.MapGet("/instances/{id}/tool-policy", async (string id, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IPolicyStore<ToolRule> store = registry.GetOrAdd(userId);
            IReadOnlyList<ToolRule> rules = await store.ReadAsync(id, ct);
            return Results.Json(rules);
        });

        app.MapPut("/instances/{id}/tool-policy", async (string id, IReadOnlyList<ToolRule> rules, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IPolicyStore<ToolRule> store = registry.GetOrAdd(userId);
            await store.WriteAsync(id, rules, ct);
            return Results.Ok();
        });

        app.MapGet("/instances/{id}/dispatch-policy", async (string id, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IPolicyStore<DispatchRule> store = registry.GetOrAddDispatch(userId);
            IReadOnlyList<DispatchRule> rules = await store.ReadAsync(id, ct);
            return Results.Json(rules);
        });

        app.MapPut("/instances/{id}/dispatch-policy", async (string id, IReadOnlyList<DispatchRule> rules, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IPolicyStore<DispatchRule> store = registry.GetOrAddDispatch(userId);
            await store.WriteAsync(id, rules, ct);
            return Results.Ok();
        });
    }
}
