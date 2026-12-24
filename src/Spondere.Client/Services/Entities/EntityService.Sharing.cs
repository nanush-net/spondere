using Spondere.Client.Server;
using Spondere.Core.Entities;

namespace Spondere.Client.Services.Entities;

/// <summary>The publish, copy, and archive operations of the sharing feature.</summary>
public sealed partial class EntityService
{
    /// <summary>Publishes an instance to the shared store.</summary>
    /// <remarks>Raises the instance-updated event once the copy is in place, so catalog subscribers refetch.</remarks>
    /// <param name="id">Id of the instance to publish.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The published instance, as the server stored it.</returns>
    /// <exception cref="ServerRefusedException">The server refused the publish and said why.</exception>
    public async Task<Instance> PublishInstanceAsync(string id, CancellationToken cancellationToken)
    {
        Instance published = await _sharing.PublishInstanceAsync(id, cancellationToken);
        OnInstanceUpdated?.Invoke(published);
        return published;
    }

    /// <summary>Publishes an archetype to the shared store.</summary>
    /// <remarks>Raises the archetype-updated event once the copy is in place, so catalog subscribers refetch.</remarks>
    /// <param name="id">Id of the archetype to publish.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The published archetype, as the server stored it.</returns>
    /// <exception cref="ServerRefusedException">The server refused the publish and said why.</exception>
    public async Task<Archetype> PublishArchetypeAsync(string id, CancellationToken cancellationToken)
    {
        Archetype published = await _sharing.PublishArchetypeAsync(id, cancellationToken);
        OnArchetypeUpdated?.Invoke(published);
        return published;
    }

    /// <summary>Publishes an archetype and its instances as one all-or-nothing bundle.</summary>
    /// <remarks>Raises the archetype and instance update events once the bundle is in place, so catalog subscribers refetch.</remarks>
    /// <param name="archetypeId">Id of the archetype to publish.</param>
    /// <param name="instanceIds">Ids of the instances to publish with it.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="ServerRefusedException">The server refused the bundle and said why. Nothing was published.</exception>
    public async Task PublishBundleAsync(string archetypeId, IReadOnlyList<string> instanceIds, CancellationToken cancellationToken)
    {
        PublishBundleOutcome published = await _sharing.PublishBundleAsync(archetypeId, instanceIds, cancellationToken);
        OnArchetypeUpdated?.Invoke(published.Archetype);
        foreach (Instance instance in published.Instances)
            OnInstanceUpdated?.Invoke(instance);
    }

    /// <summary>Copies a shared instance into the caller's private store.</summary>
    /// <remarks>Raises the created event for the copy, so catalog subscribers refetch. Does not raise an event for the archetype copy; the archetypes list refreshes on the next archetype event.</remarks>
    /// <param name="id">Id of the shared instance to copy.</param>
    /// <param name="copyArchetype">Whether the referenced archetype is copied as well and the instance points at the copy.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The copied instance, as the server stored it.</returns>
    /// <exception cref="ServerRefusedException">The server refused the copy and said why.</exception>
    public async Task<Instance> CopyInstanceToPrivateAsync(string id, bool copyArchetype, CancellationToken cancellationToken)
    {
        Instance copied = await _sharing.CopyInstanceToPrivateAsync(id, copyArchetype, cancellationToken);
        OnEntityCreated?.Invoke(copied);
        return copied;
    }

    /// <summary>Copies a shared archetype into the caller's private store.</summary>
    /// <remarks>Raises the created event for the copy, so catalog subscribers refetch.</remarks>
    /// <param name="id">Id of the shared archetype to copy.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The copied archetype, as the server stored it.</returns>
    /// <exception cref="ServerRefusedException">The server refused the copy and said why.</exception>
    public async Task<Archetype> CopyArchetypeToPrivateAsync(string id, CancellationToken cancellationToken)
    {
        Archetype copied = await _sharing.CopyArchetypeToPrivateAsync(id, cancellationToken);
        OnEntityCreated?.Invoke(copied);
        return copied;
    }

    /// <summary>Archives a shared entity into the shared archive mirror.</summary>
    /// <remarks>Admin-only. Raises the matching deleted event when an entity was archived, so catalog subscribers refetch.</remarks>
    /// <param name="kind">The kind of shared entity to archive.</param>
    /// <param name="id">Id of the shared entity to archive.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when an entity was archived; false when none held the id.</returns>
    /// <exception cref="ServerRefusedException">The caller is not an admin, or the server refused and said why.</exception>
    public async Task<bool> ArchiveSharedAsync(SharedEntityKind kind, string id, CancellationToken cancellationToken)
    {
        bool archived = await _sharing.ArchiveSharedAsync(kind, id, cancellationToken);
        if (!archived)
            return false;

        if (kind == SharedEntityKind.Instance)
            OnInstanceDeleted?.Invoke(id);
        else
            OnArchetypeDeleted?.Invoke(id);

        return true;
    }
}
