namespace Spondere.Abstractions.Types;

/// <summary>A graph type that a port can carry.</summary>
/// <remarks>
/// An implementing type declares its own <see cref="GraphTypeDefinition"/>, which carries the type's name,
/// surfacing, and config behavior. The engine registers the type so a port carrying it resolves.
/// </remarks>
public interface IGraphType
{
    /// <summary>The type's metadata.</summary>
    /// <value>Never null.</value>
    static abstract GraphTypeDefinition GraphTypeDefinition { get; }
}
