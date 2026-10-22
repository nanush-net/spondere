using System.Security.Cryptography;
using System.Text;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types;

namespace Spondere.Core.Persistence;

/// <summary>Seals each credential on disk with AES-GCM, decrypting one only while it is being used.</summary>
/// <remarks>
/// A credential is the one value in a pool worth reading off a disk, so it is stored as ciphertext and opened per
/// dispatch rather than held in memory for the life of the process.
/// <para>
/// This wraps <see cref="FileSecretStore"/> rather than replacing it, and uses it for the two things it still does
/// correctly: naming the file for an entry id, and deleting one. Its read and write paths are bypassed, because
/// they serialize JSON and ciphertext is not JSON.
/// </para>
/// <para>
/// The key is supplied by the caller and differs by host: the client's store is opened by a key derived from the
/// signed-in user's password, the server's by a key file of its own. Until that key exists the store is locked -
/// reading or writing a credential throws, while a presence check and a deletion still work, since neither needs
/// to open the file.
/// </para>
/// </remarks>
public sealed class ProtectedSecretStore : ISecretStore
{
    private const int NonceLength = 12;
    private const int TagLength = 16;

    private readonly FileSecretStore _inner;
    private readonly Func<byte[]?> _keyProvider;

    /// <summary>Creates a store over a plaintext store and a key source.</summary>
    /// <param name="inner">The store whose file naming and deletion this one uses.</param>
    /// <param name="keyProvider">Returns the key that seals the files, or null while the store is locked.</param>
    public ProtectedSecretStore(FileSecretStore inner, Func<byte[]?> keyProvider)
    {
        _inner = inner;
        _keyProvider = keyProvider;
    }

    /// <summary>Reads an endpoint's credential, decrypting it.</summary>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The credential, or null when the endpoint has none.</returns>
    /// <exception cref="InvalidOperationException">No key is available, so the store is locked.</exception>
    /// <exception cref="InvalidDataException">The stored file is not a sealed credential.</exception>
    /// <exception cref="CryptographicException">The file does not decrypt under the current key.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public async Task<string?> GetAsync(string endpointEntryId, CancellationToken cancellationToken)
    {
        string path = _inner.SecretFilePath(endpointEntryId);
        if (!File.Exists(path))
            return null;

        byte[] key = RequireKey();
        byte[] sealedBytes = await File.ReadAllBytesAsync(path, cancellationToken);

        return Decrypt(sealedBytes, key);
    }

    /// <summary>Reports whether an endpoint has a credential, without opening it.</summary>
    /// <remarks>An id that cannot name a file has no credential, so that answers false rather than throwing.</remarks>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>True when a credential is stored for the endpoint.</returns>
    public Task<bool> HasAsync(string endpointEntryId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!PoolReferenceId.IsValidEntryId(endpointEntryId))
            return Task.FromResult(false);

        return Task.FromResult(File.Exists(_inner.SecretFilePath(endpointEntryId)));
    }

    /// <summary>Seals an endpoint's credential and stores it, replacing any existing one.</summary>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="apiKey">The credential. Cannot be null or empty.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="ArgumentException"><paramref name="apiKey"/> is null or empty.</exception>
    /// <exception cref="InvalidOperationException">No key is available, so the store is locked.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public async Task SetAsync(string endpointEntryId, string apiKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(apiKey))
            throw new ArgumentException("A credential cannot be empty.", nameof(apiKey));

        string path = _inner.SecretFilePath(endpointEntryId);
        byte[] key = RequireKey();
        byte[] sealedBytes = Encrypt(apiKey, key);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        await AtomicWrite.WriteAllBytesAsync(path, sealedBytes, cancellationToken);
    }

    /// <summary>Moves an endpoint's credential when its entry id changes.</summary>
    /// <remarks>
    /// A rename, so the value is never decrypted and never rewritten - which also means it works while the store
    /// is locked.
    /// </remarks>
    /// <param name="fromEntryId">The entry id the credential is stored under.</param>
    /// <param name="toEntryId">The entry id to store it under.</param>
    /// <param name="cancellationToken">Cancels the move.</param>
    /// <returns>True when a credential was moved; false when the source endpoint had none.</returns>
    public Task<bool> MoveAsync(string fromEntryId, string toEntryId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string sourcePath = _inner.SecretFilePath(fromEntryId);
        string destinationPath = _inner.SecretFilePath(toEntryId);

        if (!File.Exists(sourcePath))
            return Task.FromResult(false);

        // Both files sit in the one directory, so the source's existence is proof the directory is there.
        File.Move(sourcePath, destinationPath, overwrite: true);

        return Task.FromResult(true);
    }

    /// <summary>Removes an endpoint's credential.</summary>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when a credential was removed; false when the endpoint had none.</returns>
    public Task<bool> DeleteAsync(string endpointEntryId, CancellationToken cancellationToken)
        => _inner.DeleteAsync(endpointEntryId, cancellationToken);

    private byte[] RequireKey()
        => _keyProvider() ?? throw new InvalidOperationException("secret store locked");

    private static byte[] Encrypt(string apiKey, byte[] key)
    {
        byte[] plaintext = Encoding.UTF8.GetBytes(apiKey);
        byte[] nonce = RandomNumberGenerator.GetBytes(NonceLength);

        byte[] sealedBytes = new byte[NonceLength + plaintext.Length + TagLength];

        using AesGcm cipher = new(key, TagLength);

        // The nonce is fresh per write and stored in front of the ciphertext, which is what makes it usable as the
        // IV: a nonce reused under one key would leak the plaintext of both writes.
        cipher.Encrypt(
            nonce,
            plaintext,
            sealedBytes.AsSpan(NonceLength, plaintext.Length),
            sealedBytes.AsSpan(NonceLength + plaintext.Length, TagLength));

        nonce.CopyTo(sealedBytes, 0);
        CryptographicOperations.ZeroMemory(plaintext);

        return sealedBytes;
    }

    private static string Decrypt(byte[] sealedBytes, byte[] key)
    {
        // A file shorter than a nonce and a tag cannot be a sealed credential. Saying so beats handing the cipher a
        // span it cannot split.
        if (sealedBytes.Length < NonceLength + TagLength)
            throw new InvalidDataException("The stored credential is not a sealed value.");

        int ciphertextLength = sealedBytes.Length - NonceLength - TagLength;

        using AesGcm cipher = new(key, TagLength);

        byte[] plaintext = new byte[ciphertextLength];
        cipher.Decrypt(
            sealedBytes.AsSpan(0, NonceLength),
            sealedBytes.AsSpan(NonceLength, ciphertextLength),
            sealedBytes.AsSpan(NonceLength + ciphertextLength, TagLength),
            plaintext);

        return Encoding.UTF8.GetString(plaintext);
    }
}
