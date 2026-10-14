using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

namespace Spondere.Engine.Runtime;

internal sealed record NodeContext : INodeContext
{
    public string NodeId { get; }

    public IReadOnlyDictionary<string, IReadOnlyList<object?>> Inputs { get; }

    public object? TriggerPayload { get; }

    public IEventEmitter EventEmitter { get; }

    private readonly IReadOnlyDictionary<Type, object> _capabilities;

    public NodeContext(
        string nodeId,
        IReadOnlyDictionary<string, IReadOnlyList<object?>> inputs,
        object? triggerPayload,
        IEventEmitter eventEmitter,
        IReadOnlyDictionary<Type, object> capabilities)
    {
        NodeId = nodeId;
        Inputs = inputs;
        TriggerPayload = triggerPayload;
        EventEmitter = eventEmitter;
        _capabilities = capabilities;
    }

    public T? GetCapability<T>() where T : class =>
        _capabilities.TryGetValue(typeof(T), out object? capability) ? (T)capability : null;

    public bool TryGetInput<T>(InputPort<T> port, out T value) where T : class, Spondere.Abstractions.Types.IGraphType
    {
        if (Inputs.TryGetValue(port.Name, out IReadOnlyList<object?>? values)
            && values.Count > 0
            && values[0] is T typed)
        {
            value = typed;
            return true;
        }

        value = null!;
        return false;
    }

    public InputReader ReadInputs() => new(Inputs);
}