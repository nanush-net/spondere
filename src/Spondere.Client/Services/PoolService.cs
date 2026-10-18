using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Types;
using Spondere.Client.Stores;
using Spondere.Config;

namespace Spondere.Client.Services;

/// <summary>Facade over the local and server pool stores.</summary>
/// <remarks>
/// Merges entries across both scopes. Pool lifecycle routes to the store matching the scope.
/// Rename and delete find the owning store by searching both registries. An internal cache
/// invalidates on any write.
/// </remarks>
public sealed class PoolService : IPoolEntryProvider
{
    private readonly LocalPoolStore _localStore;
    private readonly ServerPoolStore _serverStore;
    private readonly TypeRegistry _typeRegistry;
    private readonly ILogger<PoolService> _logger;

    private readonly SemaphoreSlim _cacheLock = new(1, 1);
    private Dictionary<string, IReadOnlyList<PoolEntry>> _entryCache = [];
    private Dictionary<string, IReadOnlyList<PoolDescriptor>> _poolCache = [];

    internal PoolService(
        LocalPoolStore localStore,
        ServerPoolStore serverStore,
        TypeRegistry typeRegistry,
        ILogger<PoolService> logger)
    {
        _localStore = localStore;
        _serverStore = serverStore;
        _typeRegistry = typeRegistry;
        _logger = logger;
    }

    /// <summary>Gets all entries from all pools of a type across both scopes.</summary>
    /// <typeparam name="T">The graph type.</typeparam>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The merged entries. Empty when no pool holds entries. Never null.</returns>
    public async Task<IReadOnlyList<PoolEntry>> GetEntriesAsync<T>(CancellationToken cancellationToken) where T : IGraphType
        => await GetEntriesAsync(typeof(T).Name, cancellationToken);

    /// <summary>Gets entries from one specific pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pool's entries. Empty when the pool holds none or the pool does not exist. Never null.</returns>
    public async Task<IReadOnlyList<PoolEntry>> GetPoolEntriesAsync(string poolId, CancellationToken cancellationToken)
    {
        PoolDescriptor? descriptor = await FindPoolAsync(poolId, cancellationToken);
        if (descriptor is null)
            return [];

        IPoolStore store = GetStoreOfType(descriptor.PoolType);
        return await store.GetEntriesAsync(poolId, cancellationToken);
    }

