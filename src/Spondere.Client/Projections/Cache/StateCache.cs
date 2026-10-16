using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Core.Persistence;

namespace Spondere.Client.Projections;

/// <summary>Loads and saves a projection's state cache file.</summary>
/// <remarks>
/// The file is named for the event stream and the projection, and holds the event stream id, the last sequence
/// number, the definition's config hash, and the state. Writes are atomic, because the state and the sequence
/// number must agree and a half-written cache is worse than none.
/// The cache is generic: the state is stored as JSON and the cache does not interpret its shape. On load, a
/// config hash mismatch means the caller rebuilds from the full stream.
/// </remarks>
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

    /// <summary>Loads a projection's cache.</summary>
    /// <remarks>A missing file is an expected outcome and returns null. A corrupt file is logged and returns null, so the caller rebuilds.</remarks>
    /// <param name="eventStreamId">Id of the event stream.</param>
    /// <param name="projectionName">The projection's name.</param>
    /// <returns>The cached data, or null when the cache is absent or unreadable.</returns>
    /// <exception cref="IOException">The cache file could not be read.</exception>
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

    /// <summary>Saves a projection's cache atomically.</summary>
    /// <param name="eventStreamId">Id of the event stream.</param>
    /// <param name="projectionName">The projection's name.</param>
    /// <param name="data">The cache data to save.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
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
