using System.Security.Cryptography;
using Spondere.Core.Persistence;

namespace Spondere.Core.Crypto;

/// <summary>Holds the key that seals the server's credential store, generating it when it does not exist yet.</summary>
/// <remarks>
/// The server's store is not tied to a user password: the server has to dispatch inference after a restart with
/// nobody signed in, and a non-admin user has to be able to use it. So the key is random, generated once, and kept
/// in a file the file system restricts to the account running this process - the same model the certificate
/// bundles use, and the model PostgreSQL and Elasticsearch use for theirs.
/// <para>
/// The key is read once, before the host accepts traffic, and answered from memory afterwards. The store asks for
/// it on every dispatch, so an accessor that reached the disk would put file I/O on a request path.
/// </para>
/// </remarks>
public sealed class ServerKeyProvider
{
    private const string KeyFileName = "server-store.key";
    private const int KeyLength = 32;

    private readonly string _keyDirectory;

    private byte[]? _key;

    /// <summary>Creates a provider over a key directory.</summary>
    /// <param name="keyDirectory">Directory holding the key file. Created on first generation.</param>
    public ServerKeyProvider(string keyDirectory)
    {
        _keyDirectory = keyDirectory;
    }

    /// <summary>Gets the store key, throwing when it has not been loaded.</summary>
    /// <remarks>Reading a key that was never loaded is a startup defect, so it breaks visibly rather than reading the disk on a request.</remarks>
    /// <returns>The key. Never null.</returns>
    /// <exception cref="InvalidOperationException"><see cref="LoadAsync"/> has not run.</exception>
    public byte[] Key => _key ?? throw new InvalidOperationException("The server store key has not been loaded.");

    /// <summary>Reads the store key, generating and storing it when no key exists yet.</summary>
    /// <param name="cancellationToken">Cancels the read or the write.</param>
    /// <exception cref="InvalidDataException">The stored key file does not hold a key of the expected length.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        string path = Path.Combine(_keyDirectory, KeyFileName);

        _key = File.Exists(path)
            ? await ReadStoredKeyAsync(path, cancellationToken)
            : await CreateKeyAsync(path, cancellationToken);
    }

    private static async Task<byte[]> ReadStoredKeyAsync(string path, CancellationToken cancellationToken)
    {
        byte[] stored = await File.ReadAllBytesAsync(path, cancellationToken);

        // A truncated or foreign file is not a key. Failing here keeps the store from sealing credentials under
        // bytes that were never generated for it, which would leave them unreadable once the file is replaced.
        if (stored.Length != KeyLength)
            throw new InvalidDataException($"'{path}' does not hold a {KeyLength}-byte key.");

        return stored;
    }

    private async Task<byte[]> CreateKeyAsync(string path, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_keyDirectory);

        byte[] key = RandomNumberGenerator.GetBytes(KeyLength);

        // The directory is closed to other accounts before the key lands in it, so the file is unreachable for
        // the moment between the write and its own restriction.
        await AtomicWrite.WriteAllBytesAsync(path, key, cancellationToken);
        CertificateAuthority.RestrictToCurrentUser(path);

        return key;
    }
}
