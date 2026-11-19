using System.Text.Json;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;

namespace Spondere.Core.Persistence;

/// <summary>A file-backed credential store: one file per endpoint entry id.</summary>
/// <remarks>
/// The file holds an object rather than a bare string, so a provider needing more than one credential field
/// can be added without changing the format. Every write is atomic.
/// <para>
/// This store writes credentials in the clear. Both hosts use it through <see cref="ProtectedSecretStore"/>, which
/// keeps its file naming and deletion and replaces its read and write; nothing should reach a credential file
/// through this class alone.
/// </para>
/// Credentials are keyed by the endpoint entry's unqualified id, which is unique across a type's pools, so a
/// pool entry never carries a secret name.
/// </remarks>
public sealed class FileSecretStore : ISecretStore
{
    private readonly string _secretsDirectory;

    /// <summary>Creates a store over a directory.</summary>
    /// <param name="secretsDirectory">Directory holding the credential files. Created on first write.</param>
    public FileSecretStore(string secretsDirectory)
    {
        _secretsDirectory = secretsDirectory;
    }

    /// <summary>Reads an endpoint's credential.</summary>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The credential, or null when the endpoint has none.</returns>
    public async Task<string?> GetAsync(string endpointEntryId, CancellationToken cancellationToken)
    {
        SecretFile? secret = await ReadAsync(endpointEntryId, cancellationToken);
        return string.IsNullOrEmpty(secret?.ApiKey) ? null : secret.ApiKey;
    }

    /// <summary>Reports whether an endpoint has a credential, without reading it.</summary>
    /// <remarks>
    /// An id this store cannot turn into a file name has no credential, so that answers false rather than throwing.
    /// A presence check is asked about whatever entry the UI is showing, including one stored before ids were
    /// validated; a throw there would fail a question that has an answer.
    /// </remarks>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when a credential is stored for the endpoint.</returns>
    public async Task<bool> HasAsync(string endpointEntryId, CancellationToken cancellationToken)
    {
        if (!PoolReferenceId.IsValidEntryId(endpointEntryId))
            return false;

        return await GetAsync(endpointEntryId, cancellationToken) is not null;
    }

    /// <summary>Stores an endpoint's credential, replacing any existing one.</summary>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="apiKey">The credential. Cannot be null or empty.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="ArgumentException"><paramref name="apiKey"/> is null or empty.</exception>
    public async Task SetAsync(string endpointEntryId, string apiKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(apiKey))
            throw new ArgumentException("A credential cannot be empty.", nameof(apiKey));

        await WriteAsync(new SecretFile { ApiKey = apiKey }, endpointEntryId, cancellationToken);
    }

    /// <summary>Moves an endpoint's credential when its entry id changes.</summary>
    /// <param name="fromEntryId">The entry id the credential is stored under.</param>
    /// <param name="toEntryId">The entry id to store it under.</param>
    /// <param name="cancellationToken">Cancels the move.</param>
    /// <returns>True when a credential was moved; false when the source endpoint had none.</returns>
    public async Task<bool> MoveAsync(string fromEntryId, string toEntryId, CancellationToken cancellationToken)
    {
        SecretFile? secret = await ReadAsync(fromEntryId, cancellationToken);
        if (secret is null)
            return false;

        await WriteAsync(secret, toEntryId, cancellationToken);

        string sourcePath = SecretFilePath(fromEntryId);
        if (File.Exists(sourcePath))
            File.Delete(sourcePath);

        return true;
    }

    /// <summary>Removes an endpoint's credential.</summary>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when a credential was removed; false when the endpoint had none.</returns>
    public Task<bool> DeleteAsync(string endpointEntryId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string path = SecretFilePath(endpointEntryId);
        if (!File.Exists(path))
            return Task.FromResult(false);

        File.Delete(path);
        return Task.FromResult(true);
    }

    /// <summary>Gets the file a credential is stored in, refusing an id it cannot name.</summary>
    /// <remarks>This store owns the naming rule, so a wrapper that stores the file itself asks for the path here rather than repeating the rule.</remarks>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <returns>The path the credential is stored at. Never null.</returns>
    /// <exception cref="ArgumentException">The id is not usable as a file name.</exception>
    internal string SecretFilePath(string endpointEntryId)
    {
        // The id becomes a file name, so the store refuses one it cannot name. The pool layer already rejects
        // such an id on write; this is the second boundary, for a caller that reaches the store directly. Without
        // it an id carrying a path separator writes outside this directory, or fails on a directory that does not
        // exist - both of which are storage defects, not user mistakes.
        if (!PoolReferenceId.IsValidEntryId(endpointEntryId))
            throw new ArgumentException(PoolReferenceId.EntryIdRuleMessage(endpointEntryId), nameof(endpointEntryId));

        return Path.Combine(_secretsDirectory, $"{endpointEntryId}.json");
    }

    private async Task<SecretFile?> ReadAsync(string endpointEntryId, CancellationToken cancellationToken)
    {
        string path = SecretFilePath(endpointEntryId);
        if (!File.Exists(path))
            return null;

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<SecretFile>(json, SpondereJson.Options);
    }

    private async Task WriteAsync(SecretFile secret, string endpointEntryId, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_secretsDirectory);
        string json = JsonSerializer.Serialize(secret, SpondereJson.Options);
        await AtomicWrite.WriteAllTextAsync(SecretFilePath(endpointEntryId), json, cancellationToken);
    }

    /// <summary>One endpoint's stored credential.</summary>
    /// <remarks>A file rather than a bare string, so a second field can be added without a format break.</remarks>
    private sealed record SecretFile
    {
        /// <summary>The credential.</summary>
        public string ApiKey { get; init; } = "";
    }
}
