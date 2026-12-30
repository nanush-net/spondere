using Spondere.Core.Content;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;
using Spondere.Core.Policy;

namespace Spondere.Server.Stores;

/// <summary>Holds the policy stores and resolves the layered view for each caller.</summary>
/// <remarks>
/// A policy that traveled with a published instance lives in the shared store; the owning user's private store
/// still holds the policies of their unpublished instances. Reads therefore go through a layered store: the
/// caller's private store first, the shared store as the fallback. Writes to a shared instance are restricted
/// to its owner or an admin. The layered store locates where an id lives through the instance stores.
/// </remarks>
internal sealed class PolicyStoreRegistry
{
    private readonly ServerDataLayout _layout;
    private readonly StoreRegistry _instances;

    internal PolicyStoreRegistry(ServerDataLayout layout, StoreRegistry instances)
    {
        _layout = layout;
        _instances = instances;
    }

    /// <summary>Gets the layered tool policy store for a caller.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <param name="isAdmin">Whether the caller holds the admin role.</param>
    /// <returns>The caller's layered tool policy store. Never null.</returns>
    internal LayeredPolicyStore<ToolRule> GetToolStore(string userId, bool isAdmin)
        => new(new FileToolPolicyStore(_layout.InstancesRoot(userId)),
               new FileToolPolicyStore(_layout.SharedInstancesRoot),
               (id, ct) => LocateAsync(userId, id, ct),
               userId, isAdmin);

    /// <summary>Gets the layered dispatch policy store for a caller.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <param name="isAdmin">Whether the caller holds the admin role.</param>
    /// <returns>The caller's layered dispatch policy store. Never null.</returns>
    internal LayeredPolicyStore<DispatchRule> GetDispatchStore(string userId, bool isAdmin)
        => new(new FileDispatchPolicyStore(_layout.InstancesRoot(userId)),
               new FileDispatchPolicyStore(_layout.SharedInstancesRoot),
               (id, ct) => LocateAsync(userId, id, ct),
               userId, isAdmin);

    /// <summary>Reports where an instance id lives, private first, matching the layered read order.</summary>
    private async ValueTask<PolicyLocation> LocateAsync(string userId, string id, CancellationToken cancellationToken)
    {
        Instance? mine = await _instances.GetInstanceStore(userId).ReadAsync(id, cancellationToken);
        if (mine is not null)
            return new PolicyLocation(IsShared: false, OwnerId: mine.OwnerId);

        Instance? shared = await _instances.GetSharedInstanceStore().ReadAsync(id, cancellationToken);
        return shared is null
            ? new PolicyLocation(IsShared: false, OwnerId: null)
            : new PolicyLocation(IsShared: true, OwnerId: shared.OwnerId);
    }
}
