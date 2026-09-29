using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Core.Persistence;

namespace Spondere.Client.Projections;

// Projection state cache (D-ES-018). Loads and saves the cache file:
// {eventStreamId}.{projection_name}.cache.json. Atomic writes via AtomicWrite.
// Cache file contains: event_stream_id, last_seq, projection_config_hash, state.
// On load: if config hash mismatch, caller does full rebuild (ReadAll).
//
// Generic: works for any projection. State is serialized as JSON; the cache
// does not interpret the state shape.
internal sealed class StateCache
{
    private readonly string _cacheDirectory;
    private readonly ILogger<StateCache> _logger;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    internal StateCache(string cacheDirectory, ILogger<StateCache> logger)
    {
        _cacheDirectory = cacheDirectory;
        _logger = logger;
    }

    // Load cache for an event stream + projection. Returns null if file missing
    // (expected) or corrupt (logged as warning, caller performs full rebuild).
    internal CacheData? Load(string eventStreamId, string projectionName)
    {
        string path = CacheFilePath(eventStreamId, projectionName);

        if (!File.Exists(path))
            return null;

        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (IOException)
        {
            // IO errors are unexpected - let them propagate.
            throw;
        }

        try
        {
            return JsonSerializer.Deserialize<CacheData>(json, JsonOptions);
        }
        catch (JsonException)
        {
            _logger.LogWarning(
                "Projection cache file corrupt, full rebuild will be performed: {Path}",
                path);
            return null;
        }
    }

    // Save cache atomically (temp file + rename). state and last_seq must be
    // consistent - a half-written cache is worse than no cache. (D-ES-018)
    internal async Task SaveAsync(string eventStreamId, string projectionName, CacheData data, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_cacheDirectory);

        string path = CacheFilePath(eventStreamId, projectionName);
        string json = JsonSerializer.Serialize(data, JsonOptions);

        await AtomicWrite.WriteAllTextAsync(path, json, cancellationToken);
    }

    private string CacheFilePath(string eventStreamId, string projectionName)
    {
        return Path.Combine(_cacheDirectory, $"{eventStreamId}.{projectionName}.cache.json");
    }
}