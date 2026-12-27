namespace Spondere.Core.Persistence;

/// <summary>Mints entity ids.</summary>
/// <remarks>
/// An id is a GUID rendered as lowercase hex with no separators, so it is a safe file name on every supported
/// platform. Minting belongs to the caller: the store persists the id it is given and rejects an empty one.
/// </remarks>
public static class EntityIds
{
    /// <summary>Mints a new entity id.</summary>
    /// <returns>A 32-character lowercase hex id. Never null or empty.</returns>
    public static string NewId() => Guid.NewGuid().ToString("N");

    /// <summary>Returns the supplied id, or a freshly minted one when it carries no value.</summary>
    /// <param name="id">The caller-supplied id, or null, empty, or whitespace when a fresh one is wanted.</param>
    /// <returns>The supplied id, or a minted id. Never null, empty, or whitespace.</returns>
    public static string EnsureId(string? id) => string.IsNullOrWhiteSpace(id) ? NewId() : id;
}
