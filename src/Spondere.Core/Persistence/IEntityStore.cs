namespace Spondere.Core.Persistence;

// One abstract store for all server-side entity types (D-CS-006).
// CRUD + List with filters. v1 is file-backed JSON, per-user scoping;
// the future extension is DB-backed with visibility enforced and access
// control. The server writes entities; clients read them through seam
// interfaces. Specialized query interfaces sit on top and filter Store
// results (D-CS-006).
//
// The caller assigns entity IDs. The store persists what it's given and
// returns the persisted entity. The store rejects creates with an empty
// ID or a pre-existing ID.
public interface IEntityStore<T> where T : class
{
    ValueTask<T> CreateAsync(T entity, CancellationToken cancellationToken);

    ValueTask<T?> ReadAsync(string id, CancellationToken cancellationToken);

    ValueTask<T> UpdateAsync(T entity, CancellationToken cancellationToken);

    ValueTask<bool> DeleteAsync(string id, CancellationToken cancellationToken);

    ValueTask<IReadOnlyList<T>> ListAsync(StoreFilter? filter, CancellationToken cancellationToken);
}