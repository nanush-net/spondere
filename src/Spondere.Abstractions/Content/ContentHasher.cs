using System.Security.Cryptography;

namespace Spondere.Abstractions.Content;

/// <summary>Computes the content reference for a content payload.</summary>
/// <remarks>
/// A node computes the reference with this hasher before it emits content, and passes the same reference
/// to the emitter. The reference is the lower-case hexadecimal SHA-256 hash of the content bytes.
/// </remarks>
public static class ContentHasher
{
    /// <summary>Computes the content reference for a payload.</summary>
    /// <param name="content">Content bytes to hash.</param>
    /// <returns>The lower-case hexadecimal SHA-256 hash of the content. Never null.</returns>
    public static string ComputeHash(ReadOnlySpan<byte> content) =>
        Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
}
