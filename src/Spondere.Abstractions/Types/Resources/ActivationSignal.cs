namespace Spondere.Abstractions.Types.Resources;

// Reserved type name for ports that carry activation only, not data.
// The accept-any form of a type variable: an input activation port accepts
// any concrete type; an output activation port connects only to activation
// ports. No type inference is involved - the match rule is "the target port
// is ActivationSignal, or the two type names are equal."
public sealed record ActivationSignal : IGraphType
{
    public static TypeDefinition TypeDefinition => new()
    {
        ClrType = typeof(ActivationSignal),
        Surfacing = Surfacing.None,
        SupportsPool = false,
        SupportsFreeForm = false
    };
}