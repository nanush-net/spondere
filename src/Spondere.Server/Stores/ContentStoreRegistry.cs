using System.Collections.Concurrent;
using Spondere.Core.Content;

namespace Spondere.Server.Stores;

// Per-tenant FileContentStore registry. One store per tenant, cached.
// Tenant root: {root}/{tenantId}/content/
internal sealed class ContentStoreRegistry
{
    private readonly string _root;
    private readonly ConcurrentDictionary<string, FileContentStore> _stores = new();

    internal ContentStoreRegistry(string root)
    {
        _root = root;
    }

    internal IContentStore GetOrAdd(string tenantId)
    {
        return _stores.GetOrAdd(tenantId, id =>
        {
            string tenantRoot = Path.Combine(_root, id, "content");
            return new FileContentStore(tenantRoot);
        });
    }
}