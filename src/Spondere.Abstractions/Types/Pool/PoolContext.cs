namespace Spondere.Abstractions.Types;

/// <summary>The entries a pooled value is validated against.</summary>
/// <remarks>
/// A resolver assembles the context from the source that matches the pool type: client app-data for a
/// local pool, the server's store for a server pool. Both pool types produce the same shape.
/// </remarks>
public sealed record PoolContext
{
    /// <summary>The pool type the entries come from.</summary>
    public required PoolType PoolType { get; init; }

    /// <summary>The pool's entries.</summary>
    /// <value>Empty when the pool holds no entry.</value>
    public required IReadOnlyList<PoolEntry> Entries { get; init; }
}
