using Spondere.Abstractions.Types;

namespace Spondere.Config;

// D-GE-057: parallel to NodeRegistry. Two dictionaries:
// definitions by type name, validators by pool name.
// Follows NodeRegistry's pattern: mutable Dictionary, throw on duplicate.
// Public so hubs (public ctors, activated by SignalR) can take it as a
// constructor dependency without an accessibility-consistency error.
public sealed class TypeRegistry
{
    private readonly Dictionary<string, TypeDefinition> _definitions = [];
    private readonly Dictionary<string, ITypeValidator> _validators = [];

    public void Register<T>() where T : IGraphType => RegisterDefinition(T.TypeDefinition);

    public void RegisterDefinition(TypeDefinition definition)
    {
        if (_definitions.ContainsKey(definition.TypeName))
            throw new InvalidOperationException($"Type definition '{definition.TypeName}' is already registered.");

        _definitions[definition.TypeName] = definition;
    }

    public void RegisterValidator(ITypeValidator validator)
    {
        if (_validators.ContainsKey(validator.PoolName))
            throw new InvalidOperationException($"Type validator for pool '{validator.PoolName}' is already registered.");

        _validators[validator.PoolName] = validator;
    }

    public TypeDefinition ResolveDefinition(string typeName)
    {
        if (!_definitions.TryGetValue(typeName, out TypeDefinition? definition))
            throw new InvalidOperationException($"Type definition '{typeName}' is not registered.");

        return definition;
    }

    public ITypeValidator? ResolveValidator(string poolName) =>
        _validators.GetValueOrDefault(poolName);

    public bool HasDefinition(string typeName) => _definitions.ContainsKey(typeName);
}
