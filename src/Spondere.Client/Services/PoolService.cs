using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Types;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services;

// Local pool entry store (D-CS-040). The local pool is user-owned and
// per-device: no governance, no server round-trip. One JSON file per pool
// under {poolsDir}/{poolName}.json, written atomically through AtomicWrite
// (D-ES-018). The admin panel writes entries here; the config form dropdown
// and the run-time PoolContext both read from it.
public sealed class PoolService
{
    private readonly string _poolsDir;
    private readonly ILogger<PoolService> _logger;

    internal PoolService(string poolsDir, ILogger<PoolService> logger)
    {
        _poolsDir = poolsDir;
        _logger = logger;
    }

    // Read all entries for a pool. Empty list when the pool file does not exist.
    public async Task<IReadOnlyList<PoolEntry>> GetPoolEntriesAsync(string poolName, CancellationToken cancellationToken)
    {
        string path = PoolFilePath(poolName);

        if (!File.Exists(path))
            return Array.Empty<PoolEntry>();

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<PoolEntry>>(json, SpondereJson.Options) ?? [];
    }

    // Add an entry. Read current, append, atomic write. Throws on duplicate ID -
    // the admin panel never issues one, so it is a wiring defect, not user input.
    public async Task<IReadOnlyList<PoolEntry>> AddPoolEntryAsync(string poolName, PoolEntry entry, CancellationToken cancellationToken)
    {
        List<PoolEntry> entries = (await GetPoolEntriesAsync(poolName, cancellationToken)).ToList();

        if (entries.Any(e => e.Id == entry.Id))
            throw new InvalidOperationException($"Pool '{poolName}' already contains an entry with id '{entry.Id}'.");

        entries.Add(entry);
        await WritePoolAsync(poolName, entries, cancellationToken);

        _logger.LogInformation("Added pool entry {EntryId} to {PoolName}", entry.Id, poolName);
        return entries;
    }

    // Update an entry in place, matched by originalId (the entry's Id may change -
    // an edit can rename the Spondere id). Throws when the entry is missing
    // (wiring defect) or the new Id collides with a different entry.
    public async Task<IReadOnlyList<PoolEntry>> UpdatePoolEntryAsync(
        string poolName,
        string originalId,
        PoolEntry entry,
        CancellationToken cancellationToken)
    {
        List<PoolEntry> entries = (await GetPoolEntriesAsync(poolName, cancellationToken)).ToList();

        int index = entries.FindIndex(e => e.Id == originalId);
        if (index < 0)
            throw new InvalidOperationException($"Pool '{poolName}' has no entry with id '{originalId}'.");

        if (entry.Id != originalId && entries.Any(e => e.Id == entry.Id))
            throw new InvalidOperationException($"Pool '{poolName}' already contains an entry with id '{entry.Id}'.");

        entries[index] = entry;
        await WritePoolAsync(poolName, entries, cancellationToken);

        _logger.LogInformation("Updated pool entry {EntryId} in {PoolName}", entry.Id, poolName);
        return entries;
    }

    // Remove an entry by Id. Read current, filter, atomic write. Absent id is a
    // no-op (expected - a concurrent remove from another surface).
    public async Task<IReadOnlyList<PoolEntry>> RemovePoolEntryAsync(string poolName, string entryId, CancellationToken cancellationToken)
    {
        List<PoolEntry> entries = (await GetPoolEntriesAsync(poolName, cancellationToken))
            .Where(e => e.Id != entryId)
            .ToList();

        await WritePoolAsync(poolName, entries, cancellationToken);

        _logger.LogInformation("Removed pool entry {EntryId} from {PoolName}", entryId, poolName);
        return entries;
    }

    private async Task WritePoolAsync(string poolName, IReadOnlyList<PoolEntry> entries, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_poolsDir);
        string json = JsonSerializer.Serialize(entries, SpondereJson.Options);
        await AtomicWrite.WriteAllTextAsync(PoolFilePath(poolName), json, cancellationToken);
    }

    private string PoolFilePath(string poolName) => Path.Combine(_poolsDir, $"{poolName}.json");
}
