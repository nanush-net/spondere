using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Entities;

public sealed partial class EntityService // Archetype
{
    /// <summary>Lists every archetype.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The archetypes. Empty when none exist. Never null.</returns>
    public Task<IReadOnlyList<Archetype>> ListArchetypesAsync(CancellationToken cancellationToken) =>
        _archetypes.ListAsync(null, cancellationToken).AsTask();

    /// <summary>Reads an archetype by id.</summary>
    /// <param name="id">The archetype's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The archetype, or null when it does not exist, which is an expected outcome.</returns>
    public Task<Archetype?> GetArchetypeAsync(string id, CancellationToken cancellationToken) =>
        _archetypes.ReadAsync(id, cancellationToken).AsTask();

    /// <summary>Creates an archetype.</summary>
    /// <remarks>
    /// An empty <paramref name="archetype"/> id is minted; a non-empty id is kept as given, so a caller
    /// seeding a known archetype keeps its id. The validation hash is the caller's to set: an archetype that
    /// has not been validated carries an empty hash and is validated at build time.
    /// </remarks>
    /// <param name="archetype">The archetype to create. An empty <see cref="Archetype.Id"/> means mint a new one.</param>
    /// <param name="cancellationToken">Cancels the create.</param>
    /// <returns>The created archetype. Never null.</returns>
    public async Task<Archetype> CreateArchetypeAsync(Archetype archetype, CancellationToken cancellationToken)
    {
        archetype = new Archetype(
            EntityIds.EnsureId(archetype.Id),
            archetype.Name,
            archetype.Graph,
            archetype.Layout,
            archetype.ValidationHash,
            archetype.Projections,
            archetype.ControlTriggerBindings,
            archetype.EntryNodeId,
            archetype.Notes,
            archetype.OwnerId);

        archetype = await _archetypes.CreateAsync(archetype, cancellationToken).AsTask();
        OnEntityCreated?.Invoke(archetype);
        return archetype;
    }

    /// <summary>Updates an archetype in place.</summary>
    /// <remarks>The single archetype-mutation path, which editor saves route through. Raises the archetype-updated event so the catalog cache reflects the change.</remarks>
    /// <param name="archetype">The archetype to persist.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>The persisted archetype. Never null.</returns>
    public async Task<Archetype> UpdateArchetypeAsync(Archetype archetype, CancellationToken cancellationToken)
    {
        Archetype updated = await _archetypes.UpdateAsync(archetype, cancellationToken).AsTask();
        OnArchetypeUpdated?.Invoke(updated);
        return updated;
    }

    /// <summary>Deletes an archetype.</summary>
    /// <remarks>
    /// Only an archetype no instance references is deleted: an instance is built from its archetype, so removing
    /// the archetype would leave the instance with nothing to resolve. The caller reports the refusal, because
    /// the user has to remove or repoint the instances first.
    /// </remarks>
    /// <param name="archetypeId">Id of the archetype to delete.</param>
    /// <param name="cancellationToken">Cancels the reads and the delete.</param>
    /// <returns>The outcome. Never null.</returns>
    public async Task<DeleteArchetypeResult> DeleteArchetypeAsync(
        string archetypeId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Instance> instances = await _instances.ListAsync(null, cancellationToken).AsTask();
        IReadOnlyList<string> referencing = instances
            .Where(instance => instance.ArchetypeRef == archetypeId)
            .Select(instance => instance.Id)
            .ToList();

        if (referencing.Count > 0)
            return DeleteArchetypeResult.Referenced(referencing);

        bool deleted = await _archetypes.DeleteAsync(archetypeId, cancellationToken).AsTask();
        if (deleted)
            OnArchetypeDeleted?.Invoke(archetypeId);

        return deleted ? DeleteArchetypeResult.Deleted() : DeleteArchetypeResult.Missing();
    }
}
