using System.Security.Cryptography;

namespace Spondere.Abstractions.Content;

// Client-computed content hash. SHA-256 -> hex string.
// Used by nodes to compute content_ref before calling EmitAsync.
public static class ContentHasher
{
    public static string ComputeHash(ReadOnlySpan<byte> content) =>
        Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
}