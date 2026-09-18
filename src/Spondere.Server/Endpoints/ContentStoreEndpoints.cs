using Spondere.Core.Content;
using Spondere.Server.Stores;

namespace Spondere.Server.Endpoints;

// Minimal HTTP endpoints for IContentStore. Raw bytes in/out.
// Tenant-scoped via Tenant-Id header.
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
        string tenantId = GetTenantId(context);
        IContentStore store = registry.GetOrAdd(tenantId);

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
        string tenantId = GetTenantId(context);
        IContentStore store = registry.GetOrAdd(tenantId);

        ReadOnlyMemory<byte> content = await store.GetAsync(contentRef, cancellationToken);

        return Results.File(content.ToArray(), "application/octet-stream");
    }

    internal static string GetTenantId(HttpContext context)
    {
        string tenantId = context.Request.Headers["Tenant-Id"].ToString();
        return string.IsNullOrEmpty(tenantId) ? "default" : tenantId;
    }
}