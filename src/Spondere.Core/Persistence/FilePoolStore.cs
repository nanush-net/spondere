using System.Text.Json;
using Spondere.Abstractions;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;

namespace Spondere.Core.Persistence;

/// <summary>A file-backed pool store for one scope.</summary>
/// <remarks>
/// One directory holds a registry file (<c>pools.json</c>) and one entry file per pool
/// (<c>&lt;poolId&gt;.json</c>). Every write is atomic, so a reader never observes a partial registry or a
/// partial entry list. The store manages its own directory; the pool facade composes the scopes.
/// The same implementation serves every scope: the scope is the directory, and the pool descriptors it
/// creates carry the scope they were created for.
/// </remarks>
public sealed class FilePoolStore : IPoolStore
{
    private readonly string _poolsDirectory;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    /// <summary>Creates a store over a directory.</summary>
    /// <param name="poolsDirectory">Directory holding the registry and entry files. Created on first write.</param>
    public FilePoolStore(string poolsDirectory)
    {
        _poolsDirectory = poolsDirectory;
    }

    /// <summary>Creates a pool.</summary>
    /// <param name="name">The pool's display name.</param>
    /// <param name="typeName">The type name the pool holds entries for.</param>
    /// <param name="componentScope">The pool's scope.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The created pool descriptor. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public async Task<PoolDescriptor> CreatePoolAsync(string name, string typeName, ComponentScope componentScope, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            List<PoolDescriptor> registry = await ReadRegistryAsync(cancellationToken);

