using Spondere.Abstractions.Inference;
using Spondere.Server.Auth;
using Spondere.Server.Inference;

namespace Spondere.Server.Endpoints;

/// <summary>The HTTP endpoints that serve inference.</summary>
/// <remarks>
/// Thin delegates to the inference request handler. A POST starts a request and streams its tokens; a GET
/// reconnects to an existing request from a cursor position. Both are scoped to the user the request's auth token
/// names.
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
        ServerEndpointResolver endpointResolver,
        HttpContext context,
        ILogger<InferenceRequestHandler> logger,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        string requestId = Guid.NewGuid().ToString("N");

        // The endpoint on the wire is a reference this server must resolve itself:
        // a client does not get to choose the address the server calls.
        LlmInferenceRequest resolved;
        try
        {
            resolved = await endpointResolver.ResolveAsync(request, cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            // The client shows what it is told, so the reason travels in the body. Logged as well, because a
            // failure that only exists in a response body is invisible to whoever runs this process.
            logger.LogWarning(
                "Refused inference for user {UserId}: {Reason}",
                userId,
                ex.Message);

            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new { error = ex.Message }, cancellationToken);
            return;
        }

        context.Response.Headers["Request-Id"] = requestId;
        context.Response.ContentType = "application/x-ndjson";

        await handler.StartAsync(resolved, userId, requestId, context.Response.Body, cancellationToken);
    }

    private static async Task GetStreamAsync(
        string requestId,
        InferenceRequestHandler handler,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);

        int from = 0;
        if (context.Request.Query.TryGetValue("from", out var fromValue) && int.TryParse(fromValue, out int parsed))
            from = Math.Max(0, parsed);

        bool found = await handler.TryReconnectAsync(requestId, userId, from, context.Response.Body, cancellationToken);

        if (!found)
            context.Response.StatusCode = StatusCodes.Status404NotFound;
    }
}
