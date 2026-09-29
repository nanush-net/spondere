using System.Text.Json;
using Spondere.Core;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

// File-backed JSON implementation of IEntityStore<T> (D-CS-006). One JSON file
// per entity: {root}/{id}.json. Writes are atomic through AtomicWrite
// (D-ES-018). The caller assigns entity IDs; the store persists what it's
// given and rejects empty or pre-existing IDs.
//
// Entity-specific logic (id extraction, filtering) is delegated to an
// EntityTypeInfo<T>. The store itself is type-agnostic - it reads, writes,
// and lists files. Serialization options are shared system-wide
// (SpondereJson.Options), not per-type.
internal sealed class FileEntityStore<T> : IEntityStore<T> where T : class
{
    private readonly string _root;
    private readonly EntityTypeInfo<T> _typeInfo;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    internal FileEntityStore(string root, EntityTypeInfo<T> typeInfo)
    {
        _root = root;
        _typeInfo = typeInfo;
    }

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

    public async ValueTask<T?> ReadAsync(string id, CancellationToken cancellationToken)
    {
        string path = GetFilePath(id);

        if (!File.Exists(path))
            return null;

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<T>(json, SpondereJson.Options);
    }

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

    public async ValueTask<bool> DeleteAsync(string id, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            string path = GetFilePath(id);

            if (!File.Exists(path))
                return false;

            await Task.Run(() => File.Delete(path), cancellationToken);
            return true;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async ValueTask<IReadOnlyList<T>> ListAsync(StoreFilter? filter, CancellationToken cancellationToken)
    {
        string directory = _root;

        if (!Directory.Exists(directory))
            return Array.Empty<T>();

        List<T> results = new();

        foreach (string filePath in Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();

            string json = await File.ReadAllTextAsync(filePath, cancellationToken);
            T? entity = JsonSerializer.Deserialize<T>(json, SpondereJson.Options);

            if (entity is null)
                continue;

            if (filter is null || _typeInfo.MatchesFilter(entity, filter))
                results.Add(entity);
        }

        return results;
    }

    private string GetFilePath(string id) => Path.Combine(_root, $"{id}.json");
}
