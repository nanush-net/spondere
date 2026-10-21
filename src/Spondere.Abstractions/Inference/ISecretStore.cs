using System.Threading;
using System.Threading.Tasks;

namespace Spondere.Abstractions.Inference;

/// <summary>Holds the credentials an endpoint entry dispatches with.</summary>
/// <remarks>
/// Each host reads the secret from its own store, and the store is chosen by the endpoint's pool scope: a
/// local-scope endpoint dispatches in the client, a server-scope endpoint on the server. Entries are keyed by
/// endpoint entry id, so a pool entry carries no secret name and pool files are never secrets.
/// <para>
/// A credential value is never returned to a browser; a client reads only whether one exists. A write to the
/// server-scope store does carry the value from the client process to the server, because the server is the
/// host that will use it. That transfer has no transport security.
/// </para>
/// </remarks>
public interface ISecretStore
{
    /// <summary>Reads an endpoint's credential.</summary>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified. Cannot be null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The credential, or null when the endpoint has none. An endpoint with no credential dispatches unauthenticated.</returns>
    Task<string?> GetAsync(string endpointEntryId, CancellationToken cancellationToken);

    /// <summary>Reports whether an endpoint has a credential, without reading it.</summary>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified. Cannot be null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when a credential is stored for the endpoint.</returns>
    Task<bool> HasAsync(string endpointEntryId, CancellationToken cancellationToken);

    /// <summary>Stores an endpoint's credential, replacing any existing one.</summary>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified. Cannot be null.</param>
    /// <param name="apiKey">The credential. Cannot be null or empty.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="ArgumentException"><paramref name="apiKey"/> is null or empty.</exception>
    Task SetAsync(string endpointEntryId, string apiKey, CancellationToken cancellationToken);

    /// <summary>Moves an endpoint's credential when its entry id changes.</summary>
    /// <remarks>A rename that skipped this would orphan the credential and leave the endpoint dispatching unauthenticated.</remarks>
    /// <param name="fromEntryId">The entry id the credential is stored under. Cannot be null.</param>
    /// <param name="toEntryId">The entry id to store it under. Cannot be null.</param>
    /// <param name="cancellationToken">Cancels the move.</param>
    /// <returns>True when a credential was moved; false when the source endpoint had none.</returns>
    Task<bool> MoveAsync(string fromEntryId, string toEntryId, CancellationToken cancellationToken);

    /// <summary>Removes an endpoint's credential.</summary>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified. Cannot be null.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when a credential was removed; false when the endpoint had none.</returns>
    Task<bool> DeleteAsync(string endpointEntryId, CancellationToken cancellationToken);
}
