using Spondere.Abstractions.Types;

namespace Spondere.Config;

/// <summary>Holds the graph types and pool validators available to config.</summary>
/// <remarks>
/// Two lookups: type definitions by type name, and pool validators by pool name. Registering a type name or a
/// pool name twice is an error.
/// </remarks>
public sealed class TypeRegistry
{
    private readonly Dictionary<string, TypeDefinition> _definitions = [];
    private readonly Dictionary<string, ITypeValidator> _validators = [];

    /// <summary>Registers a graph type.</summary>
    /// <typeparam name="T">The graph type to register.</typeparam>
    /// <exception cref="InvalidOperationException">The type's name is already registered.</exception>
    public void Register<T>() where T : IGraphType => RegisterDefinition(T.TypeDefinition);

    /// <summary>Registers a type definition.</summary>
    /// <param name="definition">The definition to register. Its type name must be unused.</param>
    /// <exception cref="InvalidOperationException">The type's name is already registered.</exception>
    public void RegisterDefinition(TypeDefinition definition)
    {
        if (_definitions.ContainsKey(definition.TypeName))
            throw new InvalidOperationException($"Type definition '{definition.TypeName}' is already registered.");

        _definitions[definition.TypeName] = definition;
    }

    /// <summary>Registers a pool validator.</summary>
    /// <param name="validator">The validator to register. Its pool name must be unused.</param>
    /// <exception cref="InvalidOperationException">The pool name is already registered.</exception>
    public void RegisterValidator(ITypeValidator validator)
    {
        if (_validators.ContainsKey(validator.PoolName))
            throw new InvalidOperationException($"Type validator for pool '{validator.PoolName}' is already registered.");

        _validators[validator.PoolName] = validator;
    }

    /// <summary>Resolves a type definition by type name.</summary>
    /// <param name="typeName">The type name to resolve.</param>
    /// <returns>The registered definition. Never null.</returns>
    /// <exception cref="InvalidOperationException">The type name is not registered.</exception>
    public TypeDefinition ResolveDefinition(string typeName)
    {
        if (!_definitions.TryGetValue(typeName, out TypeDefinition? definition))
            throw new InvalidOperationException($"Type definition '{typeName}' is not registered.");

        return definition;
    }

    /// <summary>Resolves a pool validator by pool name.</summary>
    /// <param name="poolName">The pool name to resolve.</param>
    /// <returns>The registered validator, or null when the pool has no validator.</returns>
    public ITypeValidator? ResolveValidator(string poolName) =>
        _validators.GetValueOrDefault(poolName);

    /// <summary>Reports whether a type name is registered.</summary>
    /// <param name="typeName">The type name to look up.</param>
    /// <returns>True when the type name is registered; false otherwise.</returns>
    public bool HasDefinition(string typeName) => _definitions.ContainsKey(typeName);
}
