using Spondere.Core.Content;
using Spondere.Server.Auth;
using Spondere.Server.Stores;

namespace Spondere.Server.Endpoints;

/// <summary>The HTTP endpoints that serve a content store.</summary>
/// <remarks>Content travels as raw bytes in and out. Every request is scoped to the user the request's auth token names.</remarks>
internal static class ContentStoreEndpoints
{
    /// <summary>Maps the content store endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    internal static void MapContentStoreEndpoints(this WebApplication app)
    {
        app.MapPost("/content/{contentRef}", StoreAsync);
        app.MapGet("/content/{contentRef}", GetAsync);
    }

    private static async Task<IResult> StoreAsync(
        string contentRef,
        ContentStoreRegistry registry,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        IContentStore store = registry.GetOrAdd(userId);

        using MemoryStream ms = new();
        await context.Request.Body.CopyToAsync(ms, cancellationToken);

        await store.StoreAsync(contentRef, ms.ToArray(), cancellationToken);

        return Results.Ok();
    }

    private static async Task<IResult> GetAsync(
        string contentRef,
        ContentStoreRegistry registry,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        IContentStore store = registry.GetOrAdd(userId);

        ReadOnlyMemory<byte>? content = await store.GetAsync(contentRef, cancellationToken);
        if (content is null)
            return Results.NotFound();

        return Results.File(content.Value.ToArray(), "application/octet-stream");
    }
}
