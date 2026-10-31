using System.Text.Json;
using Spondere.Abstractions;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;
using Spondere.Core.Persistence;

namespace Spondere.Client.Server;

/// <summary>The server-scope pool store, reached over the transport.</summary>
/// <remarks>
/// The server owns its pool directory, so the client reads and writes it through HTTP rather than its file
/// system. Every call routes through the shared transport, which carries the user header.
/// </remarks>
internal sealed class RemotePoolStore : IPoolStore
{
    private const string RoutePrefix = "/pools";

    private readonly ServerTransport _transport;

    internal RemotePoolStore(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <summary>Creates a pool.</summary>
    /// <param name="name">The pool's display name.</param>
    /// <param name="typeName">The type name the pool holds entries for.</param>
    /// <param name="componentScope">The pool's scope.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The created pool descriptor. Never null.</returns>
    /// <exception cref="HttpRequestException">The server reports a failure status.</exception>
    public async Task<PoolDescriptor> CreatePoolAsync(string name, string typeName, ComponentScope componentScope, CancellationToken cancellationToken)
    {
        CreatePoolRequest body = new(name, typeName, componentScope);
        string response = await _transport.PostAsync(
            RoutePrefix, JsonSerializer.Serialize(body, SpondereJson.Options), cancellationToken);

        return Deserialize<PoolDescriptor>(response);
    }

    /// <summary>Renames a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="newName">The new display name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="HttpRequestException">The server reports a failure status.</exception>
    public async Task RenamePoolAsync(string poolId, string newName, CancellationToken cancellationToken)
    {
        RenamePoolRequest body = new(newName);
        await _transport.PostAsync(
            $"{RoutePrefix}/{poolId}/rename", JsonSerializer.Serialize(body, SpondereJson.Options), cancellationToken);
    }

    /// <summary>Deletes a pool and its entries.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public Task DeletePoolAsync(string poolId, CancellationToken cancellationToken)
        => _transport.DeleteAsync($"{RoutePrefix}/{poolId}", cancellationToken);

    /// <summary>Lists the pools for a type.</summary>
    /// <param name="typeName">The type name to filter by.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pools of the type. Empty when none exist. Never null.</returns>
    public async Task<IReadOnlyList<PoolDescriptor>> ListPoolsAsync(string typeName, CancellationToken cancellationToken)
    {
        string response = await _transport.GetAsync(
            $"{RoutePrefix}?type_name={Uri.EscapeDataString(typeName)}", cancellationToken);

        return Deserialize<List<PoolDescriptor>>(response);
    }

    /// <summary>Lists every pool in the store.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>All pools. Empty when none exist. Never null.</returns>
    public async Task<IReadOnlyList<PoolDescriptor>> ListAllPoolsAsync(CancellationToken cancellationToken)
    {
        string response = await _transport.GetAsync(RoutePrefix, cancellationToken);
        return Deserialize<List<PoolDescriptor>>(response);
    }

    /// <summary>Reads a pool's entries.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pool's entries. Empty when the pool holds none. Never null.</returns>
    public async Task<IReadOnlyList<PoolEntry>> GetEntriesAsync(string poolId, CancellationToken cancellationToken)
    {
        string? response = await _transport.TryGetAsync(
            $"{RoutePrefix}/{poolId}/entries", cancellationToken);

        return response is null ? [] : Deserialize<List<PoolEntry>>(response);
    }

    /// <summary>Adds an entry to a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to add.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task AddEntryAsync(string poolId, PoolEntry entry, CancellationToken cancellationToken)
        => await _transport.PostAsync(
            $"{RoutePrefix}/{poolId}/entries", JsonSerializer.Serialize(entry, SpondereJson.Options), cancellationToken);

    /// <summary>Updates an entry in a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task UpdateEntryAsync(string poolId, PoolEntry entry, CancellationToken cancellationToken)
        => await _transport.PutAsync(
            $"{RoutePrefix}/{poolId}/entries/{Uri.EscapeDataString(entry.Id)}",
            JsonSerializer.Serialize(entry, SpondereJson.Options),
            cancellationToken);

    /// <summary>Replaces an entry in a pool, allowing its id to change.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="originalId">The id of the entry being replaced.</param>
    /// <param name="entry">The entry to store in its place.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task RenameEntryAsync(string poolId, string originalId, PoolEntry entry, CancellationToken cancellationToken)
        => await _transport.PostAsync(
            $"{RoutePrefix}/{poolId}/entries/{Uri.EscapeDataString(originalId)}/rename",
            JsonSerializer.Serialize(entry, SpondereJson.Options),
            cancellationToken);

    /// <summary>Reads a single entry from a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entryId">The entry's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The entry, or null when the pool or entry does not exist.</returns>
    public async Task<PoolEntry?> GetEntryAsync(string poolId, string entryId, CancellationToken cancellationToken)
    {
        string? response = await _transport.TryGetAsync(
            $"{RoutePrefix}/{poolId}/entries/{Uri.EscapeDataString(entryId)}", cancellationToken);

        return response is null ? null : Deserialize<PoolEntry>(response);
    }

    /// <summary>Removes an entry from a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entryId">Id of the entry to remove.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public Task RemoveEntryAsync(string poolId, string entryId, CancellationToken cancellationToken)
        => _transport.DeleteAsync(
            $"{RoutePrefix}/{poolId}/entries/{Uri.EscapeDataString(entryId)}", cancellationToken);

    private static T Deserialize<T>(string json)
        => JsonSerializer.Deserialize<T>(json, SpondereJson.Options)
           ?? throw new InvalidOperationException($"The server returned no {typeof(T).Name}.");

    /// <summary>Request body for creating a pool.</summary>
    internal sealed record CreatePoolRequest(string Name, string TypeName, ComponentScope ComponentScope);

    /// <summary>Request body for renaming a pool.</summary>
    internal sealed record RenamePoolRequest(string Name);
}
