namespace Spondere.Abstractions.Types.Resources;

/// <summary>The reserved type for a port that carries activation only, not data.</summary>
/// <remarks>
/// An input activation port accepts any concrete type; an output activation port connects only to another
/// activation port. No type inference is involved: the match rule is that the target port is
/// <see cref="ActivationSignal"/>, or the two type names are equal.
/// </remarks>
public sealed record ActivationSignal : IGraphType
{
    /// <summary>The type metadata for the signal.</summary>
    public static TypeDefinition TypeDefinition => new()
    {
        ClrType = typeof(ActivationSignal),
        Surfacing = Surfacing.None,
        SupportsPool = false,
        SupportsFreeForm = false
    };
}
