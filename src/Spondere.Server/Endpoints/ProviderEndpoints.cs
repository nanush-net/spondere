using Spondere.Abstractions.Types;
using Spondere.Server.Inference;

namespace Spondere.Server.Endpoints;

/// <summary>The HTTP endpoint that lists a server-scope provider's models.</summary>
/// <remarks>
/// The credential for a server-scope provider never leaves this server, so the probe runs here rather than in
/// the client. The caller names the entry; the address comes from the server's own pool, never from the
/// request. Any authenticated caller may invoke it - the same trust level as inference dispatch, which lets an
/// authenticated user make this server send the provider a GET. The response carries model ids only, never the
/// credential.
/// </remarks>
internal static class ProviderEndpoints
{
    /// <summary>Maps the provider endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="models">The server-side model-list service.</param>
    internal static void MapProviderEndpoints(this WebApplication app, ServerProviderModelService models)
    {
        app.MapPost("/providers/models", async (ProviderModelsRequest body, CancellationToken ct) =>
        {
            if (!PoolReferenceId.IsValidEntryId(body.EntryId))
                return Results.BadRequest(PoolReferenceId.EntryIdRuleMessage(body.EntryId));

            return Results.Json(await models.ListAsync(body.EntryId, ct));
        });
    }

    /// <summary>Request body for the model list probe.</summary>
    internal sealed record ProviderModelsRequest(string EntryId);
}
