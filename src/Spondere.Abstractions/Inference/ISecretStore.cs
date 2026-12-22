using System.Threading;
using System.Threading.Tasks;

namespace Spondere.Abstractions.Inference;

/// <summary>Holds the credentials a provider entry dispatches with.</summary>
/// <remarks>
/// Each host reads the secret from its own store, and the store is chosen by the provider's pool scope: a
/// client-scope provider dispatches in the client, a server-scope provider on the server. Entries are keyed by
/// provider entry id, so a pool entry carries no secret name and pool files are never secrets.
/// <para>
/// A credential value is never returned to a browser; a client reads only whether one exists. A write to the
/// server-scope store does carry the value from the client process to the server, because the server is the
/// host that will use it. That transfer has no transport security.
/// </para>
/// </remarks>
public interface ISecretStore
{
    /// <summary>Reads a provider's credential.</summary>
    /// <param name="entryId">The provider entry's id, unqualified. Cannot be null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The credential, or null when the provider has none. A provider with no credential dispatches unauthenticated.</returns>
    Task<string?> GetAsync(string entryId, CancellationToken cancellationToken);

    /// <summary>Reports whether a provider has a credential, without reading it.</summary>
    /// <param name="entryId">The provider entry's id, unqualified. Cannot be null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when a credential is stored for the provider.</returns>
    Task<bool> HasAsync(string entryId, CancellationToken cancellationToken);

    /// <summary>Stores a provider's credential, replacing any existing one.</summary>
    /// <param name="entryId">The provider entry's id, unqualified. Cannot be null.</param>
    /// <param name="apiKey">The credential. Cannot be null or empty.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="ArgumentException"><paramref name="apiKey"/> is null or empty.</exception>
    Task SetAsync(string entryId, string apiKey, CancellationToken cancellationToken);

    /// <summary>Moves a provider's credential when its entry id changes.</summary>
    /// <remarks>A rename that skipped this would orphan the credential and leave the provider dispatching unauthenticated.</remarks>
    /// <param name="fromEntryId">The entry id the credential is stored under. Cannot be null.</param>
    /// <param name="toEntryId">The entry id to store it under. Cannot be null.</param>
    /// <param name="cancellationToken">Cancels the move.</param>
    /// <returns>True when a credential was moved; false when the source provider had none.</returns>
    Task<bool> MoveAsync(string fromEntryId, string toEntryId, CancellationToken cancellationToken);

    /// <summary>Removes a provider's credential.</summary>
    /// <param name="entryId">The provider entry's id, unqualified. Cannot be null.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when a credential was removed; false when the provider had none.</returns>
    Task<bool> DeleteAsync(string entryId, CancellationToken cancellationToken);
}
