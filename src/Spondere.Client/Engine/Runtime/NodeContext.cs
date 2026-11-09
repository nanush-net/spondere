using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;

namespace Spondere.Client.Engine.Runtime;

/// <summary>The context one node execution reaches the engine through.</summary>
/// <remarks>Carries the node's inputs, its value fields, its trigger payload, its loop context, its event emitter, and the capabilities granted to the run.</remarks>
internal sealed record NodeContext : INodeContext
{
    /// <summary>The id of the node being executed.</summary>
    public string NodeId { get; }

    /// <summary>The node's inputs, keyed by port name.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<object?>> Inputs { get; }

    /// <summary>The node's value fields, keyed by field name.</summary>
    /// <value>One entry per value field the node declares that resolved to a value. Empty when the node declares none.</value>
    public IReadOnlyDictionary<string, object> ValueFields { get; }

    /// <summary>The payload that triggered the node.</summary>
    /// <value>The trigger payload, or null when the node was not started by a trigger.</value>
    public object? TriggerPayload { get; }

    /// <summary>The semantic key of the trigger activation, or null when the node was not trigger-activated.</summary>
    public string? TriggerKey { get; }

    /// <summary>The loop context the node executes in.</summary>
    /// <value>The enclosing loop iterations outermost first, or null when the node runs outside every loop.</value>
    public IReadOnlyList<LoopContextEntry>? LoopContext { get; }

    /// <summary>The emitter for the run's stream.</summary>
    public IEventEmitter EventEmitter { get; }

    private readonly IReadOnlyDictionary<Type, object> _capabilities;

    /// <summary>Creates a node context.</summary>
    /// <param name="nodeId">Id of the node being executed.</param>
    /// <param name="inputs">Inputs keyed by port name.</param>
    /// <param name="valueFields">Value fields keyed by field name.</param>
    /// <param name="triggerPayload">Payload that triggered the node, or null.</param>
    /// <param name="triggerKey">Semantic key of the trigger activation, or null.</param>
    /// <param name="loopContext">Loop context the node executes in, or null outside every loop.</param>
    /// <param name="eventEmitter">Emitter for the run's stream.</param>
    /// <param name="capabilities">Granted capabilities, keyed by interface.</param>
    public NodeContext(
        string nodeId,
        IReadOnlyDictionary<string, IReadOnlyList<object?>> inputs,
        IReadOnlyDictionary<string, object> valueFields,
        object? triggerPayload,
        string? triggerKey,
        IReadOnlyList<LoopContextEntry>? loopContext,
        IEventEmitter eventEmitter,
        IReadOnlyDictionary<Type, object> capabilities)
    {
        NodeId = nodeId;
        Inputs = inputs;
        ValueFields = valueFields;
        TriggerPayload = triggerPayload;
        TriggerKey = triggerKey;
        LoopContext = loopContext;
        EventEmitter = eventEmitter;
        _capabilities = capabilities;
    }

    /// <summary>Resolves a capability granted to the run.</summary>
    /// <typeparam name="T">The capability interface to resolve.</typeparam>
    /// <returns>The granted capability, or null when the run did not grant it.</returns>
    public T? GetCapability<T>() where T : class =>
        _capabilities.TryGetValue(typeof(T), out object? capability) ? (T)capability : null;
}
