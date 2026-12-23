using System.Security.Cryptography;
using Spondere.Core.Crypto;

namespace Spondere.Core.Persistence;

/// <summary>Holds the key that seals the credential vault, sealed under the password-derived key.</summary>
/// <remarks>
/// The vault key is 32 random bytes, generated on first use and never written in the clear. The file holds the
/// vault key sealed with AES-GCM under the wrapping key the caller derives from the signed-in user's password,
/// so the file is useless without that password. The file is restricted to the current user, like the server's
/// store key.
/// <para>
/// A password change stages the vault under the new wrapping key in <c>vault.key.new</c> before replacing
/// <c>vault.key</c>. A leftover <c>vault.key.new</c> after an interrupted change is adopted on the next sign-in,
/// which re-seals the vault under the password the server accepted.
/// </para>
/// </remarks>
public sealed class VaultKeyFile
{
    private const string TemporarySuffix = ".new";

    /// <summary>The length of the vault key, in bytes.</summary>
    public const int KeyLength = 32;

    private readonly string _path;
    private readonly string _temporaryPath;

    /// <summary>Creates a handle for the vault at the given path.</summary>
    /// <param name="path">Path of the vault file. The parent directory is created on first write.</param>
    public VaultKeyFile(string path)
    {
        _path = path;
        _temporaryPath = _path + TemporarySuffix;
    }

    /// <summary>Reports whether a vault file exists.</summary>
    public bool Exists => File.Exists(_path);

    /// <summary>Reports whether a staged vault from an interrupted password change exists.</summary>
    public bool TemporaryExists => File.Exists(_temporaryPath);

    /// <summary>Opens the vault with a wrapping key.</summary>
    /// <param name="wrappingKey">The 32-byte key the vault is sealed under.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The unsealed vault key. The caller owns it and is responsible for zeroing it.</returns>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="InvalidDataException">The file is not a vault sealed under <paramref name="wrappingKey"/>.</exception>
    public async Task<byte[]> OpenAsync(byte[] wrappingKey, CancellationToken cancellationToken)
        => await OpenFileAsync(_path, wrappingKey, cancellationToken);

    /// <summary>Opens the staged vault left by an interrupted password change.</summary>
    /// <param name="wrappingKey">The wrapping key the staged vault is sealed under, derived from the new password.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The unsealed vault key. The caller owns it and is responsible for zeroing it.</returns>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="InvalidDataException">The file is not a vault sealed under <paramref name="wrappingKey"/>.</exception>
    public async Task<byte[]> OpenTemporaryAsync(byte[] wrappingKey, CancellationToken cancellationToken)
        => await OpenFileAsync(_temporaryPath, wrappingKey, cancellationToken);

    /// <summary>Generates a random vault key, seals it, and stores it as the vault file.</summary>
    /// <param name="wrappingKey">The wrapping key to seal the new vault under.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The new vault key. The caller owns it and is responsible for zeroing it.</returns>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public async Task<byte[]> CreateAsync(byte[] wrappingKey, CancellationToken cancellationToken)
    {
        byte[] vaultKey = RandomNumberGenerator.GetBytes(KeyLength);
        await WriteSealedAsync(_path, vaultKey, wrappingKey, cancellationToken);
        return vaultKey;
    }

    /// <summary>Stages a copy of the vault sealed under a new wrapping key, without touching the current vault.</summary>
    /// <param name="vaultKey">The vault key to re-seal. The caller keeps ownership.</param>
    /// <param name="newWrappingKey">The wrapping key derived from the new password.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="ArgumentException"><paramref name="vaultKey"/> is not <see cref="KeyLength"/> bytes.</exception>
    /// <exception cref="IOException">The staged file cannot be written.</exception>
    public Task SealTemporaryAsync(byte[] vaultKey, byte[] newWrappingKey, CancellationToken cancellationToken)
    {
        if (vaultKey.Length != KeyLength)
            throw new ArgumentException($"A vault key is {KeyLength} bytes.", nameof(vaultKey));

        return WriteSealedAsync(_temporaryPath, vaultKey, newWrappingKey, cancellationToken);
    }

    /// <summary>Replaces the vault file with the staged copy.</summary>
    /// <remarks>The rename is atomic on the file systems this targets; a crash lands on one side or the other.</remarks>
    /// <exception cref="IOException">The staged file does not exist or cannot be moved into place.</exception>
    public void PromoteTemporary()
    {
        File.Move(_temporaryPath, _path, overwrite: true);
    }

    /// <summary>Discards the staged vault, if any.</summary>
    public void DeleteTemporary()
    {
        if (File.Exists(_temporaryPath))
            File.Delete(_temporaryPath);
    }

    private static async Task<byte[]> OpenFileAsync(string path, byte[] wrappingKey, CancellationToken cancellationToken)
    {
        byte[] sealedBytes = await File.ReadAllBytesAsync(path, cancellationToken);

        try
        {
            return AesGcmSeal.Open(wrappingKey, sealedBytes);
        }
        catch (Exception exception) when (exception is CryptographicException or InvalidDataException)
        {
            throw new InvalidDataException(
                "The vault cannot be opened with this key. It may have been sealed under a different password.",
                exception);
        }
    }

    private static async Task WriteSealedAsync(string path, byte[] vaultKey, byte[] wrappingKey, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        byte[] sealedBytes = AesGcmSeal.Seal(wrappingKey, vaultKey);

        await AtomicWrite.WriteAllBytesAsync(path, sealedBytes, cancellationToken);
        CertificateAuthority.RestrictToCurrentUser(path);
    }
}
