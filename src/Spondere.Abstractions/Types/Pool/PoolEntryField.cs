namespace Spondere.Abstractions.Types;

/// <summary>One editable property of a pool entry.</summary>
/// <remarks>
/// A pooled type declares its entry fields, so the UI renders the properties the type actually reads rather
/// than asking the user to enter raw keys. The declaration sits on the type's
/// <see cref="IPoolTypeDefinition"/>, next to the code that reads the property, so the two cannot drift apart.
/// A type's field list is its whole entry contract: an entry carrying a key outside it is rejected.
/// </remarks>
public sealed record PoolEntryField
{
    /// <summary>The property key, as stored in the entry.</summary>
    /// <remarks>
    /// The key is the entry's property name in <see cref="PoolEntry.Properties"/>, and it is the only
    /// identifier a field has: everything that reads or writes the property goes through it.
    /// <para>
    /// Where it is used: the type's pool definition reads it to resolve a reference
    /// (<see cref="PoolTypeDefinition{T}.ResolveAsync"/>), the pool facade compares entry keys against
    /// it to reject undeclared properties, and the UI sends it on the wire so the entry editor writes each
    /// value under the key the type actually reads. The label is display only; the key is the contract.
    /// </para>
    /// </remarks>
    public required string Key { get; init; }

    /// <summary>The label the UI shows for the property.</summary>
    public required string Label { get; init; }

    /// <summary>An explanatory sentence about the property.</summary>
    /// <remarks>
    /// Shown as a hover tooltip on an info icon beside the field's label in the pool entry editor. Null when
    /// the property needs no explanation.
    /// </remarks>
    public string? Tooltip { get; init; }

    /// <summary>An example value, shown when the field is empty.</summary>
    /// <value>Null when the property needs no example.</value>
    public string? Placeholder { get; init; }

    /// <summary>Whether an entry must carry the property.</summary>
    public bool Required { get; init; }

    /// <summary>How the property's value is entered.</summary>
    /// <value>Null means the single-line text field.</value>
    public Widget? Widget { get; init; }

    /// <summary>The pool type whose entries a <see cref="Widget.PoolEntry"/> field picks from.</summary>
    /// <value>Set only on a <see cref="Widget.PoolEntry"/> field; null on every other field.</value>
    /// <remarks>The entry editor reads it to populate the picker, so a cross-pool reference needs no per-field UI code.</remarks>
    public string? TargetTypeName { get; init; }

    /// <summary>Pre-defined display name field, for use by any pool type that needs a display name</summary>
    /// <remarks>
    /// A pooled type includes this in its own field list when it wants entries shown by a label rather than
    /// by id. It is display data only - no pool definition reads it, and resolution never depends on it.
    /// Including it is a per-type choice, so a type's field list always states its whole entry contract.
    /// </remarks>
    public static PoolEntryField DisplayName { get; } = new()
    {
        Key = "display_name",
        Label = "Display name",
        Tooltip = "A friendly name shown in the UI wherever this entry appears. Falls back to the entry id.",
        Placeholder = "The Entry Display Name"
    };
}
