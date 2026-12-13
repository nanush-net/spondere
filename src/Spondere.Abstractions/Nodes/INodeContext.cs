using Spondere.Abstractions.Events;

namespace Spondere.Abstractions.Nodes;

/// <summary>Everything a node reaches the engine through during one execution.</summary>
/// <remarks>
/// The engine builds the context for each node start. It carries the node's inputs, the node's value
/// fields, the node's trigger payload, the node's loop context, the event emitter, and the capabilities
/// granted to the run.
/// The event emitter is present on every context. A capability is present only when the run granted it,
/// which happens when the node's descriptor declares it.
/// </remarks>
public interface INodeContext
{
    /// <summary>The id of the node being executed.</summary>
    string NodeId { get; }

    /// <summary>The id of the run the node executes in.</summary>
    Guid RunId { get; }

    /// <summary>The ID of the stream the node is running in</summary>
    string StreamId { get; }

    /// <summary>The node's inputs, keyed by port name.</summary>
    /// <value>One entry per port that received a value. Each entry holds the values delivered to the port.</value>
    IReadOnlyDictionary<string, IReadOnlyList<object?>> Inputs { get; }

    /// <summary>The node's value fields, keyed by field name.</summary>
    /// <value>One entry per value field the node declares that resolved to a value. Empty when the node declares none.</value>
    IReadOnlyDictionary<string, object> ValueFields { get; }

    /// <summary>The payload that triggered the node.</summary>
    /// <value>The trigger payload, or null when the node was not started by a trigger.</value>
    object? TriggerPayload { get; }

    /// <summary>The semantic key of the trigger activation, or null when the node was not trigger-activated.</summary>
    /// <value>
    /// For a control trigger, the control's <c>TriggerKey</c> (or its <c>Id</c> when no key is set).
    /// For a catalog trigger, the trigger definition's identity. Null when the node was not started by a trigger.
    /// The trigger node passes this through to the event payload without interpretation.
    /// </value>
    string? TriggerKey { get; }

    /// <summary>The loop context the node executes in.</summary>
    /// <value>The enclosing loop iterations outermost first, or null when the node runs outside every loop.</value>
    IReadOnlyList<LoopContextEntry>? LoopContext { get; }

    /// <summary>The emitter for the run's stream.</summary>
    /// <value>Present on every context. Never null.</value>
    IEventEmitter EventEmitter { get; }

    /// <summary>Resolves a capability granted to the run.</summary>
    /// <typeparam name="T">The capability interface to resolve.</typeparam>
    /// <returns>The granted capability, or null when the run did not grant it.</returns>
    T? GetCapability<T>() where T : class;
}
