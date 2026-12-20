using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Entities;

public sealed partial class EntityService // Instance
{
    /// <summary>Lists every instance.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The instances. Empty when none exist. Never null.</returns>
    public Task<IReadOnlyList<Instance>> ListInstancesAsync(CancellationToken cancellationToken) =>
        _instances.ListAsync(null, cancellationToken).AsTask();

    /// <summary>Reads an instance by id.</summary>
    /// <param name="id">The instance's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The instance, or null when it does not exist, which is an expected outcome.</returns>
    public Task<Instance?> GetInstanceAsync(string id, CancellationToken cancellationToken) =>
        _instances.ReadAsync(id, cancellationToken).AsTask();

    /// <summary>Creates an instance from an archetype and a profile.</summary>
    /// <remarks>The client mints the id. The instance is private with no category or tags.</remarks>
    /// <param name="name">The instance's name, or null.</param>
    /// <param name="archetypeRef">Id of the archetype to build from.</param>
    /// <param name="profile">The instance's config values.</param>
    /// <param name="description">The instance's description, or null.</param>
    /// <param name="cancellationToken">Cancels the create.</param>
    /// <returns>The created instance. Never null.</returns>
    public async Task<Instance> CreateInstanceAsync(
        string? name,
        string archetypeRef,
        Profile profile,
        string? description,
        CancellationToken cancellationToken)
    {
        Instance instance = new(
            EntityIds.NewId(),
            name,
            archetypeRef,
            profile,
            isPublic: false,
            description,
            category: null,
            tags: []);

        instance = await _instances.CreateAsync(instance, cancellationToken).AsTask();
        try
        {
            await _nodeProvidedTools.SeedInstanceRulesAsync(instance.Id, archetypeRef, cancellationToken);
        }
        catch
        {
            // Seeding is part of instance creation: an instance whose provided tools were never seeded
            // is broken, so it is removed rather than left behind half-initialized.
            await _instances.DeleteAsync(instance.Id, CancellationToken.None);
            throw;
        }

        OnEntityCreated?.Invoke(instance);
        return instance;
    }

    /// <summary>Updates an instance in place.</summary>
    /// <remarks>The single instance-mutation path, which config edits route through. Raises the instance-updated event so the roster cache reflects the change.</remarks>
    /// <param name="instance">The instance to persist.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>The persisted instance. Never null.</returns>
    public async Task<Instance> UpdateInstanceAsync(Instance instance, CancellationToken cancellationToken)
    {
        Instance updated = await _instances.UpdateAsync(instance, cancellationToken).AsTask();
        OnInstanceUpdated?.Invoke(updated);
        return updated;
    }

    /// <summary>Renames an instance, preserving every other field.</summary>
    /// <remarks>The instance's name is the single label every surface reads.</remarks>
    /// <param name="instanceId">Id of the instance to rename.</param>
    /// <param name="name">The new name.</param>
    /// <param name="cancellationToken">Cancels the read and write.</param>
    /// <returns>The renamed instance, or null when the instance no longer exists, as a concurrent archive leaves it.</returns>
    public async Task<Instance?> RenameInstanceAsync(
        string instanceId,
        string name,
        CancellationToken cancellationToken)
    {
        Instance? existing = await _instances.ReadAsync(instanceId, cancellationToken).AsTask();
        if (existing is null)
            return null;

        Instance renamed = new(
            existing.Id,
            name,
            existing.ArchetypeRef,
            existing.Profile,
            existing.IsPublic,
            existing.Description,
            existing.Category,
            existing.Tags,
            existing.StreamFolders);

        return await UpdateInstanceAsync(renamed, cancellationToken);
    }

    /// <summary>Sets an instance's description, preserving every other field.</summary>
    /// <remarks>The description is descriptive text about the instance - not part of its profile, so it never affects resolution or validation.</remarks>
    /// <param name="instanceId">Id of the instance to update.</param>
    /// <param name="description">The new description, or null to clear it.</param>
    /// <param name="cancellationToken">Cancels the read and write.</param>
    /// <returns>The updated instance, or null when the instance no longer exists, as a concurrent archive leaves it.</returns>
    public async Task<Instance?> UpdateInstanceDescriptionAsync(
        string instanceId,
        string? description,
        CancellationToken cancellationToken)
    {
        Instance? existing = await _instances.ReadAsync(instanceId, cancellationToken).AsTask();
        if (existing is null)
            return null;

        Instance updated = new(
            existing.Id,
            existing.Name,
            existing.ArchetypeRef,
            existing.Profile,
            existing.IsPublic,
            description,
            existing.Category,
            existing.Tags,
            existing.StreamFolders);

        return await UpdateInstanceAsync(updated, cancellationToken);
    }

    /// <summary>Archives an instance and everything that references it.</summary>
    /// <remarks>
    /// Archives the instance's streams with their tapes and removes its promotion records. Each removal raises its
    /// own event, so the roster and catalog update without a refetch. The instance entity is archived last.
    /// </remarks>
    /// <param name="instanceId">Id of the instance to archive.</param>
    /// <param name="cancellationToken">Cancels the requests.</param>
    /// <returns>True when the instance was archived; false when it did not exist.</returns>
    public async Task<bool> DeleteInstanceAsync(string instanceId, CancellationToken cancellationToken)
    {
        IReadOnlyList<EventStream> streams = await _eventStreamService.ListAsync(instanceId, null, cancellationToken);
        foreach (EventStream stream in streams)
            await ArchiveEventStreamAsync(stream.Id, cancellationToken);

        IReadOnlyList<Promoted> promoted = await _promoted.ListAsync(null, cancellationToken).AsTask();
        foreach (Promoted entry in promoted.Where(candidate => candidate.InstanceRef == instanceId))
            await DeletePromotedAsync(entry.Id, cancellationToken);

        bool deleted = await _instances.DeleteAsync(instanceId, cancellationToken).AsTask();
        if (deleted)
            OnInstanceDeleted?.Invoke(instanceId);
        return deleted;
    }
}
