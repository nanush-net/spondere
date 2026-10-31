using Spondere.Abstractions.Infrastructure;

namespace Spondere.Abstractions.Types;

/// <summary>A pool's identity and metadata.</summary>
public sealed record PoolDescriptor
{
    /// <summary>The pool's immutable identity.</summary>
    /// <value>Stable across renames. Used in file names and references.</value>
    public required string Id { get; init; }

    /// <summary>The pool's display name.</summary>
    /// <value>Mutable. Distinct from <see cref="Id"/>.</value>
    public required string Name { get; init; }

    /// <summary>The type name the pool holds entries for.</summary>
    /// <value>Derived from <see cref="System.Type.Name"/> of the pool's graph type.</value>
    public required string TypeName { get; init; }

    /// <summary>The pool's scope.</summary>
    public required ComponentScope ComponentScope { get; init; }
}