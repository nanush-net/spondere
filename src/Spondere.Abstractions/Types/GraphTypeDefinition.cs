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
public sealed record GraphTypeDefinition
{
    /// <summary>The CLR type the definition describes.</summary>
    public required Type ClrType { get; init; }

    /// <summary>Whether the type resolves from a pool.</summary>
    /// <remarks>A type that sets this must implement <see cref="IPoolReference"/>, because pool resolution reads the entry id from that interface. A pool type must also register a pool definition.</remarks>
    public bool SupportsPool { get; init; }

    /// <summary>Whether the type accepts an embedded value from the profile.</summary>
    /// <remarks>This means a field in the node inspector or config profile or config override.</remarks>
    public bool SupportsEmbedded { get; init; }

    /// <summary>Whether the type's value belongs to the graph alone, out of every profile's reach.</summary>
    /// <remarks>
    /// A graph-only type is authoring structure rather than instance configuration: its value is set on the graph
    /// and a profile can never override it. The graph value resolves as a fixed value, and with none set the
    /// field's declared default applies.
    /// The type still carries an embedded value, so the graph author enters it in the node inspector; what it
    /// does not carry is a surfacing choice, because surfacing is what would put the value in a profile.
    /// </remarks>
    public bool IsGraphOnly { get; init; }

    /// <summary>The label human-facing surfaces show for the type.</summary>
    /// <value>Null means the type name. Display only: it is never the pool key and never a wire value.</value>
    public string? DisplayName { get; init; }

    /// <summary>The members of the type's embedded value, in display order.</summary>
    /// <value>Empty when the type carries no embedded value.</value>
    /// <remarks>
    /// This is the type's whole entry contract for an embedded value: a surface renders one control per member,
    /// and each member names the member of the type's record it enters and the widget that enters it. There is
    /// no second statement of the value's shape anywhere, so a declaration cannot disagree with the record.
    /// <para>
    /// A type that sets <see cref="SupportsEmbedded"/> declares at least one member, and the registry rejects a
    /// type that claims an embedded value without saying what it looks like. A type that carries no embedded
    /// value - a pool type, or a runtime payload that only travels on ports - declares none.
    /// </para>
    /// A member's name is its declared name on the record; the key it is stored under is derived from that name
    /// by the shared serializer policy, so this list states the shape once.
    /// The pool reference is not a field: it identifies a pool entry rather than carrying part of the value, so
    /// it never appears here.
    /// </remarks>
    public IReadOnlyList<EmbeddedField> Fields { get; init; } = [];

    /// <summary>Whether the type can appear in the configuration surface at all.</summary>
    /// <value>True when the type supports a pool, an embedded value, or both. Whether an embedded-carrying input actually surfaces is the author's choice - see <see cref="IsAuthorSurfaced"/>.</value>
    /// <remarks>
    /// A graph-only type reports surfaced because it carries an embedded value the config pipeline must be able to
    /// deliver. Its reach stops at the graph value, which is what <see cref="IsAuthorSurfaced"/> reports.
    /// </remarks>
    public bool IsSurfaced => SupportsPool || SupportsEmbedded;

    /// <summary>Whether the graph author decides the type's surfacing.</summary>
    /// <value>A type carrying an embedded value that is not graph-only leaves the choice to the author: a pool-only or graph-only type never does. A type that supports both a pool and an embedded value lets the author choose between surfacing it for the profile and pinning a fixed embedded value on the graph.</value>
    public bool IsAuthorSurfaced => SupportsEmbedded && !IsGraphOnly;

    /// <summary>The type's name.</summary>
    /// <value>Derived from <see cref="ClrType"/>. No separate declaration is needed.</value>
    public string TypeName => ClrType.Name;

    /// <summary>The label a human-facing surface shows.</summary>
    /// <value><see cref="DisplayName"/> when set, otherwise <see cref="TypeName"/>. Never null.</value>
    public string Label => DisplayName ?? TypeName;
}
