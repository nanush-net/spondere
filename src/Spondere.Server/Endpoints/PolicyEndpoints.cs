using Spondere.Core.Content;
using Spondere.Core.Persistence;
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
    /// <param name="toolPolicyStore">The tool policy store.</param>
    internal static void MapPolicyEndpoints(this WebApplication app, IPolicyStore<ToolRule> toolPolicyStore)
    {
        app.MapGet("/instances/{id}/tool-policy", async (string id, HttpContext ctx, CancellationToken ct) =>
        {
            Guid userId = Guid.Parse(AuthTokenValidator.UserIdOf(ctx));
            IReadOnlyList<ToolRule> rules = await toolPolicyStore.ReadAsync(userId, id, ct);
            return Results.Json(rules);
        });

        app.MapPut("/instances/{id}/tool-policy", async (string id, IReadOnlyList<ToolRule> rules, HttpContext ctx, CancellationToken ct) =>
        {
            Guid userId = Guid.Parse(AuthTokenValidator.UserIdOf(ctx));
            await toolPolicyStore.WriteAsync(userId, id, rules, ct);
            return Results.Ok();
        });
    }
}
