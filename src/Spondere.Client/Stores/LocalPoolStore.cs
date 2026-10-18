using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Types;
using Spondere.Core.Persistence;

namespace Spondere.Client.Stores;


/// <summary>File-backed pool store for the local scope.</summary>
/// <remarks>
/// One directory holds a registry file (<c>pools.json</c>) and one entry file per pool
/// (<c>&lt;poolId&gt;.json</c>). All writes are atomic. The store manages its own directory
/// and registry; the facade merges across stores.
/// </remarks>
internal sealed class LocalPoolStore : IPoolStore
{
    private readonly string _poolsDir;
    private readonly ILogger<LocalPoolStore> _logger;

    internal LocalPoolStore(string poolsDir, ILogger<LocalPoolStore> logger)
    {
        _poolsDir = poolsDir;
        _logger = logger;
    }

    public async Task<PoolDescriptor> CreatePoolAsync(string name, string typeName, PoolType poolType, CancellationToken cancellationToken)
    {
        List<PoolDescriptor> registry = await ReadRegistryAsync(cancellationToken);

        string id = Guid.NewGuid().ToString("N");
        PoolDescriptor descriptor = new()
        {
            Id = id,
            Name = name,
            TypeName = typeName,
            PoolType = poolType
        };

        registry.Add(descriptor);
        await WriteRegistryAsync(registry, cancellationToken);

        _logger.LogInformation("Created pool {PoolId} ({PoolName}) for type {TypeName}", id, name, typeName);
        return descriptor;
    }

    public async Task RenamePoolAsync(string poolId, string newName, CancellationToken cancellationToken)
    {
        List<PoolDescriptor> registry = await ReadRegistryAsync(cancellationToken);
        int index = registry.FindIndex(p => p.Id == poolId);
        if (index < 0)
            throw new InvalidOperationException($"Pool '{poolId}' not found in local registry.");

        registry[index] = registry[index] with { Name = newName };
        await WriteRegistryAsync(registry, cancellationToken);

        _logger.LogInformation("Renamed pool {PoolId} to {PoolName}", poolId, newName);
    }

    public async Task DeletePoolAsync(string poolId, CancellationToken cancellationToken)
    {
        List<PoolDescriptor> registry = await ReadRegistryAsync(cancellationToken);
        registry.RemoveAll(p => p.Id == poolId);
        await WriteRegistryAsync(registry, cancellationToken);

        string entryPath = EntryFilePath(poolId);
        if (File.Exists(entryPath))
            File.Delete(entryPath);

        _logger.LogInformation("Deleted pool {PoolId}", poolId);
    }

    public async Task<IReadOnlyList<PoolDescriptor>> ListPoolsAsync(string typeName, CancellationToken cancellationToken)
    {
        List<PoolDescriptor> registry = await ReadRegistryAsync(cancellationToken);
        return registry.Where(p => p.TypeName == typeName).ToList();
    }

    public async Task<IReadOnlyList<PoolDescriptor>> ListAllPoolsAsync(CancellationToken cancellationToken)
        => await ReadRegistryAsync(cancellationToken);

    public async Task<IReadOnlyList<PoolEntry>> GetEntriesAsync(string poolId, CancellationToken cancellationToken)
    {
        string path = EntryFilePath(poolId);
        if (!File.Exists(path))
            return Array.Empty<PoolEntry>();

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<PoolEntry>>(json, SpondereJson.Options) ?? [];
    }

    public async Task AddEntryAsync(string poolId, PoolEntry entry, CancellationToken cancellationToken)
    {
        List<PoolEntry> entries = (await GetEntriesAsync(poolId, cancellationToken)).ToList();
        if (entries.Any(e => e.Id == entry.Id))
            throw new InvalidOperationException($"Pool '{poolId}' already contains an entry with id '{entry.Id}'.");

        entries.Add(entry);
        await WriteEntriesAsync(poolId, entries, cancellationToken);

        _logger.LogInformation("Added entry {PoolEntryId} to pool {PoolId}", entry.Id, poolId);
    }

    public async Task UpdateEntryAsync(string poolId, PoolEntry entry, CancellationToken cancellationToken)
    {
        List<PoolEntry> entries = (await GetEntriesAsync(poolId, cancellationToken)).ToList();
        int index = entries.FindIndex(e => e.Id == entry.Id);
        if (index < 0)
            throw new InvalidOperationException($"Pool '{poolId}' has no entry with id '{entry.Id}'.");

        entries[index] = entry;
        await WriteEntriesAsync(poolId, entries, cancellationToken);

        _logger.LogInformation("Updated entry {PoolEntryId} in pool {PoolId}", entry.Id, poolId);
    }

    public async Task RenameEntryAsync(string poolId, string originalId, PoolEntry entry, CancellationToken cancellationToken)
    {
        List<PoolEntry> entries = (await GetEntriesAsync(poolId, cancellationToken)).ToList();
        int index = entries.FindIndex(e => e.Id == originalId);
        if (index < 0)
            throw new InvalidOperationException($"Pool '{poolId}' has no entry with id '{originalId}'.");

        if (entries.Any(e => e.Id == entry.Id && e.Id != originalId))
            throw new InvalidOperationException($"Pool '{poolId}' already contains an entry with id '{entry.Id}'.");

        entries[index] = entry;
        await WriteEntriesAsync(poolId, entries, cancellationToken);

        _logger.LogInformation("Renamed entry {OriginalId} to {PoolEntryId} in pool {PoolId}", originalId, entry.Id, poolId);
    }

    public async Task<PoolEntry?> GetEntryAsync(string poolId, string entryId, CancellationToken cancellationToken)
    {
        IReadOnlyList<PoolEntry> entries = await GetEntriesAsync(poolId, cancellationToken);
        return entries.FirstOrDefault(e => e.Id == entryId);
    }

    public async Task RemoveEntryAsync(string poolId, string entryId, CancellationToken cancellationToken)
    {
        List<PoolEntry> entries = (await GetEntriesAsync(poolId, cancellationToken))
            .Where(e => e.Id != entryId)
            .ToList();
        await WriteEntriesAsync(poolId, entries, cancellationToken);

        _logger.LogInformation("Removed entry {PoolEntryId} from pool {PoolId}", entryId, poolId);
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
        Directory.CreateDirectory(_poolsDir);
        string json = JsonSerializer.Serialize(registry, SpondereJson.Options);
        await AtomicWrite.WriteAllTextAsync(RegistryFilePath(), json, cancellationToken);
    }

    private async Task WriteEntriesAsync(string poolId, IReadOnlyList<PoolEntry> entries, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_poolsDir);
        string json = JsonSerializer.Serialize(entries, SpondereJson.Options);
        await AtomicWrite.WriteAllTextAsync(EntryFilePath(poolId), json, cancellationToken);
    }

    private string RegistryFilePath() => Path.Combine(_poolsDir, "pools.json");
    private string EntryFilePath(string poolId) => Path.Combine(_poolsDir, $"{poolId}.json");
}
