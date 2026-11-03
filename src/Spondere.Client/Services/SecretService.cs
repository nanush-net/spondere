using Spondere.Abstractions;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;

namespace Spondere.Client.Services;

/// <summary>Routes credential access to the store belonging to the endpoint's pool scope.</summary>
/// <remarks>
/// A credential belongs to the host that dispatches with it. A local-scope endpoint dispatches in this process, so
/// its credential lives in this machine's directory; a server-scope endpoint dispatches on the server, so its
/// credential lives there. This facade is the one place that routing decision is made, so no caller can write a
/// credential to the wrong host.
/// <para>
/// The scope is supplied by the caller from the pool descriptor rather than parsed from an id: an entry id is not
/// unique across scopes, so <c>local/gateway</c> and <c>server/gateway</c> are different credentials on different
/// hosts. The pool descriptor is the authority, and every pool mutation already resolves one.
/// </para>
/// <para>
/// Each store seals a credential before it reaches its disk. The remote store reaches the server over TLS
/// validated against the pinned certificate, and the server authenticates the caller by token and admin role,
/// so a server-scope credential crosses the network protected in transit and is written only by an admin's client.
/// </para>
/// </remarks>
public sealed class SecretService
{
    private readonly ISecretStore _localStore;
    private readonly ISecretStore _serverStore;

    internal SecretService(ISecretStore localStore, ISecretStore serverStore)
    {
        _localStore = localStore;
        _serverStore = serverStore;
    }

    /// <summary>Reads an endpoint's credential from the store for its scope.</summary>
    /// <param name="scope">The scope of the pool holding the endpoint entry.</param>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The credential, or null when the endpoint has none.</returns>
    public Task<string?> GetAsync(ComponentScope scope, string endpointEntryId, CancellationToken cancellationToken)
        => StoreOf(scope).GetAsync(endpointEntryId, cancellationToken);

    /// <summary>Reports whether an endpoint has a credential, in the store for its scope.</summary>
    /// <param name="scope">The scope of the pool holding the endpoint entry.</param>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when the endpoint that dispatches with this credential has one stored.</returns>
    public Task<bool> HasAsync(ComponentScope scope, string endpointEntryId, CancellationToken cancellationToken)
        => StoreOf(scope).HasAsync(endpointEntryId, cancellationToken);

    /// <summary>Stores an endpoint's credential in the store for its scope.</summary>
    /// <param name="scope">The scope of the pool holding the endpoint entry.</param>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="apiKey">The credential to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="ArgumentException"><paramref name="apiKey"/> is null or empty, or the id is unusable.</exception>
    public Task SetAsync(ComponentScope scope, string endpointEntryId, string apiKey, CancellationToken cancellationToken)
        => StoreOf(scope).SetAsync(endpointEntryId, apiKey, cancellationToken);

    /// <summary>Moves an endpoint's credential when its entry id changes.</summary>
    /// <param name="scope">The scope of the pool holding the endpoint entry.</param>
    /// <param name="fromEntryId">The entry id the credential is stored under.</param>
    /// <param name="toEntryId">The entry id to store it under.</param>
    /// <param name="cancellationToken">Cancels the move.</param>
    /// <returns>True when a credential was moved; false when the source endpoint had none.</returns>
    public Task<bool> MoveAsync(ComponentScope scope, string fromEntryId, string toEntryId, CancellationToken cancellationToken)
        => StoreOf(scope).MoveAsync(fromEntryId, toEntryId, cancellationToken);

    /// <summary>Removes an endpoint's credential from the store for its scope.</summary>
    /// <param name="scope">The scope of the pool holding the endpoint entry.</param>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when a credential was removed; false when the endpoint had none.</returns>
    public Task<bool> DeleteAsync(ComponentScope scope, string endpointEntryId, CancellationToken cancellationToken)
        => StoreOf(scope).DeleteAsync(endpointEntryId, cancellationToken);

    private ISecretStore StoreOf(ComponentScope scope) => scope switch
    {
        ComponentScope.Local => _localStore,
        ComponentScope.Server => _serverStore,
        _ => throw new InvalidOperationException($"Unknown pool scope '{scope}'.")
    };
}
