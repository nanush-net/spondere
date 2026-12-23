using System.Globalization;
using System.Security.Cryptography;

namespace Spondere.Core.Crypto;

/// <summary>Derives a password's encryption key and its stored verifier from one PBKDF2 call.</summary>
/// <remarks>
/// One derivation produces 64 bytes. The first 32 are the encryption key and never leave memory; the second 32
/// are the verifier and are stored. Both sides run this: the client to hold the key, the server to check the
/// verifier, from the same password and salt.
/// <para>
/// The stored string is self-describing - <c>pbkdf2$iterations$salt_base64$verifier_base64</c> - so verification
/// reproduces the derivation from the string alone and the cost can rise later without invalidating stored
/// hashes.
/// </para>
/// </remarks>
public static class PasswordHasher
{
    private const string Scheme = "pbkdf2";
    private const int Iterations = 210_000;
    private const int SaltLength = 16;
    private const int KeyLength = 32;
    private const int DerivedLength = KeyLength * 2;

    /// <summary>Derives a password's encryption key and stores the matching verifier string.</summary>
    /// <param name="password">The password to derive from. Cannot be null or empty.</param>
    /// <returns>The encryption key and the string to store. Never null.</returns>
    /// <exception cref="ArgumentException"><paramref name="password"/> is null or empty.</exception>
    public static PasswordHashResult Hash(string password)
    {
        if (string.IsNullOrEmpty(password))
            throw new ArgumentException("A password cannot be empty.", nameof(password));

        byte[] salt = RandomNumberGenerator.GetBytes(SaltLength);
        byte[] derived = Derive(password, salt);

        byte[] encryptionKey = derived[..KeyLength];
        byte[] verifier = derived[KeyLength..];

        string hashString = string.Join(
            '$',
            Scheme,
            Iterations.ToString(),
            Convert.ToBase64String(salt),
            Convert.ToBase64String(verifier));

        return new PasswordHashResult(encryptionKey, hashString, salt);
    }

    /// <summary>Derives a verifier string from a password and a caller-supplied salt.</summary>
    /// <remarks>
    /// The output format is identical to <see cref="Hash"/>, so a string produced here verifies the same way.
    /// The salt length is fixed by the scheme; a salt of any other length produces a string that still verifies,
    /// but callers are expected to pass <c>SaltLength</c> bytes.
    /// </remarks>
    /// <param name="password">The password to derive from. Cannot be null or empty.</param>
    /// <param name="salt">The salt to derive with. Cannot be null or empty.</param>
    /// <returns>The self-describing string the password verifies against. Never null.</returns>
    /// <exception cref="ArgumentException"><paramref name="password"/> is null or empty.</exception>
    /// <exception cref="ArgumentException"><paramref name="salt"/> is null or empty.</exception>
    public static string HashWithSalt(string password, byte[] salt)
    {
        if (string.IsNullOrEmpty(password))
            throw new ArgumentException("A password cannot be empty.", nameof(password));

        if (salt is null || salt.Length == 0)
            throw new ArgumentException("A salt cannot be null or empty.", nameof(salt));

        byte[] derived = Derive(password, salt);
        string hashString = string.Join(
            '$',
            Scheme,
            Iterations.ToString(),
            Convert.ToBase64String(salt),
            Convert.ToBase64String(derived[KeyLength..]));
        CryptographicOperations.ZeroMemory(derived);

        return hashString;
    }

