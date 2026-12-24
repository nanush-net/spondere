using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>An entity store that layers the shared store over a user's private store.</summary>
/// <remarks>
/// Reads resolve private first, then shared. Lists concatenate both stores and apply the same filter to each.
/// Writes never cross stores: an update to a private entity stays in the user's store, and an update to a shared
/// entity requires the caller to own it or hold the admin role. Deletes of shared entities archive into the
/// shared archive mirror and are admin-only. Creates land in the user's store and are refused when the id exists
/// in either store, so a crafted id cannot shadow a shared entity.
/// <para>
/// The owner id is pinned on every write. An incoming null keeps the stored owner id, so a client that round-trips
/// an entity without one cannot strip ownership. A non-admin caller keeps the stored owner id whatever they send.
/// Only an admin may set or change it, and no update may clear it.
/// </para>
/// <para>
/// The locate-then-write window between a read and an update is accepted: an entity can move stores between the
/// two, the failure mode is a refused write, and closing the window would require locking across both stores.
/// </para>
/// </remarks>
/// <typeparam name="T">The entity type the store holds.</typeparam>
internal sealed class LayeredEntityStore<T> : IEntityStore<T> where T : class, IOwnedEntity
{
    private readonly IEntityStore<T> _userStore;
    private readonly IEntityStore<T> _sharedStore;
    private readonly string _userId;
    private readonly bool _isAdmin;

    /// <summary>Creates the layered store.</summary>
    /// <param name="userStore">The caller's private store.</param>
    /// <param name="sharedStore">The shared store every caller reads through.</param>
    /// <param name="userId">Id of the caller. Used to authorize shared-entity writes.</param>
    /// <param name="isAdmin">Whether the caller holds the admin role.</param>
    internal LayeredEntityStore(IEntityStore<T> userStore, IEntityStore<T> sharedStore, string userId, bool isAdmin)
    {
        _userStore = userStore;
        _sharedStore = sharedStore;
        _userId = userId;
        _isAdmin = isAdmin;
    }

    /// <summary>Creates an entity in the caller's private store.</summary>
    /// <remarks>
    /// The create is refused when the id exists in either store. A shared entity with the colliding id is never
    /// overwritten or shadowed.
    /// </remarks>
    /// <param name="entity">The entity to create.</param>
    /// <param name="cancellationToken">Cancels the create.</param>
    /// <returns>The persisted entity. Never null.</returns>
    /// <exception cref="InvalidOperationException">The id is empty, or an entity with that id exists in the private or the shared store.</exception>
    public async ValueTask<T> CreateAsync(T entity, CancellationToken cancellationToken)
    {
        string id = entity.Id;

        if (string.IsNullOrEmpty(id))
            throw new InvalidOperationException("Entity ID must be set before create. The caller is responsible for ID assignment.");

        // The user's store is checked first: a hit there settles the refusal without a second read. The shared
        // store is consulted only when the id is absent privately.
        T? privateEntity = await _userStore.ReadAsync(id, cancellationToken);

        if (privateEntity is not null)
            throw new InvalidOperationException($"Entity '{id}' already exists.");

        T? sharedEntity = await _sharedStore.ReadAsync(id, cancellationToken);

        if (sharedEntity is not null)
            throw new InvalidOperationException($"Entity '{id}' already exists.");

        return await _userStore.CreateAsync(PinOwner(entity, storedOwner: null), cancellationToken);
    }

    /// <summary>Reads an entity by id.</summary>
    /// <param name="id">The entity's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The private entity when one exists; otherwise the shared entity; otherwise null.</returns>
    public async ValueTask<T?> ReadAsync(string id, CancellationToken cancellationToken)
    {
        T? privateEntity = await _userStore.ReadAsync(id, cancellationToken);
        return privateEntity ?? await _sharedStore.ReadAsync(id, cancellationToken);
    }

    /// <summary>Reports where an id lives.</summary>
    /// <remarks>The private store is checked first, matching the read order.</remarks>
    /// <param name="id">The entity's id.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The location and the entity found there, when one was.</returns>
    private async ValueTask<(EntityLocation Location, T? Entity)> LocateAsync(string id, CancellationToken cancellationToken)
    {
        T? privateEntity = await _userStore.ReadAsync(id, cancellationToken);
        if (privateEntity is not null)
            return (EntityLocation.Private, privateEntity);

        T? sharedEntity = await _sharedStore.ReadAsync(id, cancellationToken);
        return sharedEntity is null
            ? (EntityLocation.Missing, null)
            : (EntityLocation.Shared, sharedEntity);
    }

