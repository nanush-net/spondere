using Spondere.Abstractions.Infrastructure;

namespace Spondere.Abstractions.Types;

/// <summary>What a pool definition needs to validate and resolve one reference.</summary>
/// <remarks>
/// A reference can point into another type's pool - a model entry names an endpoint entry - so a definition
/// needs more than its own entry list. The context carries the type being resolved, the scope the resolution
/// runs in, that type's own entries, and a lookup across types. The resolver stays generic: it builds the
/// context and never learns what any one type means.
/// </remarks>
public sealed class PoolResolutionContext
{
    /// <summary>Creates a resolution context.</summary>
    /// <param name="typeName">The type being resolved. Cannot be null.</param>
    /// <param name="scope">The pool scope the resolution runs in.</param>
    /// <param name="entries">The type's own entries, within <paramref name="scope"/>. Cannot be null.</param>
    /// <param name="getEntriesAsync">Cross-type entry lookup. Cannot be null.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public PoolResolutionContext(
        string typeName,
        ComponentScope scope,
        IReadOnlyList<PoolEntry> entries,
        Func<string, ComponentScope?, CancellationToken, Task<IReadOnlyList<PoolEntry>>> getEntriesAsync)
    {
        TypeName = typeName ?? throw new ArgumentNullException(nameof(typeName));
        Scope = scope;
        Entries = entries ?? throw new ArgumentNullException(nameof(entries));
        GetEntriesAsync = getEntriesAsync ?? throw new ArgumentNullException(nameof(getEntriesAsync));
    }

    /// <summary>The type being resolved.</summary>
    public string TypeName { get; }

    /// <summary>The pool scope the resolution runs in.</summary>
    /// <value>Every entry in <see cref="Entries"/> belongs to this scope.</value>
    public ComponentScope Scope { get; }

    /// <summary>The type's own entries, within <see cref="Scope"/>.</summary>
    /// <value>Never null. Empty when no pool of the type exists in the scope.</value>
    public IReadOnlyList<PoolEntry> Entries { get; }

    /// <summary>Reads another type's entries.</summary>
    /// <value>Never null. A null scope argument means both scopes merged.</value>
    /// <remarks>Cancellation is the caller's token; a definition passes it through.</remarks>
    public Func<string, ComponentScope?, CancellationToken, Task<IReadOnlyList<PoolEntry>>> GetEntriesAsync { get; }
}
