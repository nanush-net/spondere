using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;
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
    /// <remarks>The client mints the id. The validation hash defaults to the graph's own hash and can be set when the caller knows better, for example an imported archetype that failed validation.</remarks>
    /// <param name="name">The archetype's name, or null.</param>
    /// <param name="graph">The graph topology.</param>
    /// <param name="layout">The config page layout.</param>
    /// <param name="cancellationToken">Cancels the create.</param>
    /// <param name="projections">Projection ids the archetype uses, or null when it declares none.</param>
    /// <param name="controlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    /// <param name="entryNodeId">The entry node's trigger node id, or null when the archetype declares none.</param>
    /// <param name="notes">The author-placed notes to carry onto the new archetype, or null for none.</param>
    /// <param name="validationHash">The validation hash to stamp, or null to use the graph's own hash.</param>
    /// <returns>The created archetype. Never null.</returns>
    public async Task<Archetype> CreateArchetypeAsync(
        string? name,
        ArchetypeGraph graph,
        ConfigPageLayout layout,
        CancellationToken cancellationToken,
        IReadOnlyList<string>? projections = null,
        ControlTriggerBindings? controlTriggerBindings = null,
        string? entryNodeId = null,
        IReadOnlyList<ArchetypeNote>? notes = null,
        string? validationHash = null)
    {
        Archetype archetype = new(
            EntityIds.NewId(),
            name,
            graph,
            layout,
            validationHash: validationHash ?? graph.GraphHash,
            projections: projections,
            controlTriggerBindings: controlTriggerBindings,
            entryNodeId: entryNodeId,
            notes: notes);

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
