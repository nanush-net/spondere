namespace Spondere.Abstractions.Types;

// D-GE-057: metadata record describing how config resolution treats a type.
// No behavior - pool behavior lives on ITypeValidator.
// SupportsPool and SupportsFreeForm are independent booleans, not a binary:
// a type can support pool, free-form, or both. SystemPrompt supports both;
// the profile entry's ConfigSource decides which path to walk.
public sealed record TypeDefinition
{
    public required Type ClrType { get; init; }

    public required Surfacing Surfacing { get; init; }

    public bool SupportsPool { get; init; }

    public bool SupportsFreeForm { get; init; }

    public string? PoolName { get; init; }

    // D-UI-019: the type's default widget. Null means the CLR-default widget.
    public Widget? Widget { get; init; }

    // Derived from the CLR type name. No separate declaration needed.
    public string TypeName => ClrType.Name;
}