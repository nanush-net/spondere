using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>A file-backed JSON store for one entity type.</summary>
/// <remarks>
/// One JSON file per entity. Writes go through the atomic write helper. The caller assigns the entity's id;
/// the store persists what it is given and rejects an empty id or an id that already exists.
/// Everything entity-specific, such as reading the id and matching a filter, is delegated to the entity's type
/// info, which keeps the store type-agnostic. Serialization uses the shared system-wide options.
/// </remarks>
/// <typeparam name="T">The entity type the store holds.</typeparam>
internal sealed class FileEntityStore<T> : IEntityStore<T> where T : class
{
    private readonly string _root;
    private readonly string _archiveRoot;
    private readonly EntityTypeInfo<T> _typeInfo;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly ILogger<FileEntityStore<T>> _logger;

    internal FileEntityStore(string root, string archiveRoot, EntityTypeInfo<T> typeInfo, ILogger<FileEntityStore<T>> logger)
    {
        _root = root;
        _archiveRoot = archiveRoot;
        _typeInfo = typeInfo;
        _logger = logger;
    }

    /// <summary>Creates an entity.</summary>
    /// <param name="entity">The entity to create.</param>
    /// <param name="cancellationToken">Cancels the creation call.</param>
    /// <returns>The persisted entity. Never null.</returns>
    /// <exception cref="InvalidOperationException">The entity's id is empty, or an entity with that id already exists.</exception>
    public async ValueTask<T> CreateAsync(T entity, CancellationToken cancellationToken)
    {
        string id = _typeInfo.GetId(entity);

        if (string.IsNullOrEmpty(id))
            throw new InvalidOperationException("Entity ID must be set before create. The caller is responsible for ID assignment.");

        string path = GetFilePath(id);

        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(path))
                throw new InvalidOperationException($"Entity '{id}' already exists.");

            string json = JsonSerializer.Serialize(entity, SpondereJson.Options);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await AtomicWrite.WriteAllTextAsync(path, json, cancellationToken);

            return entity;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Reads an entity by id.</summary>
    /// <param name="id">The entity's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The entity, or null when no entity holds the id.</returns>
    public async ValueTask<T?> ReadAsync(string id, CancellationToken cancellationToken)
    {
        string path = GetFilePath(id);

        if (!File.Exists(path))
            return null;

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<T>(json, SpondereJson.Options);
    }

    /// <summary>Updates an existing entity.</summary>
    /// <param name="entity">The entity to persist.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>The persisted entity. Never null.</returns>
    /// <exception cref="InvalidOperationException">No entity holds the id.</exception>
    public async ValueTask<T> UpdateAsync(T entity, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            string id = _typeInfo.GetId(entity);
            string json = JsonSerializer.Serialize(entity, SpondereJson.Options);
            string path = GetFilePath(id);

            if (!File.Exists(path))
                throw new InvalidOperationException($"Entity '{id}' not found for update.");

            await AtomicWrite.WriteAllTextAsync(path, json, cancellationToken);

            return entity;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Archives an entity by id, moving its file to the archive mirror.</summary>
    /// <remarks>
    /// The store archives its one file and the per-instance policy files that belong to it, and nothing else:
    /// cascades and content belong to the archive service. A delete that removes a file would be a defect, so
    /// this moves rather than deletes. The policy files move first; when the entity move then fails, they are
    /// moved back so the live folder stays consistent.
    /// </remarks>
    /// <param name="id">The entity's id.</param>
    /// <param name="cancellationToken">Cancels the move.</param>
    /// <returns>True when an entity was archived; false when no entity held the id.</returns>
    public async ValueTask<bool> DeleteAsync(string id, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            string path = GetFilePath(id);

            if (!File.Exists(path))
                return false;

            IReadOnlyList<string> movedPolicies = await InstancePolicyFiles.MoveExistingAsync(_root, _archiveRoot, id, cancellationToken);

            try
            {
                await FileMover.MoveAsync(path, ArchiveFilePath(id), cancellationToken);
            }
            catch
            {
                foreach (string suffix in movedPolicies)
                {
                    try
                    {
                        await InstancePolicyFiles.MoveOneAsync(_archiveRoot, _root, id, suffix, CancellationToken.None);
                    }
                    catch (Exception moveBack) when (moveBack is IOException or UnauthorizedAccessException)
                    {
                        _logger.LogError(moveBack, "Could not move the policy file {Suffix} for {Id} back after the archive of the entity failed", suffix, id);
                    }
                }

                throw;
            }

            return true;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Lists the entities that match a filter.</summary>
    /// <remarks>
    /// Reads the JSON files in the entity directory and matches each against the filter. Files ending in
    /// <c>-tool-policy.json</c> and <c>-dispatch-policy.json</c> are skipped: they belong to the policy stores, not the entity store.
    /// A file that fails to deserialize is logged as a warning and skipped rather than failing the list.
    /// </remarks>
    /// <param name="filter">Filter to apply, or null to list every entity.</param>
    /// <param name="cancellationToken">Cancels the list.</param>
    /// <returns>The matching entities. Empty when the directory holds none or none match. Never null.</returns>
    public async ValueTask<IReadOnlyList<T>> ListAsync(EntityStoreFilter? filter, CancellationToken cancellationToken)
    {
        string directory = _root;

        if (!Directory.Exists(directory))
            return Array.Empty<T>();

        List<T> results = new();

        foreach (string filePath in Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly))
        {
            if (filePath.EndsWith("-tool-policy.json", StringComparison.OrdinalIgnoreCase)
                || filePath.EndsWith("-dispatch-policy.json", StringComparison.OrdinalIgnoreCase))
                continue;

            cancellationToken.ThrowIfCancellationRequested();

            string json = await File.ReadAllTextAsync(filePath, cancellationToken);

            T? entity;
            try
            {
                entity = JsonSerializer.Deserialize<T>(json, SpondereJson.Options);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Skipping file {FilePath}: content does not deserialize as {EntityType}.", filePath, typeof(T).Name);
                continue;
            }

            if (entity is null)
                continue;

            if (filter is null || _typeInfo.MatchesFilter(entity, filter))
                results.Add(entity);
        }

        return results;
    }

    private string GetFilePath(string id) => Path.Combine(_root, $"{id}.json");

    private string ArchiveFilePath(string id) => Path.Combine(_archiveRoot, $"{id}.json");
}
