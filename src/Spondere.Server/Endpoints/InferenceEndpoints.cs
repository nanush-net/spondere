using Spondere.Abstractions.Inference;
using Spondere.Server.Inference;

namespace Spondere.Server.Endpoints;

// Inference HTTP endpoints. Thin delegates to InferenceRequestHandler.
// POST starts a new inference request and streams tokens. GET reconnects
// from a cursor position. Both are tenant-scoped via Tenant-Id header.
internal static class InferenceEndpoints
{
    internal static void MapInferenceEndpoints(this WebApplication app)
    {
        app.MapPost("/inference", PostAsync);
        app.MapGet("/inference/{requestId}/stream", GetStreamAsync);
    }

    private static async Task PostAsync(
        InferenceRequest request,
        InferenceRequestHandler handler,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string tenantId = ContentStoreEndpoints.GetTenantId(context);
        string requestId = Guid.NewGuid().ToString("N");

        context.Response.Headers["Request-Id"] = requestId;
        context.Response.ContentType = "application/x-ndjson";

        await handler.StartAsync(request, tenantId, requestId, context.Response.Body, cancellationToken);
    }

    private static async Task GetStreamAsync(
        string requestId,
        InferenceRequestHandler handler,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string tenantId = ContentStoreEndpoints.GetTenantId(context);

        int from = 0;
        if (context.Request.Query.TryGetValue("from", out var fromValue) && int.TryParse(fromValue, out int parsed))
            from = Math.Max(0, parsed);

        bool found = await handler.TryReconnectAsync(requestId, tenantId, from, context.Response.Body, cancellationToken);

        if (!found)
            context.Response.StatusCode = StatusCodes.Status404NotFound;
    }
}