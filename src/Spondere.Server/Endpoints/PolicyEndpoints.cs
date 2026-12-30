using Spondere.Core.Content;
using Spondere.Core.Persistence;
using Spondere.Core.Policy;
using Spondere.Server.Auth;
using Spondere.Server.Stores;

namespace Spondere.Server.Endpoints;

/// <summary>The HTTP endpoints that serve policy store operations.</summary>
/// <remarks>
/// Every request is scoped to the user the request's auth token names. Writes to a shared instance's policy are
/// allowed only for the instance's owner or an admin; the store enforces it and this endpoint maps the refusal
/// to 403. The HTTP JSON options are configured once at startup and use snake-case naming.
/// </remarks>
internal static class PolicyEndpoints
{
    /// <summary>Maps the policy endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="registry">The registry that builds the caller's layered policy stores.</param>
    /// <param name="users">The user records, which are the authority for the admin role.</param>
    internal static void MapPolicyEndpoints(this WebApplication app, PolicyStoreRegistry registry, UserStore users)
    {
        app.MapGet("/instances/{id}/tool-policy", async (string id, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IPolicyStore<ToolRule> store = registry.GetToolStore(userId, users.IsAdmin(userId));
            IReadOnlyList<ToolRule> rules = await store.ReadAsync(id, ct);
            return Results.Json(rules);
        });

        app.MapPut("/instances/{id}/tool-policy", async (string id, IReadOnlyList<ToolRule> rules, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IPolicyStore<ToolRule> store = registry.GetToolStore(userId, users.IsAdmin(userId));

            try
            {
                await store.WriteAsync(id, rules, ct);
                return Results.Ok();
            }
            catch (SharedEntityForbiddenException ex)
            {
                return Results.Json(new SharedEndpoints.SharedError(ex.Message), statusCode: StatusCodes.Status403Forbidden);
            }
        });

        app.MapGet("/instances/{id}/dispatch-policy", async (string id, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IPolicyStore<DispatchRule> store = registry.GetDispatchStore(userId, users.IsAdmin(userId));
            IReadOnlyList<DispatchRule> rules = await store.ReadAsync(id, ct);
            return Results.Json(rules);
        });

        app.MapPut("/instances/{id}/dispatch-policy", async (string id, IReadOnlyList<DispatchRule> rules, HttpContext ctx, CancellationToken ct) =>
        {
            string userId = AuthTokenValidator.UserIdOf(ctx);
            IPolicyStore<DispatchRule> store = registry.GetDispatchStore(userId, users.IsAdmin(userId));

            try
            {
                await store.WriteAsync(id, rules, ct);
                return Results.Ok();
            }
            catch (SharedEntityForbiddenException ex)
            {
                return Results.Json(new SharedEndpoints.SharedError(ex.Message), statusCode: StatusCodes.Status403Forbidden);
            }
        });
    }
}
