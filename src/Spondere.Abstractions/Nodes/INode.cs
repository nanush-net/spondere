using Spondere.Abstractions.Ports;

namespace Spondere.Abstractions.Nodes;

/// <summary>A node implementation that runs as one step of a graph.</summary>
/// <remarks>
/// A node declares its ports, its capabilities, and its free-form input defaults, then performs its work
/// in <see cref="ExecuteAsync"/>.
/// The engine instantiates the implementation once per node type at bind time and reuses that instance
/// for every run of the type, so an implementation keeps no per-run state in its fields.
/// A node reaches the engine only through <see cref="INodeContext"/>: it reads inputs, resolves
/// descriptor-declared capabilities, and emits events. A node resolves no service of its own.
/// </remarks>
public interface INode
{
    /// <summary>The node's descriptor.</summary>
    /// <value>Ports, category, display description, and declared capabilities. Never null. Stable for the lifetime of the implementation.</value>
    NodeDescriptor Descriptor { get; }

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Null when the node declares no defaults. A value applies only to an input that is not connected.</value>
    NodeDefaults? Defaults { get; }

    /// <summary>Executes the node's work.</summary>
    /// <remarks>
    /// The engine emits the node's start event before this method runs and emits exactly one terminal
    /// event after it returns or is cancelled.
    /// A result with <see cref="NodeStatus.Failed"/> is a normal outcome: the engine records the failure
    /// and delivers no outputs.
    /// An exception that is not a cancellation is not caught by the engine.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries inputs, the event emitter, and the capabilities granted to the run.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>The node's result. A completed result carries the value for each output port the node set.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled. The engine records the node as aborted.</exception>
    Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken);
}