    /// <summary>Reports whether a string is shaped exactly like a hash this scheme produces.</summary>
    /// <remarks>
    /// This checks shape, not correctness: scheme, iteration count, salt and verifier lengths, and canonical base64.
    /// A string this accepts is safe to store and to pass to <see cref="Verify"/>. Callers storing a verifier they
    /// did not derive themselves must check it here first, so a malformed string cannot reach the store.
    /// </remarks>
    /// <param name="value">The candidate verifier string.</param>
    /// <returns>True when every part parses and matches the scheme's fixed parameters.</returns>
    public static bool IsWellFormed(string value)
    {
        if (string.IsNullOrEmpty(value))
            return false;

        string[] parts = value.Split('$');
        if (parts.Length != 4 || parts[0] != Scheme)
            return false;

        if (!string.Equals(parts[1], Iterations.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
            return false;

        return TryDecodeCanonical(parts[2], SaltLength, out _) && TryDecodeCanonical(parts[3], KeyLength, out _);
    }

    /// <summary>Decodes the salt from a string previously accepted by <see cref="IsWellFormed"/>.</summary>
    /// <param name="value">The candidate verifier string.</param>
    /// <returns>The salt bytes, or null when the string is not well formed.</returns>
    public static byte[]? TryReadSalt(string value)
    {
        if (!IsWellFormed(value))
            return null;

        byte[] salt = Convert.FromBase64String(value.Split('$')[2]);
        return salt;
    }

    /// <summary>Reads the salt out of a stored hash string.</summary>
    /// <remarks>
    /// The salt is not secret: its job is to be unique per user, so the same password does not derive the same
    /// bytes twice. It travels to the client at login so both sides derive from the same input.
    /// </remarks>
    /// <param name="hashString">A string this scheme produced.</param>
    /// <returns>The salt the string was derived with. Never null.</returns>
    /// <exception cref="FormatException"><paramref name="hashString"/> is not a hash this scheme produced.</exception>
    public static byte[] ReadSalt(string hashString)
    {
        string[] parts = hashString.Split('$');

        if (parts.Length != 4 || parts[0] != Scheme)
            throw new FormatException($"'{hashString}' is not a {Scheme} hash string.");

        return Convert.FromBase64String(parts[2]);
    }

    /// <summary>Verifies a password against a stored hash string and returns its encryption key.</summary>
    /// <remarks>A password that does not match is an expected outcome, not a failure: it returns null.</remarks>
    /// <param name="password">The password to check.</param>
    /// <param name="hashString">The stored string a previous derivation produced.</param>
    /// <returns>The encryption key when the password matches; null otherwise.</returns>
    /// <exception cref="FormatException"><paramref name="hashString"/> is not a hash this scheme produced.</exception>
    public static byte[]? Verify(string password, string hashString)
    {
        string[] parts = hashString.Split('$');

        if (parts.Length != 4 || parts[0] != Scheme)
            throw new FormatException($"'{hashString}' is not a {Scheme} hash string.");

        int iterations = int.Parse(parts[1]);
        byte[] salt = Convert.FromBase64String(parts[2]);
        byte[] expectedVerifier = Convert.FromBase64String(parts[3]);

        byte[] derived = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            KeyLength + expectedVerifier.Length);

        byte[] actualVerifier = derived[KeyLength..];

        if (!CryptographicOperations.FixedTimeEquals(actualVerifier, expectedVerifier))
        {
            CryptographicOperations.ZeroMemory(derived);
            return null;
        }

        byte[] encryptionKey = derived[..KeyLength];
        CryptographicOperations.ZeroMemory(derived[KeyLength..]);

        return encryptionKey;
    }

    /// <summary>Derives the encryption key from a password and a salt.</summary>
    /// <remarks>
    /// PBKDF2 output is a sequence of blocks, and a shorter request returns a prefix of a longer one. So this
    /// call with a 32-byte key length yields exactly the first 32 bytes of the 64 bytes <see cref="Hash"/>
    /// derives - the same key, from the same salt, without a second scheme.
    /// </remarks>
    /// <param name="password">The password to derive from.</param>
    /// <param name="salt">The salt to derive with.</param>
    /// <returns>The 32-byte key. Never null.</returns>
    public static byte[] DeriveKey(string password, byte[] salt)
        => Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeyLength);

    /// <summary>Decodes canonical base64 (round-trips byte-for-byte) to an exact-length array.</summary>
    private static bool TryDecodeCanonical(string value, int expectedLength, out byte[] bytes)
    {
        bytes = [];

        try
        {
            byte[] decoded = Convert.FromBase64String(value);
            if (decoded.Length != expectedLength)
                return false;

            if (Convert.ToBase64String(decoded) != value)
                return false;

            bytes = decoded;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static byte[] Derive(string password, byte[] salt)
    {
        return Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            Iterations,
            HashAlgorithmName.SHA256,
            DerivedLength);
    }
}

/// <summary>A password's derived encryption key and the string that verifies it.</summary>
public sealed class PasswordHashResult
{
    /// <summary>Creates a derivation result.</summary>
    /// <param name="encryptionKey">The 32-byte encryption key. Held in memory only.</param>
    /// <param name="hashString">The string to store for later verification.</param>
    /// <param name="salt">The salt the derivation used.</param>
    public PasswordHashResult(byte[] encryptionKey, string hashString, byte[] salt)
    {
        EncryptionKey = encryptionKey;
        HashString = hashString;
        Salt = salt;
    }

    /// <summary>The encryption key derived from the password.</summary>
    public byte[] EncryptionKey { get; }

    /// <summary>The self-describing string that verifies the password.</summary>
    public string HashString { get; }

    /// <summary>The salt the derivation used.</summary>
    public byte[] Salt { get; }
}
