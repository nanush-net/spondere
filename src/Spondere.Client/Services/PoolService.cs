using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Types;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services;

/// <summary>Owns the local pool's entries.</summary>
/// <remarks>
/// The local pool belongs to the user and lives on the device, so it needs no governance and no server round
/// trip. One JSON file per pool, written atomically. The admin panel writes entries here, and both the config
/// form's dropdown and the run's pool context read from it.
/// </remarks>
public sealed class PoolService
{
    private readonly string _poolsDir;
    private readonly ILogger<PoolService> _logger;

    internal PoolService(string poolsDir, ILogger<PoolService> logger)
    {
        _poolsDir = poolsDir;
        _logger = logger;
    }

    /// <summary>Reads a pool's entries.</summary>
    /// <param name="poolName">Name of the pool.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pool's entries. Empty when the pool file does not exist. Never null.</returns>
    public async Task<IReadOnlyList<PoolEntry>> GetPoolEntriesAsync(string poolName, CancellationToken cancellationToken)
    {
        string path = PoolFilePath(poolName);

        if (!File.Exists(path))
            return Array.Empty<PoolEntry>();

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<PoolEntry>>(json, SpondereJson.Options) ?? [];
    }

    /// <summary>Adds an entry to a pool.</summary>
    /// <remarks>Reads the pool, appends the entry, and writes it back atomically.</remarks>
    /// <param name="poolName">Name of the pool.</param>
    /// <param name="entry">The entry to add.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The pool's entries after the addition. Never null.</returns>
    /// <exception cref="InvalidOperationException">The pool already holds an entry with the id, which is a wiring defect rather than user input.</exception>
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

    /// <summary>Updates a pool entry.</summary>
    /// <remarks>Matches the entry by its current id, because an edit can rename it. An entry that is missing, or a new id that collides with a different entry, is a wiring defect.</remarks>
    /// <param name="poolName">Name of the pool.</param>
    /// <param name="originalId">The entry's current id.</param>
    /// <param name="entry">The entry to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The pool's entries after the update. Never null.</returns>
    /// <exception cref="InvalidOperationException">No entry holds the current id, or the new id belongs to a different entry.</exception>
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

    /// <summary>Removes an entry from a pool.</summary>
    /// <remarks>Reads the pool, drops the entry, and writes it back atomically. An absent id does nothing, which is an expected outcome of a concurrent removal.</remarks>
    /// <param name="poolName">Name of the pool.</param>
    /// <param name="entryId">Id of the entry to remove.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The pool's entries after the removal. Never null.</returns>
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