            PoolDescriptor descriptor = new()
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                TypeName = typeName,
                ComponentScope = componentScope
            };

            registry.Add(descriptor);
            await WriteRegistryAsync(registry, cancellationToken);

            return descriptor;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Renames a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="newName">The new display name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The store holds no pool with the id.</exception>
    public async Task RenamePoolAsync(string poolId, string newName, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            List<PoolDescriptor> registry = await ReadRegistryAsync(cancellationToken);
            int index = registry.FindIndex(pool => pool.Id == poolId);

            if (index < 0)
                throw new InvalidOperationException($"Pool '{poolId}' was not found.");

            registry[index] = registry[index] with { Name = newName };
            await WriteRegistryAsync(registry, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Deletes a pool and its entries.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task DeletePoolAsync(string poolId, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            List<PoolDescriptor> registry = await ReadRegistryAsync(cancellationToken);
            registry.RemoveAll(pool => pool.Id == poolId);
            await WriteRegistryAsync(registry, cancellationToken);

            string entryPath = EntryFilePath(poolId);
            if (File.Exists(entryPath))
                File.Delete(entryPath);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Lists the pools for a type.</summary>
    /// <param name="typeName">The type name to filter by.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pools of the type. Empty when none exist. Never null.</returns>
    public async Task<IReadOnlyList<PoolDescriptor>> ListPoolsAsync(string typeName, CancellationToken cancellationToken)
    {
        List<PoolDescriptor> registry = await ReadRegistryAsync(cancellationToken);
        return registry.Where(pool => pool.TypeName == typeName).ToList();
    }

    /// <summary>Lists every pool in the store.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>All pools. Empty when none exist. Never null.</returns>
    public async Task<IReadOnlyList<PoolDescriptor>> ListAllPoolsAsync(CancellationToken cancellationToken)
        => await ReadRegistryAsync(cancellationToken);

    /// <summary>Reads a pool's entries.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pool's entries. Empty when the pool file does not exist. Never null.</returns>
    public async Task<IReadOnlyList<PoolEntry>> GetEntriesAsync(string poolId, CancellationToken cancellationToken)
    {
        string path = EntryFilePath(poolId);
        if (!File.Exists(path))
            return [];

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<PoolEntry>>(json, SpondereJson.Options) ?? [];
    }

    /// <summary>Adds an entry to a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to add.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The pool already holds an entry with the id.</exception>
    public async Task AddEntryAsync(string poolId, PoolEntry entry, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            List<PoolEntry> entries = [.. await GetEntriesAsync(poolId, cancellationToken)];

            if (entries.Any(existing => existing.Id == entry.Id))
                throw new InvalidOperationException($"Pool '{poolId}' already holds an entry with id '{entry.Id}'.");

            entries.Add(entry);
            await WriteEntriesAsync(poolId, entries, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Updates an entry in a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The pool holds no entry with the id.</exception>
    public async Task UpdateEntryAsync(string poolId, PoolEntry entry, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            List<PoolEntry> entries = [.. await GetEntriesAsync(poolId, cancellationToken)];
            int index = entries.FindIndex(existing => existing.Id == entry.Id);

            if (index < 0)
                throw new InvalidOperationException($"Pool '{poolId}' holds no entry with id '{entry.Id}'.");

            entries[index] = entry;
            await WriteEntriesAsync(poolId, entries, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Replaces an entry in a pool, allowing its id to change.</summary>
    /// <remarks>
    /// The replacement is one write of the whole entry file, so the new content is in place before the old one
    /// is gone: a failure leaves the previous entry intact.
    /// </remarks>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="originalId">The id of the entry being replaced.</param>
    /// <param name="entry">The entry to store in its place.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">The pool holds no entry with <paramref name="originalId"/>, or another entry already uses the replacement's id.</exception>
    public async Task RenameEntryAsync(string poolId, string originalId, PoolEntry entry, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            List<PoolEntry> entries = [.. await GetEntriesAsync(poolId, cancellationToken)];
            int index = entries.FindIndex(existing => existing.Id == originalId);

            if (index < 0)
                throw new InvalidOperationException($"Pool '{poolId}' holds no entry with id '{originalId}'.");

            if (entries.Any(existing => existing.Id == entry.Id && existing.Id != originalId))
                throw new InvalidOperationException($"Pool '{poolId}' already holds an entry with id '{entry.Id}'.");

            entries[index] = entry;
            await WriteEntriesAsync(poolId, entries, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Reads a single entry from a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entryId">The entry's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The entry, or null when the pool or entry does not exist.</returns>
    public async Task<PoolEntry?> GetEntryAsync(string poolId, string entryId, CancellationToken cancellationToken)
    {
        IReadOnlyList<PoolEntry> entries = await GetEntriesAsync(poolId, cancellationToken);
        return entries.FirstOrDefault(entry => entry.Id == entryId);
    }

    /// <summary>Removes an entry from a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entryId">Id of the entry to remove.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task RemoveEntryAsync(string poolId, string entryId, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            List<PoolEntry> entries = [.. (await GetEntriesAsync(poolId, cancellationToken))
                .Where(entry => entry.Id != entryId)];

            await WriteEntriesAsync(poolId, entries, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private async Task<List<PoolDescriptor>> ReadRegistryAsync(CancellationToken cancellationToken)
    {
        string path = RegistryFilePath();
        if (!File.Exists(path))
            return [];

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<PoolDescriptor>>(json, SpondereJson.Options) ?? [];
    }

    private async Task WriteRegistryAsync(IReadOnlyList<PoolDescriptor> registry, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_poolsDirectory);
        string json = JsonSerializer.Serialize(registry, SpondereJson.Options);
        await AtomicWrite.WriteAllTextAsync(RegistryFilePath(), json, cancellationToken);
    }

    private async Task WriteEntriesAsync(string poolId, IReadOnlyList<PoolEntry> entries, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_poolsDirectory);
        string json = JsonSerializer.Serialize(entries, SpondereJson.Options);
        await AtomicWrite.WriteAllTextAsync(EntryFilePath(poolId), json, cancellationToken);
    }

    private string RegistryFilePath() => Path.Combine(_poolsDirectory, "pools.json");

    private string EntryFilePath(string poolId) => Path.Combine(_poolsDirectory, $"{poolId}.json");
}
