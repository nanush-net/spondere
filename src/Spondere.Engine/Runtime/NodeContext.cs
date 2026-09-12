using Spondere.Abstractions.Nodes;

namespace Spondere.Engine.Runtime;

internal sealed record NodeContext : INodeContext
{
    public string NodeId { get; }

    public IReadOnlyDictionary<string, IReadOnlyList<object?>> Inputs { get; }

    public object? TriggerPayload { get; }

    private readonly IReadOnlyDictionary<Type, object> _capabilities;

    public NodeContext(
        string nodeId,
        IReadOnlyDictionary<string, IReadOnlyList<object?>> inputs,
        object? triggerPayload,
        IReadOnlyDictionary<Type, object> capabilities)
    {
        NodeId = nodeId;
        Inputs = inputs;
        TriggerPayload = triggerPayload;
        _capabilities = capabilities;
    }

    public T? GetCapability<T>() where T : class =>
        _capabilities.TryGetValue(typeof(T), out object? capability) ? (T)capability : null;
}