    /// <summary>Gets all entries from all pools of a type across both scopes.</summary>
    /// <param name="typeName">The type name to look up.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The merged entries. Empty when no pool holds entries. Never null.</returns>
    public async Task<IReadOnlyList<PoolEntry>> GetEntriesAsync(string typeName, CancellationToken cancellationToken)
    {
        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            if (_entryCache.TryGetValue(typeName, out IReadOnlyList<PoolEntry>? cached))
                return cached;

            IReadOnlyList<PoolDescriptor> pools = await ListPoolsInternalAsync(typeName, cancellationToken);
            List<PoolEntry> entries = [];
            foreach (PoolDescriptor pool in pools)
            {
                IPoolStore store = GetStoreOfType(pool.PoolType);
                entries.AddRange(await store.GetEntriesAsync(pool.Id, cancellationToken));
            }

            _entryCache[typeName] = entries;
            return entries;
        }
        finally
        {
            _cacheLock.Release();
        }
    }

    /// <summary>Lists all pools of a type across both scopes.</summary>
    /// <param name="typeName">The type name to look up.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pools. Empty when none exist. Never null.</returns>
    public async Task<IReadOnlyList<PoolDescriptor>> ListPoolsAsync(string typeName, CancellationToken cancellationToken)
    {
        await _cacheLock.WaitAsync(cancellationToken);
        try
        {
            return await ListPoolsInternalAsync(typeName, cancellationToken);
        }
        finally
        {
            _cacheLock.Release();
        }
    }

    /// <summary>Lists all pools of a type across both scopes.</summary>
    /// <typeparam name="T">The graph type.</typeparam>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pools. Empty when none exist. Never null.</returns>
    public async Task<IReadOnlyList<PoolDescriptor>> ListPoolsAsync<T>(CancellationToken cancellationToken) where T : IGraphType
        => await ListPoolsAsync(typeof(T).Name, cancellationToken);

    /// <summary>Creates a pool in the store matching the scope.</summary>
    /// <typeparam name="T">The graph type.</typeparam>
    /// <param name="scope">The pool's scope.</param>
    /// <param name="name">The pool's display name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The created pool descriptor. Never null.</returns>
    public async Task<PoolDescriptor> CreatePoolAsync<T>(PoolType scope, string name, CancellationToken cancellationToken) where T : IGraphType
        => await CreatePoolAsync(typeof(T).Name, scope, name, cancellationToken);

    /// <summary>Creates a pool in the store matching the scope.</summary>
    /// <param name="typeName">The type name the pool holds entries for.</param>
    /// <param name="scope">The pool's scope.</param>
    /// <param name="name">The pool's display name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The created pool descriptor. Never null.</returns>
    public async Task<PoolDescriptor> CreatePoolAsync(string typeName, PoolType scope, string name, CancellationToken cancellationToken)
    {
        PoolDescriptor descriptor = await GetStoreOfType(scope).CreatePoolAsync(name, typeName, scope, cancellationToken);
        InvalidateCache();
        return descriptor;
    }

    /// <summary>Renames a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="newName">The new display name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task RenamePoolAsync(string poolId, string newName, CancellationToken cancellationToken)
    {
        PoolDescriptor? descriptor = await FindPoolAsync(poolId, cancellationToken);
        if (descriptor is null)
            throw new InvalidOperationException($"Pool '{poolId}' not found in any store.");

        await GetStoreOfType(descriptor.PoolType).RenamePoolAsync(poolId, newName, cancellationToken);
        InvalidateCache();
    }

    /// <summary>Deletes a pool and its entries.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task DeletePoolAsync(string poolId, CancellationToken cancellationToken)
    {
        PoolDescriptor? descriptor = await FindPoolAsync(poolId, cancellationToken);
        if (descriptor is null)
            throw new InvalidOperationException($"Pool '{poolId}' not found in any store.");

        await GetStoreOfType(descriptor.PoolType).DeletePoolAsync(poolId, cancellationToken);
        InvalidateCache();
    }

    /// <summary>Adds an entry to a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to add.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task AddEntryAsync(string poolId, PoolEntry entry, CancellationToken cancellationToken)
    {
        PoolDescriptor? descriptor = await FindPoolAsync(poolId, cancellationToken);
        if (descriptor is null)
            throw new InvalidOperationException($"Pool '{poolId}' not found in any store.");

        EnsureDeclaredProperties(descriptor, entry);

        await GetStoreOfType(descriptor.PoolType).AddEntryAsync(poolId, entry, cancellationToken);
        InvalidateCache();
    }

    /// <summary>Adds an entry to a pool.</summary>
    /// <typeparam name="T">The graph type.</typeparam>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to add.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public Task AddEntryAsync<T>(string poolId, PoolEntry entry, CancellationToken cancellationToken) where T : IGraphType
        => AddEntryAsync(poolId, entry, cancellationToken);

    /// <summary>Updates an entry in a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task UpdateEntryAsync(string poolId, PoolEntry entry, CancellationToken cancellationToken)
    {
        PoolDescriptor? descriptor = await FindPoolAsync(poolId, cancellationToken);
        if (descriptor is null)
            throw new InvalidOperationException($"Pool '{poolId}' not found in any store.");

        EnsureDeclaredProperties(descriptor, entry);

        await GetStoreOfType(descriptor.PoolType).UpdateEntryAsync(poolId, entry, cancellationToken);
        InvalidateCache();
    }

    /// <summary>Updates an entry in a pool.</summary>
    /// <typeparam name="T">The graph type.</typeparam>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public Task UpdateEntryAsync<T>(string poolId, PoolEntry entry, CancellationToken cancellationToken) where T : IGraphType
        => UpdateEntryAsync(poolId, entry, cancellationToken);

    /// <summary>Replaces an entry in a pool, allowing its id to change.</summary>
    /// <remarks>The owning store performs the replacement as one write, so the new entry is in place before the old one is gone.</remarks>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="originalId">The id of the entry being replaced.</param>
    /// <param name="entry">The entry to store in its place.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task RenameEntryAsync(string poolId, string originalId, PoolEntry entry, CancellationToken cancellationToken)
    {
        PoolDescriptor? descriptor = await FindPoolAsync(poolId, cancellationToken);
        if (descriptor is null)
            throw new InvalidOperationException($"Pool '{poolId}' not found in any store.");

        EnsureDeclaredProperties(descriptor, entry);

        await GetStoreOfType(descriptor.PoolType).RenameEntryAsync(poolId, originalId, entry, cancellationToken);
        InvalidateCache();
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

        return await GetStoreOfType(descriptor.PoolType).GetEntryAsync(poolId, entryId, cancellationToken);
    }

    /// <summary>Removes an entry from a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entryId">Id of the entry to remove.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task RemoveEntryAsync(string poolId, string entryId, CancellationToken cancellationToken)
    {
        PoolDescriptor? descriptor = await FindPoolAsync(poolId, cancellationToken);
        if (descriptor is null)
            throw new InvalidOperationException($"Pool '{poolId}' not found in any store.");

        await GetStoreOfType(descriptor.PoolType).RemoveEntryAsync(poolId, entryId, cancellationToken);
        InvalidateCache();
    }

    /// <summary>Removes an entry from a pool.</summary>
    /// <typeparam name="T">The graph type.</typeparam>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entryId">Id of the entry to remove.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public Task RemoveEntryAsync<T>(string poolId, string entryId, CancellationToken cancellationToken) where T : IGraphType
        => RemoveEntryAsync(poolId, entryId, cancellationToken);

    private async Task<IReadOnlyList<PoolDescriptor>> ListPoolsInternalAsync(string typeName, CancellationToken cancellationToken)
    {
        if (_poolCache.TryGetValue(typeName, out IReadOnlyList<PoolDescriptor>? cached))
            return cached;

        Task<IReadOnlyList<PoolDescriptor>> localTask = _localStore.ListPoolsAsync(typeName, cancellationToken);
        Task<IReadOnlyList<PoolDescriptor>> serverTask = _serverStore.ListPoolsAsync(typeName, cancellationToken);
        await Task.WhenAll(localTask, serverTask);

        List<PoolDescriptor> merged = [.. await localTask, .. await serverTask];
        _poolCache[typeName] = merged;
        return merged;
    }

    private async Task<PoolDescriptor?> FindPoolAsync(string poolId, CancellationToken cancellationToken)
    {
        IReadOnlyList<PoolDescriptor> localPools = await _localStore.ListAllPoolsAsync(cancellationToken);
        PoolDescriptor? match = localPools.FirstOrDefault(p => p.Id == poolId);
        if (match is not null)
            return match;

        IReadOnlyList<PoolDescriptor> serverPools = await _serverStore.ListAllPoolsAsync(cancellationToken);
        return serverPools.FirstOrDefault(p => p.Id == poolId);
    }

    /// <summary>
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

    /// <summary>Selects the store holding a pool's entries.</summary>
    /// <param name="poolType">The pool's scope.</param>
    /// <returns>The store for that scope. Never null.</returns>
    /// <exception cref="InvalidOperationException">The scope is not a known pool type.</exception>
    private IPoolStore GetStoreOfType(PoolType poolType) => poolType switch
    {
        PoolType.Local => _localStore,
        PoolType.Server => _serverStore,
        _ => throw new InvalidOperationException($"Unknown pool type '{poolType}'.")
    };

    private void InvalidateCache()
    {
        _cacheLock.Wait();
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