    /// <summary>Updates an existing entity.</summary>
    /// <remarks>
    /// An entity found in the shared store is updated only when the caller's id matches its owner id or the
    /// caller is an admin. A private entity keeps the user's store semantics unchanged.
    /// </remarks>
    /// <param name="entity">The entity to persist.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>The persisted entity. Never null.</returns>
    /// <exception cref="SharedEntityForbiddenException">The entity lives in the shared store and the caller is neither its owner nor an admin.</exception>
    /// <exception cref="InvalidOperationException">No entity holds the id.</exception>
    public async ValueTask<T> UpdateAsync(T entity, CancellationToken cancellationToken)
    {
        string id = entity.Id;
        (EntityLocation location, T? existing) = await LocateAsync(id, cancellationToken);
        T pinned = PinOwner(entity, existing?.OwnerId);

        if (location == EntityLocation.Private)
            return await _userStore.UpdateAsync(pinned, cancellationToken);

        if (location == EntityLocation.Shared && existing is not null)
        {
            if (existing.OwnerId != _userId && !_isAdmin)
                throw new SharedEntityForbiddenException($"Entity '{id}' is shared and may only be modified by its owner or an admin.");

            return await _sharedStore.UpdateAsync(pinned, cancellationToken);
        }

        // The id is nowhere: fall back to the user store so it reports the not-found the way it always has.
        return await _userStore.UpdateAsync(pinned, cancellationToken);
    }

    /// <summary>Archives an entity by id.</summary>
    /// <remarks>
    /// A private entity follows the user store's existing archive behavior. A shared entity archives into the
    /// shared archive mirror and requires the admin role.
    /// </remarks>
    /// <param name="id">The entity's id.</param>
    /// <param name="cancellationToken">Cancels the archive.</param>
    /// <returns>True when an entity was archived; false when no entity held the id.</returns>
    /// <exception cref="SharedEntityForbiddenException">The entity lives in the shared store and the caller is not an admin.</exception>
    public async ValueTask<bool> DeleteAsync(string id, CancellationToken cancellationToken)
    {
        (EntityLocation location, _) = await LocateAsync(id, cancellationToken);

        if (location == EntityLocation.Private)
            return await _userStore.DeleteAsync(id, cancellationToken);

        if (location == EntityLocation.Missing)
            return false;

        if (!_isAdmin)
            throw new SharedEntityForbiddenException($"Entity '{id}' is shared and only an admin can archive it.");

        return await _sharedStore.DeleteAsync(id, cancellationToken);
    }

    /// <summary>Lists the entities that match a filter, across both stores.</summary>
    /// <remarks>The same filter applies to both stores. The private listing comes first.</remarks>
    /// <param name="filter">Filter to apply, or null to list every entity.</param>
    /// <param name="cancellationToken">Cancels the list.</param>
    /// <returns>The matching entities from both stores. Empty when none match. Never null.</returns>
    public async ValueTask<IReadOnlyList<T>> ListAsync(EntityStoreFilter? filter, CancellationToken cancellationToken)
    {
        IReadOnlyList<T> privateEntities = await _userStore.ListAsync(filter, cancellationToken);
        IReadOnlyList<T> sharedEntities = await _sharedStore.ListAsync(filter, cancellationToken);

        if (privateEntities.Count == 0)
            return sharedEntities;

        List<T> combined = new(privateEntities);
        combined.AddRange(sharedEntities);
        return combined;
    }

    /// <summary>Pins the owner id an update is allowed to carry.</summary>
    /// <remarks>
    /// An incoming null keeps the stored owner id, so a client that round-trips an entity without one cannot
    /// strip ownership. A non-admin keeps the stored owner id whatever the incoming value says. An admin may set
    /// or change the owner id to a non-null value; clearing it is not possible through an update.
    /// </remarks>
    /// <param name="entity">The entity to pin.</param>
    /// <param name="storedOwner">The owner id on the stored entity, or null when there is none or the id is unclaimed.</param>
    /// <returns>The entity to persist. The original when the pinned owner id matches the incoming one.</returns>
    private T PinOwner(T entity, string? storedOwner)
    {
        string? pinned = entity.OwnerId;

        if (pinned is null || (!_isAdmin && pinned != storedOwner))
            pinned = storedOwner;

        return pinned == entity.OwnerId ? entity : (T)entity.WithOwnerId(pinned);
    }

    /// <summary>Where an id lives.</summary>
    private enum EntityLocation
    {
        /// <summary>The id is in neither store.</summary>
        Missing,

        /// <summary>The id is in the caller's private store.</summary>
        Private,

        /// <summary>The id is in the shared store.</summary>
        Shared,
    }
}
