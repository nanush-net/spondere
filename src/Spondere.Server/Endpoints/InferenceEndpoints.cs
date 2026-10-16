using Spondere.Abstractions.Inference;
using Spondere.Server.Inference;

namespace Spondere.Server.Endpoints;

/// <summary>The HTTP endpoints that serve inference.</summary>
/// <remarks>
/// Thin delegates to the inference request handler. A POST starts a request and streams its tokens; a GET
/// reconnects to an existing request from a cursor position. Both are scoped to the user named by the User-Id
/// header.
/// </remarks>
internal static class InferenceEndpoints
{
    /// <summary>Maps the inference endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    internal static void MapInferenceEndpoints(this WebApplication app)
    {
        app.MapPost("/inference", PostAsync);
        app.MapGet("/inference/{requestId}/stream", GetStreamAsync);
    }

    private static async Task PostAsync(
        LlmInferenceRequest request,
        InferenceRequestHandler handler,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = ContentStoreEndpoints.GetUserId(context);
        string requestId = Guid.NewGuid().ToString("N");

        context.Response.Headers["Request-Id"] = requestId;
        context.Response.ContentType = "application/x-ndjson";

        await handler.StartAsync(request, userId, requestId, context.Response.Body, cancellationToken);
    }

    private static async Task GetStreamAsync(
        string requestId,
        InferenceRequestHandler handler,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = ContentStoreEndpoints.GetUserId(context);

        int from = 0;
        if (context.Request.Query.TryGetValue("from", out var fromValue) && int.TryParse(fromValue, out int parsed))
            from = Math.Max(0, parsed);

        bool found = await handler.TryReconnectAsync(requestId, userId, from, context.Response.Body, cancellationToken);

        if (!found)
            context.Response.StatusCode = StatusCodes.Status404NotFound;
    }
}
