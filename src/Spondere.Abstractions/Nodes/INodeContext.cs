using Spondere.Abstractions.Events;
using Spondere.Abstractions.Ports;

namespace Spondere.Abstractions.Nodes;

public interface INodeContext
{
    string NodeId { get; }

    IReadOnlyDictionary<string, IReadOnlyList<object?>> Inputs { get; }

    object? TriggerPayload { get; }

    // Base service - every node can emit semantic events.
    // The engine provides it; the node does not declare it.
    IEventEmitter EventEmitter { get; }

    // Walk state only. Node services arrive as descriptor-declared capabilities;
    // null when not granted.
    T? GetCapability<T>() where T : class;

    // Typed input reading. Looks up by port name, gets the first value,
    // casts to T. Returns false if absent or wrong type.
    bool TryGetInput<T>(InputPort<T> port, out T value) where T : class, Types.IGraphType;

    // Fluent input reader. Chain Get() calls for each port, then check Fail.
    // Accumulates all failures; non-required ports fail silently when absent.
    InputReader ReadInputs();
}