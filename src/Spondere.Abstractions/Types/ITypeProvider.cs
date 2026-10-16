namespace Spondere.Abstractions.Types;

/// <summary>Declares a graph type to the engine.</summary>
/// <remarks>
/// A type author implements this alongside the type. For alpha, a type provider is registered manually at
/// the composition root.
/// </remarks>
public interface ITypeProvider
{
    /// <summary>The type's metadata.</summary>
    TypeDefinition Definition { get; }

    /// <summary>The type's pool validator.</summary>
    /// <value>The validator for a pool type, or null for a free-form type, which needs no validation.</value>
    ITypeValidator? Validator { get; }
}
