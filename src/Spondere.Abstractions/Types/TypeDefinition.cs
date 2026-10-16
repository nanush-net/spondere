namespace Spondere.Abstractions.Types;

/// <summary>Metadata describing how config resolution treats a graph type.</summary>
/// <remarks>
/// The record carries metadata only; pool behavior lives on <see cref="ITypeValidator"/>.
/// <see cref="SupportsPool"/> and <see cref="SupportsFreeForm"/> are independent: a type can support a
/// pool, free-form config, or both. A type that supports both takes the path the profile entry's config
/// source selects.
/// </remarks>
public sealed record TypeDefinition
{
    /// <summary>The CLR type the definition describes.</summary>
    public required Type ClrType { get; init; }

    /// <summary>Whether and how the type surfaces in the configuration surface.</summary>
    public required Surfacing Surfacing { get; init; }

    /// <summary>Whether the type resolves from a pool.</summary>
    public bool SupportsPool { get; init; }

    /// <summary>Whether the type accepts a free-form value from the profile.</summary>
    public bool SupportsFreeForm { get; init; }

    /// <summary>The pool the type resolves from.</summary>
    /// <value>The pool name, or null when the type does not resolve from a pool.</value>
    public string? PoolName { get; init; }

    /// <summary>The type's default widget.</summary>
    /// <value>Null means the CLR-default widget.</value>
    public Widget? Widget { get; init; }

    /// <summary>The type's name.</summary>
    /// <value>Derived from <see cref="ClrType"/>. No separate declaration is needed.</value>
    public string TypeName => ClrType.Name;
}
