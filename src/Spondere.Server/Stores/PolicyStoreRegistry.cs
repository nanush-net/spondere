using System.Collections.Concurrent;
using Spondere.Core.Content;
using Spondere.Core.Persistence;
using Spondere.Core.Policy;

namespace Spondere.Server.Stores;

/// <summary>Holds one tool policy store per user.</summary>
/// <remarks>
/// A store is created on first access and cached. A user's tool policy lives under
/// the user's own instance directory, so every user-scoped store on the server
/// shares one layout. The user comes from the auth token at the endpoint, so the
/// store has no path to another user.
/// </remarks>
internal sealed class PolicyStoreRegistry
{
    private readonly ServerDataLayout _layout;
    private readonly ConcurrentDictionary<string, FileToolPolicyStore> _stores = new();

    internal PolicyStoreRegistry(ServerDataLayout layout)
    {
        _layout = layout;
    }

    /// <summary>Gets the tool policy store for a user, creating it when it does not exist.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's tool policy store. Never null.</returns>
    internal IPolicyStore<ToolRule> GetOrAdd(string userId)
    {
        return _stores.GetOrAdd(userId, id => new FileToolPolicyStore(_layout.InstancesRoot(id)));
    }
}
