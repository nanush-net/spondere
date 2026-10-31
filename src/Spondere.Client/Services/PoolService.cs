using Spondere.Abstractions;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;
using Spondere.Config;
using Spondere.Inference;

namespace Spondere.Client.Services;

/// <summary>Facade over the pool stores of both scopes.</summary>
/// <remarks>
/// Merges entries across scopes. Pool lifecycle routes to the store matching the scope. Rename and delete
/// find the owning store by searching both registries. An internal cache invalidates on any write.
/// An endpoint entry rename also moves the endpoint's stored credential, so a rename cannot silently orphan it.
/// </remarks>
public sealed class PoolService : IPoolEntryProvider
{
    private readonly IPoolStore _localStore;
    private readonly IPoolStore _serverStore;
    private readonly TypeRegistry _typeRegistry;
    private readonly SecretService _secrets;

    private readonly SemaphoreSlim _cacheLock = new(1, 1);
    private Dictionary<string, IReadOnlyList<PoolEntry>> _entryCache = [];
    private Dictionary<string, IReadOnlyList<PoolDescriptor>> _poolCache = [];

    internal PoolService(
        IPoolStore localStore,
        IPoolStore serverStore,
        TypeRegistry typeRegistry,
        SecretService secrets)
    {
        _localStore = localStore;
        _serverStore = serverStore;
        _typeRegistry = typeRegistry;
        _secrets = secrets;
    }

    /// <summary>Gets the entries of a type within a scope.</summary>
    /// <param name="typeName">The type name to look up.</param>
    /// <param name="scope">The scope to read. Null merges both scopes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The merged entries. Empty when no pool holds entries. Never null.</returns>
    public async Task<IReadOnlyList<PoolEntry>> GetEntriesAsync(string typeName, ComponentScope? scope, CancellationToken cancellationToken)
    {
        string cacheKey = CacheKey(typeName, scope);

        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            if (_entryCache.TryGetValue(cacheKey, out IReadOnlyList<PoolEntry>? cached))
                return cached;
        }
        finally
        {
            _cacheLock.Release();
        }

        // The store reads run outside the lock: holding it across I/O would stall
        // every other pool read in the process for the duration of the slowest one.
        // A concurrent write invalidates the cache after this read finishes, so a
        // stale entry cannot outlive the write that superseded it.
        IReadOnlyList<PoolDescriptor> pools = await ListPoolsAsync(typeName, scope, cancellationToken);

