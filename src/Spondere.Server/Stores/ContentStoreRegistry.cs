using System.Collections.Concurrent;
using Spondere.Core.Content;

namespace Spondere.Server.Stores;

/// <summary>Holds one content store per user.</summary>
/// <remarks>
/// A store is created on first access and cached. A user's content lives under the user's own directory, so
/// every user-scoped store on the server shares one layout.
/// </remarks>
internal sealed class ContentStoreRegistry
{
    private readonly ServerDataLayout _layout;
    private readonly ConcurrentDictionary<string, FileContentStore> _stores = new();

    internal ContentStoreRegistry(ServerDataLayout layout)
    {
        _layout = layout;
    }

    /// <summary>Gets the content store for a user, creating it when it does not exist.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's content store. Never null.</returns>
    internal IContentStore GetOrAdd(string userId)
    {
        return _stores.GetOrAdd(userId, id => new FileContentStore(_layout.ContentRoot(id)));
    }
}
