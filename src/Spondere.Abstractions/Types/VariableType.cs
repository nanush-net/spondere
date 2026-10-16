namespace Spondere.Abstractions.Types;

/// <summary>A placeholder type declared on a port instead of a concrete type.</summary>
/// <remarks>
/// Validation infers the concrete type from the port's connections, and every connection to the port must
/// resolve to the same concrete type. Name-based matching is extended rather than replaced: the matched
/// name is a variable to resolve.
/// The port accepts any type and passes the value through unchanged.
/// </remarks>
public sealed record VariableType : IGraphType
{
    /// <summary>The type metadata for the placeholder.</summary>
    public static TypeDefinition TypeDefinition => new()
    {
        ClrType = typeof(VariableType),
        Surfacing = Surfacing.None,
        SupportsPool = false,
        SupportsFreeForm = false
    };
}
