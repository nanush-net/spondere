using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;

namespace Spondere.Abstractions.Types;

/// <summary>Reads and writes a set of pools in one scope.</summary>
/// <remarks>
/// One implementation per scope (Local, Server). Each implementation manages its own directory
/// and its own registry file. The facade merges across stores.
/// </remarks>
public interface IPoolStore
{
    /// <summary>Creates a pool.</summary>
    /// <param name="name">The pool's display name.</param>
    /// <param name="typeName">The type name the pool holds entries for.</param>
    /// <param name="componentScope">The pool's scope.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The created pool descriptor. Never null.</returns>
    Task<PoolDescriptor> CreatePoolAsync(string name, string typeName, ComponentScope componentScope, CancellationToken cancellationToken);

    /// <summary>Renames a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="newName">The new display name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task RenamePoolAsync(string poolId, string newName, CancellationToken cancellationToken);

    /// <summary>Deletes a pool and its entries.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task DeletePoolAsync(string poolId, CancellationToken cancellationToken);

    /// <summary>Lists the pools for a type.</summary>
    /// <param name="typeName">The type name to filter by.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pools of the type. Empty when none exist. Never null.</returns>
    Task<IReadOnlyList<PoolDescriptor>> ListPoolsAsync(string typeName, CancellationToken cancellationToken);

    /// <summary>Lists every pool in the store.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>All pools. Empty when none exist. Never null.</returns>
    Task<IReadOnlyList<PoolDescriptor>> ListAllPoolsAsync(CancellationToken cancellationToken);

    /// <summary>Reads a pool's entries.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pool's entries. Empty when the pool file does not exist. Never null.</returns>
    Task<IReadOnlyList<PoolEntry>> GetEntriesAsync(string poolId, CancellationToken cancellationToken);

    /// <summary>Adds an entry to a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to add.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The pool already holds an entry with the id.</exception>
    Task AddEntryAsync(string poolId, PoolEntry entry, CancellationToken cancellationToken);

    /// <summary>Updates an entry in a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The pool holds no entry with the id.</exception>
    Task UpdateEntryAsync(string poolId, PoolEntry entry, CancellationToken cancellationToken);

    /// <summary>Replaces an entry in a pool, allowing its id to change.</summary>
    /// <remarks>
    /// The replacement is one write of the whole entry file, so the new content is in place before the old
    /// one is gone: a failure leaves the previous entry intact. Renaming is therefore never a removal followed
    /// by an addition, and never leaves the pool short an entry.
    /// </remarks>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="originalId">The id of the entry being replaced.</param>
    /// <param name="entry">The entry to store in its place.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The pool holds no entry with <paramref name="originalId"/>, or another entry already uses the replacement's id.</exception>
    Task RenameEntryAsync(string poolId, string originalId, PoolEntry entry, CancellationToken cancellationToken);

    /// <summary>Reads a single entry from a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entryId">The entry's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The entry, or null when the pool or entry does not exist.</returns>
    Task<PoolEntry?> GetEntryAsync(string poolId, string entryId, CancellationToken cancellationToken);

    /// <summary>Removes an entry from a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entryId">Id of the entry to remove.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task RemoveEntryAsync(string poolId, string entryId, CancellationToken cancellationToken);
}