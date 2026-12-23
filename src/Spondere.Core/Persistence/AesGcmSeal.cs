using System.Security.Cryptography;

namespace Spondere.Core.Persistence;

/// <summary>Seals and opens opaque byte strings with AES-GCM.</summary>
/// <remarks>
/// The framing is a 12-byte nonce, the ciphertext, then a 16-byte tag. Random nonce per seal, so the same
/// plaintext never seals to the same bytes twice.
/// </remarks>
internal static class AesGcmSeal
{
    private const int NonceLength = 12;
    private const int TagLength = 16;

    /// <summary>Seals a plaintext.</summary>
    /// <param name="key">The 32-byte key.</param>
    /// <param name="plaintext">The bytes to seal.</param>
    /// <returns>Nonce, ciphertext, and tag in one array, ready to store.</returns>
    internal static byte[] Seal(byte[] key, byte[] plaintext)
    {
        byte[] nonce = RandomNumberGenerator.GetBytes(NonceLength);
        byte[] sealedBytes = new byte[NonceLength + plaintext.Length + TagLength];

        using AesGcm cipher = new(key, TagLength);

        // The nonce is fresh per seal and stored in front of the ciphertext, which is what makes it safe to
        // reuse one key across many seals.
        cipher.Encrypt(
            nonce,
            plaintext,
            sealedBytes.AsSpan(NonceLength, plaintext.Length),
            sealedBytes.AsSpan(NonceLength + plaintext.Length, TagLength));

        nonce.CopyTo(sealedBytes, 0);
        return sealedBytes;
    }

    /// <summary>Opens a sealed byte string.</summary>
    /// <param name="key">The 32-byte key the value was sealed under.</param>
    /// <param name="sealedBytes">A value produced by <see cref="Seal"/>.</param>
    /// <returns>The unsealed plaintext.</returns>
    /// <exception cref="InvalidDataException"><paramref name="sealedBytes"/> is shorter than a nonce and a tag.</exception>
    /// <exception cref="CryptographicException">The key does not open the value, or the value was tampered with.</exception>
    internal static byte[] Open(byte[] key, byte[] sealedBytes)
    {
        // A value shorter than a nonce and a tag cannot be a sealed value. Saying so beats handing the cipher
        // a span it cannot split.
        if (sealedBytes.Length < NonceLength + TagLength)
            throw new InvalidDataException("The sealed value is not a sealed value.");

        int ciphertextLength = sealedBytes.Length - NonceLength - TagLength;
        byte[] plaintext = new byte[ciphertextLength];

        using AesGcm cipher = new(key, TagLength);
        cipher.Decrypt(
            sealedBytes.AsSpan(0, NonceLength),
            sealedBytes.AsSpan(NonceLength, ciphertextLength),
            sealedBytes.AsSpan(NonceLength + ciphertextLength, TagLength),
            plaintext);

        return plaintext;
    }
}
