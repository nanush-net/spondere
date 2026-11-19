using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core;
using Spondere.Core.Persistence;

namespace Spondere.Client.Server;

/// <summary>An entity store backed by the server over HTTP.</summary>
/// <remarks>
/// The composition root wires one of these per entity type with a route prefix and an id extractor; the rest of
/// the client consumes the store interface. Serialization uses the shared system settings.
/// </remarks>
/// <typeparam name="T">The entity type the store holds.</typeparam>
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

    /// <summary>Creates an entity.</summary>
    /// <param name="entity">The entity to create.</param>
    /// <param name="cancellationToken">Cancels the create.</param>
    /// <returns>The persisted entity. Never null.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status, as an already existing id does.</exception>
    public async ValueTask<T> CreateAsync(T entity, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(entity, SpondereJson.Options);
        string response = await _transport.PostAsync($"/{_routePrefix}", body, cancellationToken);
        return JsonSerializer.Deserialize<T>(response, SpondereJson.Options)!;
    }

    /// <summary>Reads an entity by id.</summary>
    /// <param name="id">The entity's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The entity, or null when no entity holds the id.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status other than not found.</exception>
    public async ValueTask<T?> ReadAsync(string id, CancellationToken cancellationToken)
    {
        string? response = await _transport.TryGetAsync($"/{_routePrefix}/{id}", cancellationToken);

        if (response is null)
            return null;

        return JsonSerializer.Deserialize<T>(response, SpondereJson.Options);
    }

    /// <summary>Updates an existing entity.</summary>
    /// <param name="entity">The entity to persist.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>The persisted entity. Never null.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status, as a missing id does.</exception>
    public async ValueTask<T> UpdateAsync(T entity, CancellationToken cancellationToken)
    {
        string id = _getId(entity);
        string body = JsonSerializer.Serialize(entity, SpondereJson.Options);
        string response = await _transport.PutAsync($"/{_routePrefix}/{id}", body, cancellationToken);
        return JsonSerializer.Deserialize<T>(response, SpondereJson.Options)!;
    }

    /// <summary>Deletes an entity by id.</summary>
    /// <param name="id">The entity's id.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    /// <returns>True when an entity was deleted; false when no entity held the id.</returns>
    public async ValueTask<bool> DeleteAsync(string id, CancellationToken cancellationToken)
    {
        return await _transport.DeleteAsync($"/{_routePrefix}/{id}", cancellationToken);
    }

    /// <summary>Lists the entities that match a filter.</summary>
    /// <param name="filter">Filter to apply, or null to list every entity.</param>
    /// <param name="cancellationToken">Cancels the list.</param>
    /// <returns>The matching entities. Empty when none match. Never null.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status.</exception>
    public async ValueTask<IReadOnlyList<T>> ListAsync(EntityStoreFilter? filter, CancellationToken cancellationToken)
    {
        string path = BuildListPath(filter);
        string response = await _transport.GetAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<T>>(response, SpondereJson.Options)!;
    }

    /// <summary>Builds the list path from a filter.</summary>
    /// <param name="filter">Filter to encode, or null.</param>
    /// <returns>The route, with each predicate as a query parameter. The route alone when the filter holds no predicate.</returns>
    private string BuildListPath(EntityStoreFilter? filter)
    {
        if (filter is null || filter.Predicates.Count == 0)
            return $"/{_routePrefix}";

        List<string> queryParams = new();
        foreach (KeyValuePair<string, string> predicate in filter.Predicates)
            queryParams.Add($"{predicate.Key}={Uri.EscapeDataString(predicate.Value)}");

        return $"/{_routePrefix}?{string.Join("&", queryParams)}";
    }
}