        List<PoolEntry> entries = [];
        foreach (PoolDescriptor pool in pools)
            entries.AddRange(await StoreOf(pool.ComponentScope).GetEntriesAsync(pool.Id, cancellationToken));

        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            _entryCache[cacheKey] = entries;
        }
        finally
        {
            _cacheLock.Release();
        }

        return entries;
    }

    /// <summary>Gets entries from one specific pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pool's entries. Empty when the pool holds none or the pool does not exist. Never null.</returns>
    public async Task<IReadOnlyList<PoolEntry>> GetPoolEntriesAsync(string poolId, CancellationToken cancellationToken)
    {
        PoolDescriptor? descriptor = await FindPoolAsync(poolId, cancellationToken);
        if (descriptor is null)
            return [];

        return await StoreOf(descriptor.ComponentScope).GetEntriesAsync(poolId, cancellationToken);
    }

    /// <summary>Lists the pools of a type within a scope.</summary>
    /// <param name="typeName">The type name to look up.</param>
    /// <param name="scope">The scope to read. Null merges both scopes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pools. Empty when none exist. Never null.</returns>
    public async Task<IReadOnlyList<PoolDescriptor>> ListPoolsAsync(string typeName, ComponentScope? scope, CancellationToken cancellationToken)
    {
        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            if (_poolCache.TryGetValue(CacheKey(typeName, scope), out IReadOnlyList<PoolDescriptor>? cached))
                return cached;
        }
        finally
        {
            _cacheLock.Release();
        }

        List<PoolDescriptor> merged = [];

        if (scope is null or ComponentScope.Local)
            merged.AddRange(await _localStore.ListPoolsAsync(typeName, cancellationToken));

        if (scope is null or ComponentScope.Server)
            merged.AddRange(await _serverStore.ListPoolsAsync(typeName, cancellationToken));

        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            _poolCache[CacheKey(typeName, scope)] = merged;
        }
        finally
        {
            _cacheLock.Release();
        }

        return merged;
    }

    /// <summary>Lists the pools of a type across both scopes.</summary>
    /// <typeparam name="T">The graph type.</typeparam>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pools. Empty when none exist. Never null.</returns>
    public async Task<IReadOnlyList<PoolDescriptor>> ListPoolsAsync<T>(CancellationToken cancellationToken) where T : IGraphType
        => await ListPoolsAsync(typeof(T).Name, null, cancellationToken);

    /// <summary>Creates a pool in the store matching the scope.</summary>
    /// <param name="typeName">The type name the pool holds entries for.</param>
    /// <param name="scope">The pool's scope.</param>
    /// <param name="name">The pool's display name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The created pool descriptor. Never null.</returns>
    public async Task<PoolDescriptor> CreatePoolAsync(string typeName, ComponentScope scope, string name, CancellationToken cancellationToken)
    {
        PoolDescriptor descriptor = await StoreOf(scope).CreatePoolAsync(name, typeName, scope, cancellationToken);
        await InvalidateCacheAsync();
        return descriptor;
    }

    /// <summary>Renames a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="newName">The new display name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The pool is in neither store.</exception>
    public async Task RenamePoolAsync(string poolId, string newName, CancellationToken cancellationToken)
    {
        PoolDescriptor descriptor = await RequirePoolAsync(poolId, cancellationToken);
        await StoreOf(descriptor.ComponentScope).RenamePoolAsync(poolId, newName, cancellationToken);
        await InvalidateCacheAsync();
    }

    /// <summary>Deletes a pool and its entries.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The pool is in neither store.</exception>
    public async Task DeletePoolAsync(string poolId, CancellationToken cancellationToken)
    {
        PoolDescriptor descriptor = await RequirePoolAsync(poolId, cancellationToken);
        await StoreOf(descriptor.ComponentScope).DeletePoolAsync(poolId, cancellationToken);
        await InvalidateCacheAsync();
    }

    /// <summary>Adds an entry to a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to add.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The pool is in neither store, or an entry already uses the id.</exception>
    public async Task AddEntryAsync(string poolId, PoolEntry entry, CancellationToken cancellationToken)
    {
        PoolDescriptor descriptor = await RequirePoolAsync(poolId, cancellationToken);
        EnsureValidEntry(descriptor, entry);

        await StoreOf(descriptor.ComponentScope).AddEntryAsync(
            poolId, EndpointPoolTypeDefinition.NormalizeEntry(entry), cancellationToken);
        await InvalidateCacheAsync();
    }

    /// <summary>Updates an entry in a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The pool is in neither store, holds no entry with the id, or the entry carries an undeclared property.</exception>
    public async Task UpdateEntryAsync(string poolId, PoolEntry entry, CancellationToken cancellationToken)
    {
        PoolDescriptor descriptor = await RequirePoolAsync(poolId, cancellationToken);
        EnsureValidEntry(descriptor, entry);

        await StoreOf(descriptor.ComponentScope).UpdateEntryAsync(
            poolId, EndpointPoolTypeDefinition.NormalizeEntry(entry), cancellationToken);
        await InvalidateCacheAsync();
    }

    /// <summary>Replaces an entry in a pool, allowing its id to change.</summary>
    /// <remarks>When the pool holds endpoint entries, the endpoint's stored credential moves with the id.</remarks>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="originalId">The id of the entry being replaced.</param>
    /// <param name="entry">The entry to store in its place.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The pool is in neither store, holds no entry with the original id, or another entry uses the replacement's id.</exception>
    public async Task RenameEntryAsync(string poolId, string originalId, PoolEntry entry, CancellationToken cancellationToken)
    {
        PoolDescriptor descriptor = await RequirePoolAsync(poolId, cancellationToken);
        EnsureValidEntry(descriptor, entry);

        await StoreOf(descriptor.ComponentScope).RenameEntryAsync(
            poolId, originalId, EndpointPoolTypeDefinition.NormalizeEntry(entry), cancellationToken);
        await InvalidateCacheAsync();

        if (descriptor.TypeName == nameof(EndpointRef) && entry.Id != originalId)
            await _secrets.MoveAsync(descriptor.ComponentScope, originalId, entry.Id, cancellationToken);
    }

    /// <summary>Reads a single entry from a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entryId">The entry's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The entry, or null when the pool or entry does not exist.</returns>
    public async Task<PoolEntry?> GetEntryAsync(string poolId, string entryId, CancellationToken cancellationToken)
    {
        PoolDescriptor? descriptor = await FindPoolAsync(poolId, cancellationToken);
        if (descriptor is null)
            return null;

        return await StoreOf(descriptor.ComponentScope).GetEntryAsync(poolId, entryId, cancellationToken);
    }

    /// <summary>Removes an entry from a pool and, for an endpoint, its stored credential.</summary>
    /// <remarks>
    /// The credential is keyed by the entry id, so an entry removed without it leaves a key on disk that nothing
    /// references and nothing will overwrite. The order is entry first, credential second: a credential left
    /// behind leaves an unreachable secret, while a credential removed first would leave an entry that dispatches
    /// unauthenticated if the removal then failed.
    /// </remarks>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entryId">Id of the entry to remove.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The pool is in neither store.</exception>
    public async Task RemoveEntryAsync(string poolId, string entryId, CancellationToken cancellationToken)
    {
        PoolDescriptor descriptor = await RequirePoolAsync(poolId, cancellationToken);
        await StoreOf(descriptor.ComponentScope).RemoveEntryAsync(poolId, entryId, cancellationToken);
        await InvalidateCacheAsync();

        if (descriptor.TypeName == nameof(EndpointRef))
            await _secrets.DeleteAsync(descriptor.ComponentScope, entryId, cancellationToken);
    }

    private async Task<PoolDescriptor> RequirePoolAsync(string poolId, CancellationToken cancellationToken)
    {
        PoolDescriptor? descriptor = await FindPoolAsync(poolId, cancellationToken);

        if (descriptor is null)
            throw new InvalidOperationException($"Pool '{poolId}' was not found in any scope.");

        return descriptor;
    }

    /// <summary>Finds a pool in whichever scope holds it.</summary>
    /// <remarks>
    /// A pool id is unique across scopes, so it is the one thing a caller can hold without knowing where the pool
    /// lives. The hub reads an endpoint entry's scope through this for credential routing.
    /// </remarks>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pool descriptor, or null when neither scope holds the pool.</returns>
    public async Task<PoolDescriptor?> FindPoolAsync(string poolId, CancellationToken cancellationToken)
    {
        IReadOnlyList<PoolDescriptor> localPools = await _localStore.ListAllPoolsAsync(cancellationToken);
        PoolDescriptor? match = localPools.FirstOrDefault(pool => pool.Id == poolId);
        if (match is not null)
            return match;

        IReadOnlyList<PoolDescriptor> serverPools = await _serverStore.ListAllPoolsAsync(cancellationToken);
        return serverPools.FirstOrDefault(pool => pool.Id == poolId);
    }

    /// <summary>Rejects an entry whose id is unusable or that carries a property the type does not declare.</summary>
    /// <remarks>
    /// The id is the entry's reference key and the name of its credential file, so both boundaries check it: here
    /// for the facade's callers, and in the store for anything that reaches it directly. The type's field set is
    /// the entry's whole contract, so a stray property is a defect rather than data the system carries along.
    /// Rejecting at the facade keeps every store free of type knowledge.
    /// </remarks>
    /// <param name="descriptor">The pool receiving the entry.</param>
    /// <param name="entry">The entry being written.</param>
    /// <exception cref="InvalidOperationException">The entry's id is unusable, or the entry carries an undeclared property.</exception>
    private void EnsureValidEntry(PoolDescriptor descriptor, PoolEntry entry)
    {
        if (!PoolReferenceId.IsValidEntryId(entry.Id))
            throw new InvalidOperationException(PoolReferenceId.EntryIdRuleMessage(entry.Id));

        EnsureDeclaredProperties(descriptor, entry);
    }

    /// <summary>Rejects an entry carrying a property the type does not declare.</summary>
    /// <remarks>
    /// The type's field set is the entry's whole contract, so a stray property is a defect rather than data
    /// the system carries along. Rejecting at the facade keeps every store free of type knowledge.
    /// </remarks>
    /// <param name="descriptor">The pool receiving the entry.</param>
    /// <param name="entry">The entry being written.</param>
    /// <exception cref="InvalidOperationException">The entry carries an undeclared property.</exception>
    private void EnsureDeclaredProperties(PoolDescriptor descriptor, PoolEntry entry)
    {
        if (entry.Properties is null)
            return;

        IPoolTypeDefinition? definition = _typeRegistry.ResolvePoolTypeDefinition(descriptor.TypeName);
        string? undeclared = entry.Properties.Keys
            .FirstOrDefault(key => definition?.IsDeclared(key) != true);

        if (undeclared is not null)
            throw new InvalidOperationException(
                $"Type '{descriptor.TypeName}' declares no property '{undeclared}'.");
    }

    private IPoolStore StoreOf(ComponentScope scope) => scope switch
    {
        ComponentScope.Local => _localStore,
        ComponentScope.Server => _serverStore,
        _ => throw new InvalidOperationException($"Unknown pool scope '{scope}'.")
    };

    private static string CacheKey(string typeName, ComponentScope? scope) => $"{typeName}|{scope?.ToString() ?? "all"}";

    private async Task InvalidateCacheAsync()
    {
        await _cacheLock.WaitAsync();
        try
        {
            _entryCache = [];
            _poolCache = [];
        }
        finally
        {
            _cacheLock.Release();
        }
    }
}
