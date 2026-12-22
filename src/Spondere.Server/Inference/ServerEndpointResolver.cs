using Spondere.Abstractions;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;
using Spondere.Core.Persistence;
using Spondere.Inference;

namespace Spondere.Server.Inference;

/// <summary>Replaces a request's endpoint and provider with the ones this server's own pool holds.</summary>
/// <remarks>
/// A reference crosses the component boundary; a URL and a credential never do. The request arrives carrying
/// the references the client resolved, and this replaces them with the server's own entries for the same
/// ids - so a client cannot point the server's outbound HTTP at an address of its choosing.
/// The check is a membership check and a scope check, not a validation pipeline: the entries must exist in the
/// server pool and the references must name the server scope.
/// </remarks>
internal sealed class ServerEndpointResolver
{
    private readonly FilePoolStore _poolStore;

    public ServerEndpointResolver(FilePoolStore poolStore)
    {
        _poolStore = poolStore;
    }

    /// <summary>Rewrites a request's endpoint and provider from this server's pool.</summary>
    /// <param name="request">The request as it arrived.</param>
    /// <param name="cancellationToken">Cancels the pool reads.</param>
    /// <returns>The request carrying this server's resolved endpoint and provider.</returns>
    /// <exception cref="InvalidOperationException">The request carries no endpoint or provider, a reference is unqualified or names the client scope, or the server pool holds no such entry.</exception>
    internal async Task<LlmInferenceRequest> ResolveAsync(
        LlmInferenceRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        EndpointRef incomingEndpoint = request.Endpoint;
        ValidateServerScope(incomingEndpoint.PoolEntryId, nameof(EndpointRef));

        ProviderRef incomingProvider = request.Model.Provider
            ?? throw new InvalidOperationException(
                $"Model '{request.Model}' carries no provider. A server-scope request must name one.");
        ValidateServerScope(incomingProvider.PoolEntryId, nameof(ProviderRef));

        IReadOnlyList<PoolEntry> endpointEntries = await ReadEntriesAsync(
            nameof(EndpointRef), ComponentScope.Server, cancellationToken);

        PoolResolutionContext endpointContext = new(
            nameof(EndpointRef),
            ComponentScope.Server,
            endpointEntries,
            ReadEntriesAsync);

        PoolValidationResult endpointResult = await new EndpointPoolTypeDefinition().ValidateAsync(
            new EndpointRef { PoolEntryId = incomingEndpoint.PoolEntryId }, endpointContext, cancellationToken);

        if (!endpointResult.IsValid)
            throw new InvalidOperationException(
                $"The server cannot dispatch endpoint '{incomingEndpoint.PoolEntryId}': {endpointResult.Error}");

        IReadOnlyList<PoolEntry> providerEntries = await ReadEntriesAsync(
            nameof(ProviderRef), ComponentScope.Server, cancellationToken);

        PoolResolutionContext providerContext = new(
            nameof(ProviderRef),
            ComponentScope.Server,
            providerEntries,
            ReadEntriesAsync);

        PoolValidationResult providerResult = await new ProviderPoolTypeDefinition().ValidateAsync(
            new ProviderRef { PoolEntryId = incomingProvider.PoolEntryId }, providerContext, cancellationToken);

        if (!providerResult.IsValid)
            throw new InvalidOperationException(
                $"The server cannot dispatch provider '{incomingProvider.PoolEntryId}': {providerResult.Error}");

        return request with
        {
            Endpoint = (EndpointRef)endpointResult.ResolvedValue!,
            Model = request.Model with { Provider = (ProviderRef)providerResult.ResolvedValue! }
        };
    }

    /// <summary>Checks a reference names the server scope and is qualified.</summary>
    /// <param name="poolEntryId">The qualified pool entry id to check.</param>
    /// <param name="typeName">The reference's type name, for the error message.</param>
    /// <exception cref="InvalidOperationException">The id is unqualified, or names a scope other than the server's.</exception>
    private static void ValidateServerScope(string poolEntryId, string typeName)
    {
        if (!PoolReferenceId.TrySplit(poolEntryId, out ComponentScope scope, out _))
            throw new InvalidOperationException(
                $"{typeName} reference '{poolEntryId}' is not qualified. Expected 'server/<entry-id>'.");

        if (scope != ComponentScope.Server)
            throw new InvalidOperationException(
                $"{typeName} reference '{poolEntryId}' names the {PoolReferenceId.ScopeToken(scope)} scope. The server dispatches server-scope references only.");
    }

    /// <summary>Reads another type's entries from this server's pool.</summary>
    /// <remarks>
    /// The server pool holds both endpoint and provider entries, so one reader serves both resolutions and
    /// backs the cross-type lookup every resolution context carries. A scope is applied when given, so a
    /// non-server pool is never read.
    /// </remarks>
    /// <param name="typeName">The type name to read.</param>
    /// <param name="scope">The scope to read, or null for every pool of the type.</param>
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
        {
            if (scope is { } wanted && pool.ComponentScope != wanted)
                continue;

            entries.AddRange(await _poolStore.GetEntriesAsync(pool.Id, cancellationToken));
        }

        return entries;
    }
}
