using Spondere.Abstractions;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;
using Spondere.Core.Persistence;
using Spondere.Inference;

namespace Spondere.Server.Inference;

/// <summary>Replaces a request's endpoint with the one this server's own pool holds.</summary>
/// <remarks>
/// A reference crosses the component boundary; a URL and a credential never do. The request arrives carrying
/// the reference the client resolved, and this replaces that endpoint with the server's own entry for the same
/// id - so a client cannot point the server's outbound HTTP at an address of its choosing.
/// The check is a membership check and a scope check, not a validation pipeline: the entry must exist in the
/// server pool and the reference must name the server scope.
/// </remarks>
internal sealed class ServerEndpointResolver
{
    private readonly FilePoolStore _poolStore;

    public ServerEndpointResolver(FilePoolStore poolStore)
    {
        _poolStore = poolStore;
    }

    /// <summary>Rewrites a request's endpoint from this server's pool.</summary>
    /// <param name="request">The request as it arrived.</param>
    /// <param name="cancellationToken">Cancels the pool reads.</param>
    /// <returns>The request carrying this server's resolved endpoint.</returns>
    /// <exception cref="InvalidOperationException">The request carries no endpoint, the reference is unqualified or names the local scope, or the server pool holds no such entry.</exception>
    internal async Task<LlmInferenceRequest> ResolveAsync(
        LlmInferenceRequest request,
        CancellationToken cancellationToken)
    {
        EndpointRef incoming = request.Model.Endpoint
            ?? throw new InvalidOperationException(
                $"Model '{request.Model}' carries no endpoint. A server-scope request must name one.");

        if (!PoolReferenceId.TrySplit(incoming.PoolEntryId, out ComponentScope scope, out string entryId))
            throw new InvalidOperationException(
                $"Endpoint reference '{incoming.PoolEntryId}' is not qualified. Expected 'server/<entry-id>'.");

        if (scope != ComponentScope.Server)
            throw new InvalidOperationException(
                $"Endpoint reference '{incoming.PoolEntryId}' names the {PoolReferenceId.ScopeToken(scope)} scope. The server dispatches server-scope endpoints only.");

        IReadOnlyList<PoolDescriptor> pools = await _poolStore.ListPoolsAsync(
            nameof(EndpointRef), cancellationToken);

        List<PoolEntry> entries = [];
        foreach (PoolDescriptor pool in pools)
            entries.AddRange(await _poolStore.GetEntriesAsync(pool.Id, cancellationToken));

        PoolResolutionContext context = new(
            nameof(EndpointRef),
            ComponentScope.Server,
            entries,
            ReadEntriesAsync);

        EndpointPoolTypeDefinition definition = new();
        EndpointRef reference = new() { PoolEntryId = incoming.PoolEntryId };

        PoolValidationResult result = await definition.ValidateAsync(
            reference, context, cancellationToken);

        if (!result.IsValid)
            throw new InvalidOperationException(
                $"The server cannot dispatch endpoint '{incoming.PoolEntryId}': {result.Error}");

        return request with
        {
            Model = request.Model with { Endpoint = (EndpointRef)result.ResolvedValue! }
        };
    }

    /// <summary>Reads another type's entries from this server's pool.</summary>
    /// <remarks>
    /// The server pool holds endpoint entries only, so a cross-type lookup during endpoint resolution has
    /// nothing to read. The delegate exists because the resolution context requires one.
    /// </remarks>
    /// <param name="typeName">The type name to read.</param>
    /// <param name="scope">The scope to read, or null for both.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The entries. Never null.</returns>
    private async Task<IReadOnlyList<PoolEntry>> ReadEntriesAsync(
        string typeName,
        ComponentScope? scope,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<PoolDescriptor> pools = await _poolStore.ListPoolsAsync(typeName, cancellationToken);

        List<PoolEntry> entries = [];
        foreach (PoolDescriptor pool in pools)
            entries.AddRange(await _poolStore.GetEntriesAsync(pool.Id, cancellationToken));

        return entries;
    }
}
