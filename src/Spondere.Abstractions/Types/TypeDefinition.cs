namespace Spondere.Abstractions.Types;

/// <summary>Metadata describing how config resolution treats a graph type.</summary>
/// <remarks>
/// The record carries metadata only; pool behavior lives on <see cref="IPoolTypeDefinition"/>.
/// <see cref="SupportsPool"/> and <see cref="SupportsEmbedded"/> are independent: a type can support a
/// pool, an embedded value, or both. A type that supports both takes the path the profile entry's config
/// source selects. The type name (derived from <see cref="ClrType"/>) is the pool categorization key.
/// Surfacing is derived from the two value-kind flags rather than declared, so a declaration cannot
/// disagree with the value kinds it carries.
/// </remarks>
public sealed record TypeDefinition
{
    /// <summary>The CLR type the definition describes.</summary>
    public required Type ClrType { get; init; }

    /// <summary>Whether the type resolves from a pool.</summary>
    /// <remarks>A type that sets this must implement <see cref="IPoolReference"/>, because pool resolution reads the entry id from that interface. A pool type must also register a pool definition.</remarks>
    public bool SupportsPool { get; init; }

    /// <summary>Whether the type accepts an embedded value from the profile.</summary>
    /// <remarks>This means a field in the node inspector or config profile or config override.</remarks>
    public bool SupportsEmbedded { get; init; }

    /// <summary>The label human-facing surfaces show for the type.</summary>
    /// <value>Null means the type name. Display only: it is never the pool key and never a wire value.</value>
    public string? DisplayName { get; init; }

    /// <summary>The type's default widget.</summary>
    /// <value>Null means the CLR-default widget.</value>
    public Widget? Widget { get; init; }

    /// <summary>Whether the type surfaces in the configuration surface.</summary>
    /// <value>A pool type always surfaces, because its pool membership is system-level context. An embedded type surfaces when the graph author flags it.</value>
    public bool IsSurfaced => SupportsPool || SupportsEmbedded;

    /// <summary>Whether the graph author decides the type's surfacing.</summary>
    /// <value>Only an embedded type leaves the choice to the author; a pool type always surfaces and a port-only type never does.</value>
    public bool IsAuthorSurfaced => !SupportsPool && SupportsEmbedded;

    /// <summary>The type's name.</summary>
    /// <value>Derived from <see cref="ClrType"/>. No separate declaration is needed.</value>
    public string TypeName => ClrType.Name;

    /// <summary>The label a human-facing surface shows.</summary>
    /// <value><see cref="DisplayName"/> when set, otherwise <see cref="TypeName"/>. Never null.</value>
    public string Label => DisplayName ?? TypeName;
}
