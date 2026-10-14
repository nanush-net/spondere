namespace Spondere.Abstractions.Types;

// A type variable is a placeholder type declared on a port instead of a
// concrete type. The validator infers the concrete type from the port's
// connections at validation time, and all connections to the port must
// resolve to the same concrete type. This extends name-based matching:
// the matched name is a variable to be resolved rather than a fixed name.
// Passthrough - the port accepts any type and passes it through unchanged.
public sealed record VariableType : IGraphType
{
    public static TypeDefinition TypeDefinition => new()
    {
        ClrType = typeof(VariableType),
        Surfacing = Surfacing.None,
        SupportsPool = false,
        SupportsFreeForm = false
    };
}