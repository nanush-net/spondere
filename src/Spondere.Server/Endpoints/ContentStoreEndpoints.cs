using Spondere.Core.Content;
using Spondere.Server.Stores;

namespace Spondere.Server.Endpoints;

// Minimal HTTP endpoints for IContentStore. Raw bytes in/out.
// User-scoped via User-Id header.
internal static class ContentStoreEndpoints
{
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
        string userId = GetUserId(context);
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
        string userId = GetUserId(context);
        IContentStore store = registry.GetOrAdd(userId);

        ReadOnlyMemory<byte>? content = await store.GetAsync(contentRef, cancellationToken);
        if (content is null)
            return Results.NotFound();

        return Results.File(content.Value.ToArray(), "application/octet-stream");
    }

    internal static string GetUserId(HttpContext context)
    {
        string userId = context.Request.Headers["User-Id"].ToString();
        return string.IsNullOrEmpty(userId) ? "default" : userId;
    }
}