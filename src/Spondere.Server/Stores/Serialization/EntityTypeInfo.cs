using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>What the generic entity store needs to know about one entity type.</summary>
/// <remarks>
/// Supplies how to read an entity's id and how to match it against a store filter. This keeps the file-backed
/// store generic and type-agnostic while the entity-specific logic lives in one place per type.
/// Serialization options are not per-type; the whole system uses one shared profile.
/// Assigning an entity's id is the caller's responsibility, not the store's: the store persists what it is
/// given.
/// </remarks>
/// <typeparam name="T">The entity type the info describes.</typeparam>
internal abstract class EntityTypeInfo<T> where T : class
{
    /// <summary>Reads the entity's id.</summary>
    /// <param name="entity">The entity to read.</param>
    /// <returns>The entity's id.</returns>
    public abstract string GetId(T entity);

    /// <summary>Reports whether an entity matches a filter.</summary>
    /// <param name="entity">The entity to test.</param>
    /// <param name="filter">The filter to match against.</param>
    /// <returns>True when the entity matches every predicate; false otherwise.</returns>
    public abstract bool MatchesFilter(T entity, EntityStoreFilter filter);
}
