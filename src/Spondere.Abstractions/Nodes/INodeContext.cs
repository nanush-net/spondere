using Spondere.Abstractions.Events;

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
}