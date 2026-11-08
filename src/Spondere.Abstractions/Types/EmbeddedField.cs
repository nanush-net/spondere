namespace Spondere.Abstractions.Types;

/// <summary>One member of a type's embedded value.</summary>
/// <remarks>
/// A compound type declares its members, so a field widget renders the members the type actually carries
/// instead of guessing a shape from the type name. The declaration sits on the type's
/// <see cref="GraphTypeDefinition"/>, next to the record whose member it names, so the two cannot drift apart.
/// A member is always a scalar: a value that needs its own compound shape declares a type of its own and
/// carries it on a port rather than inside another value.
/// </remarks>
public sealed record EmbeddedField
{
    /// <summary>The member name, as declared on the type's record.</summary>
    /// <remarks>
    /// The name is the contract: the value is stored under the key the serializer derives from it, so a rename
    /// changes the stored shape. The label a surface shows is derived from the same name.
    /// </remarks>
    public required string Name { get; init; }

    /// <summary>How the member's value is entered.</summary>
    public required Widget Widget { get; init; }
}
