using System.Collections.Concurrent;
using Spondere.Core.Content;

namespace Spondere.Server.Stores;

// Per-user FileContentStore registry. One store per user, cached.
// User root: {root}/{userId}/content/
internal sealed class ContentStoreRegistry
{
    private readonly string _root;
    private readonly ConcurrentDictionary<string, FileContentStore> _stores = new();

    internal ContentStoreRegistry(string root)
    {
        _root = root;
    }

    internal IContentStore GetOrAdd(string userId)
    {
        return _stores.GetOrAdd(userId, id =>
        {
            string userRoot = Path.Combine(_root, id, "content");
            return new FileContentStore(userRoot);
        });
    }
}