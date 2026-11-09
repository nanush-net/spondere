using System.Linq;
using Spondere.Abstractions.Types;

namespace Spondere.Client.Config;

/// <summary>Holds the graph types and pool validators available to config.</summary>
/// <remarks>
/// Two lookups: type definitions by type name, and pool validators by type name. Registering a type name or a
/// validator for a type name twice is an error.
/// </remarks>
public sealed class GraphTypeRegistry
{
    private readonly Dictionary<string, GraphTypeDefinition> _typeDefinitions = [];
    private readonly Dictionary<string, IPoolTypeDefinition> _poolTypeDefinitions = [];

    /// <summary>Registers a graph type.</summary>
    /// <typeparam name="T">The graph type to register.</typeparam>
    /// <exception cref="InvalidOperationException">The type's name is already registered.</exception>
    public void Register<T>() where T : IGraphType => RegisterDefinition(T.GraphTypeDefinition);

    /// <summary>Registers a type definition.</summary>
    /// <remarks>
    /// A type that accepts an embedded value must declare the fields that value carries. The check runs here
    /// because registration is the one moment every type passes through: a plugin author learns at startup that
    /// the declaration is incomplete, rather than a user meeting a field with nothing to render.
    /// </remarks>
    /// <param name="definition">The definition to register. Its type name must be unused.</param>
    /// <exception cref="InvalidOperationException">The type's name is already registered, or the type accepts an embedded value and declares no fields.</exception>
    private void RegisterDefinition(GraphTypeDefinition definition)
    {
        if (_typeDefinitions.ContainsKey(definition.TypeName))
            throw new InvalidOperationException($"Type definition '{definition.TypeName}' is already registered.");

        if (definition.SupportsEmbedded && definition.Fields.Count == 0)
        {
            throw new InvalidOperationException(
                $"Type definition '{definition.TypeName}' accepts an embedded value but declares no fields, so a "
                + "surface has no control to render and no shape to write. Declare the value's fields on the type.");
        }

        _typeDefinitions[definition.TypeName] = definition;
    }

    /// <summary>Registers a pool validator for a graph type.</summary>
    /// <typeparam name="T">The graph type the validator handles.</typeparam>
    /// <param name="definition">The validator to register.</param>
    /// <exception cref="InvalidOperationException">A validator for the type is already registered.</exception>
    public void RegisterValidator<T>(IPoolTypeDefinition definition) where T : IGraphType
    {
        string typeName = typeof(T).Name;
        if (_poolTypeDefinitions.ContainsKey(typeName))
            throw new InvalidOperationException($"A validator for type '{typeName}' is already registered.");

        _poolTypeDefinitions[typeName] = definition;
    }

    /// <summary>Resolves a type definition by type name.</summary>
    /// <param name="typeName">The type name to resolve.</param>
    /// <returns>The registered definition. Never null.</returns>
    /// <exception cref="InvalidOperationException">The type name is not registered.</exception>
    public GraphTypeDefinition ResolveDefinition(string typeName)
    {
        if (!_typeDefinitions.TryGetValue(typeName, out GraphTypeDefinition? definition))
            throw new InvalidOperationException($"Type definition '{typeName}' is not registered.");

        return definition;
    }

    /// <summary>Resolves a pool validator by type name.</summary>
    /// <param name="typeName">The type name to resolve.</param>
    /// <returns>The registered validator, or null when the type has no validator.</returns>
    public IPoolTypeDefinition? ResolvePoolTypeDefinition(string typeName) =>
        _poolTypeDefinitions.GetValueOrDefault(typeName);

    /// <summary>Resolves a pool validator by graph type.</summary>
    /// <typeparam name="T">The graph type.</typeparam>
    /// <returns>The registered validator, or null when the type has no validator.</returns>
    public IPoolTypeDefinition? ResolvePoolTypeDefinition<T>() where T : IGraphType =>
        _poolTypeDefinitions.GetValueOrDefault(typeof(T).Name);

    /// <summary>Reports whether a type name is registered.</summary>
    /// <param name="typeName">The type name to look up.</param>
    /// <returns>True when the type name is registered; false otherwise.</returns>
    public bool HasDefinition(string typeName) => _typeDefinitions.ContainsKey(typeName);

    /// <summary>Returns all registered types that support pooling.</summary>
    /// <returns>Type definitions where <see cref="GraphTypeDefinition.SupportsPool"/> is true.</returns>
    public IReadOnlyList<GraphTypeDefinition> GetPoolEligibleTypes() =>
        _typeDefinitions.Values.Where(d => d.SupportsPool).ToList();
}
