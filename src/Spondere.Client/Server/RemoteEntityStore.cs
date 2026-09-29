using System.Text.Json;
using Spondere.Core;
using Spondere.Core.Persistence;

namespace Spondere.Client.Server;

// IStore<T> backed by the Spondere server over HTTP. Calls ServerTransport
// and deserializes entities from the response. The composition root wires
// this for each entity type with a route prefix and an ID extractor;
// all other client code consumes IStore<T>. Serialization uses the shared
// system settings (SpondereJson.Options).
internal sealed class RemoteEntityStore<T> : IEntityStore<T> where T : class
{
    private readonly ServerTransport _transport;
    private readonly string _routePrefix;
    private readonly Func<T, string> _getId;

    internal RemoteEntityStore(ServerTransport transport, string routePrefix, Func<T, string> getId)
    {
        _transport = transport;
        _routePrefix = routePrefix;
        _getId = getId;
    }

    public async ValueTask<T> CreateAsync(T entity, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(entity, SpondereJson.Options);
        string response = await _transport.PostAsync($"/{_routePrefix}", body, cancellationToken);
        return JsonSerializer.Deserialize<T>(response, SpondereJson.Options)!;
    }

    public async ValueTask<T?> ReadAsync(string id, CancellationToken cancellationToken)
    {
        string? response = await _transport.TryGetAsync($"/{_routePrefix}/{id}", cancellationToken);

        if (response is null)
            return null;

        return JsonSerializer.Deserialize<T>(response, SpondereJson.Options);
    }

    public async ValueTask<T> UpdateAsync(T entity, CancellationToken cancellationToken)
    {
        string id = _getId(entity);
        string body = JsonSerializer.Serialize(entity, SpondereJson.Options);
        string response = await _transport.PutAsync($"/{_routePrefix}/{id}", body, cancellationToken);
        return JsonSerializer.Deserialize<T>(response, SpondereJson.Options)!;
    }

    public async ValueTask<bool> DeleteAsync(string id, CancellationToken cancellationToken)
    {
        return await _transport.DeleteAsync($"/{_routePrefix}/{id}", cancellationToken);
    }

    public async ValueTask<IReadOnlyList<T>> ListAsync(StoreFilter? filter, CancellationToken cancellationToken)
    {
        string path = BuildListPath(filter);
        string response = await _transport.GetAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<T>>(response, SpondereJson.Options)!;
    }

    private string BuildListPath(StoreFilter? filter)
    {
        if (filter is null || filter.Predicates.Count == 0)
            return $"/{_routePrefix}";

        List<string> queryParams = new();
        foreach (KeyValuePair<string, string> predicate in filter.Predicates)
            queryParams.Add($"{predicate.Key}={Uri.EscapeDataString(predicate.Value)}");

        return $"/{_routePrefix}?{string.Join("&", queryParams)}";
    }
}
