namespace Spondere.Abstractions.Nodes;

public interface INodeContext
{
    string NodeId { get; }

    IReadOnlyDictionary<string, IReadOnlyList<object?>> Inputs { get; }

    object? TriggerPayload { get; }

    // Walk state only. Node services arrive as descriptor-declared capabilities;
    // null when not granted.
    T? GetCapability<T>() where T : class;
}