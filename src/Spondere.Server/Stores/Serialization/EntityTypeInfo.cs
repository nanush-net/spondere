using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

// Per-entity-type logic for FileEntityStore<T>: everything the generic store
// cannot know about a concrete entity type.
// - Extract the entity's ID
// - Match the entity against a StoreFilter
//
// This keeps FileEntityStore<T> generic and type-agnostic while the
// entity-specific logic lives in one place per type. Serialization options
// are not per-type - the whole system uses SpondereJson.Options.
//
// ID assignment is the caller's responsibility, not the store's. The store
// persists what it's given.
internal abstract class EntityTypeInfo<T> where T : class
{
    public abstract string GetId(T entity);

    public abstract bool MatchesFilter(T entity, StoreFilter filter);
}