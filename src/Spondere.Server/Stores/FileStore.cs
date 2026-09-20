using System.Text.Json;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

// File-backed JSON implementation of IStore<T> (D-CS-006). One JSON file
// per entity: {root}/{id}.json. Writes are atomic through AtomicWrite
// (D-ES-018). The store assigns entity IDs as GUIDs.
//
// Entity serialization is delegated to a StoreSerializer<T> that knows
// how to serialize/deserialize each entity type and extract its ID.
// The store itself is type-agnostic - it reads, writes, and lists files.
internal sealed class FileStore<T> : IStore<T> where T : class
{
    private readonly string _root;
    private readonly StoreSerializer<T> _serializer;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    internal FileStore(string root, StoreSerializer<T> serializer)
    {
        _root = root;
        _serializer = serializer;
    }

    public async ValueTask<T> CreateAsync(T entity, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            string id = Guid.NewGuid().ToString("N");
            T withId = _serializer.AssignId(entity, id);
            string json = JsonSerializer.Serialize(withId, _serializer.Options);
            string path = GetFilePath(id);

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await AtomicWrite.WriteAllTextAsync(path, json, cancellationToken);

            return withId;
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
        return JsonSerializer.Deserialize<T>(json, _serializer.Options);
    }

    public async ValueTask<T> UpdateAsync(T entity, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            string id = _serializer.GetId(entity);
            string json = JsonSerializer.Serialize(entity, _serializer.Options);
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
        string directory = GetEntityDirectory();

        if (!Directory.Exists(directory))
            return Array.Empty<T>();

        List<T> results = new();

        foreach (string filePath in Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();

            string json = await File.ReadAllTextAsync(filePath, cancellationToken);
            T? entity = JsonSerializer.Deserialize<T>(json, _serializer.Options);

            if (entity is null)
                continue;

            if (filter is null || _serializer.MatchesFilter(entity, filter))
                results.Add(entity);
        }

        return results;
    }

    private string GetEntityDirectory() => _root;

    private string GetFilePath(string id) => Path.Combine(_root, $"{id}.json");
}