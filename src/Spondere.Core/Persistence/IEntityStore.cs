namespace Spondere.Core.Persistence;

/// <summary>One store for every server-side entity type.</summary>
/// <remarks>
/// The store is file-backed JSON with per-user scoping. The caller assigns entity ids; the store persists
/// what it is given and returns the persisted entity. A create with an empty id or a pre-existing id is
/// rejected.
/// A specialized query interface sits on top of the store and filters its results.
/// </remarks>
/// <typeparam name="T">The entity type the store holds.</typeparam>
public interface IEntityStore<T> where T : class
{
    /// <summary>Creates an entity.</summary>
    /// <param name="entity">The entity to create. Its id must be non-empty and unused.</param>
    /// <param name="cancellationToken">Cancels the create.</param>
    /// <returns>The persisted entity. Never null.</returns>
    ValueTask<T> CreateAsync(T entity, CancellationToken cancellationToken);

    /// <summary>Reads an entity by id.</summary>
    /// <param name="id">The entity's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The entity, or null when no entity holds the id.</returns>
    ValueTask<T?> ReadAsync(string id, CancellationToken cancellationToken);

    /// <summary>Updates an existing entity.</summary>
    /// <param name="entity">The entity to persist.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>The persisted entity. Never null.</returns>
    ValueTask<T> UpdateAsync(T entity, CancellationToken cancellationToken);

    /// <summary>Deletes an entity by id.</summary>
    /// <param name="id">The entity's id.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    /// <returns>True when an entity was deleted; false when no entity held the id.</returns>
    ValueTask<bool> DeleteAsync(string id, CancellationToken cancellationToken);

    /// <summary>Lists the entities that match a filter.</summary>
    /// <param name="filter">Filter to apply, or null to list every entity.</param>
    /// <param name="cancellationToken">Cancels the list.</param>
    /// <returns>The matching entities. Empty when none match. Never null.</returns>
    ValueTask<IReadOnlyList<T>> ListAsync(EntityStoreFilter? filter, CancellationToken cancellationToken);
}
