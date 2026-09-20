using System.Text.Json;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

// Type-specific serialization and ID/filter logic for FileStore<T>.
// Each entity type registers a StoreSerializer<T> that knows how to:
// - Assign a store-generated ID to a new entity
// - Extract the ID from an entity
// - Match an entity against a StoreFilter
// - Provide JSON serialization options
//
// This keeps FileStore<T> generic and type-agnostic while the
// entity-specific logic lives in one place per type.
internal abstract class StoreSerializer<T> where T : class
{
    public abstract JsonSerializerOptions Options { get; }

    public abstract T AssignId(T entity, string id);

    public abstract string GetId(T entity);

    public abstract bool MatchesFilter(T entity, StoreFilter filter);
}