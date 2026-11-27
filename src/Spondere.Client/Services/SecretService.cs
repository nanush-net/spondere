using Spondere.Abstractions;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;

namespace Spondere.Client.Services;

/// <summary>The single entry point for credential access.</summary>
/// <remarks>
/// A credential belongs to the host that dispatches with it. A local-scope credential dispatches in this process, so
/// it lives in this machine's directory; a server-scope credential dispatches on the server, so it lives there.
/// This facade is the one place that routing decision is made, so no caller can write a credential to the wrong
/// host.
/// <para>
/// The scope is supplied by the caller rather than parsed from an id: an entry id is not unique across scopes, so
/// <c>local/gateway</c> and <c>server/gateway</c> are different credentials on different hosts. The caller that owns
/// the credential - a pool descriptor, a tool configuration - is the authority on its scope.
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

    /// <summary>Reads a credential from the store for its scope.</summary>
    /// <param name="scope">The scope the credential belongs to.</param>
    /// <param name="endpointEntryId">The entry id the credential is stored under, unqualified.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The credential, or null when the entry has none.</returns>
    public Task<string?> GetAsync(ComponentScope scope, string endpointEntryId, CancellationToken cancellationToken)
        => StoreOf(scope).GetAsync(endpointEntryId, cancellationToken);

    /// <summary>Reports whether a credential exists in the store for its scope.</summary>
    /// <param name="scope">The scope the credential belongs to.</param>
    /// <param name="endpointEntryId">The entry id the credential is stored under, unqualified.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when the entry has a credential stored.</returns>
    public Task<bool> HasAsync(ComponentScope scope, string endpointEntryId, CancellationToken cancellationToken)
        => StoreOf(scope).HasAsync(endpointEntryId, cancellationToken);

    /// <summary>Stores a credential in the store for its scope.</summary>
    /// <param name="scope">The scope the credential belongs to.</param>
    /// <param name="endpointEntryId">The entry id to store the credential under, unqualified.</param>
    /// <param name="apiKey">The credential to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="ArgumentException"><paramref name="apiKey"/> is null or empty, or the id is unusable.</exception>
    public Task SetAsync(ComponentScope scope, string endpointEntryId, string apiKey, CancellationToken cancellationToken)
        => StoreOf(scope).SetAsync(endpointEntryId, apiKey, cancellationToken);

    /// <summary>Moves a credential when its entry id changes.</summary>
    /// <param name="scope">The scope the credential belongs to.</param>
    /// <param name="fromEntryId">The entry id the credential is stored under.</param>
    /// <param name="toEntryId">The entry id to store it under.</param>
    /// <param name="cancellationToken">Cancels the move.</param>
    /// <returns>True when a credential was moved; false when the source entry had none.</returns>
    public Task<bool> MoveAsync(ComponentScope scope, string fromEntryId, string toEntryId, CancellationToken cancellationToken)
        => StoreOf(scope).MoveAsync(fromEntryId, toEntryId, cancellationToken);

    /// <summary>Removes a credential from the store for its scope.</summary>
    /// <param name="scope">The scope the credential belongs to.</param>
    /// <param name="endpointEntryId">The entry id the credential is stored under, unqualified.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when a credential was removed; false when the entry had none.</returns>
    public Task<bool> DeleteAsync(ComponentScope scope, string endpointEntryId, CancellationToken cancellationToken)
        => StoreOf(scope).DeleteAsync(endpointEntryId, cancellationToken);

    private ISecretStore StoreOf(ComponentScope scope) => scope switch
    {
        ComponentScope.Local => _localStore,
        ComponentScope.Server => _serverStore,
        _ => throw new InvalidOperationException($"Unknown pool scope '{scope}'.")
    };
}
