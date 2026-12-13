using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;

namespace Spondere.Client.Engine.Runtime;

/// <inheritdoc/>
internal sealed record NodeContext : INodeContext
{
    /// <inheritdoc/>
    public string NodeId { get; }

    /// <inheritdoc/>
    public Guid RunId { get; }

    /// <inheritdoc/>
    public string StreamId { get; }

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, IReadOnlyList<object?>> Inputs { get; }

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object> ValueFields { get; }

    /// <inheritdoc/>
    public object? TriggerPayload { get; }

    /// <inheritdoc/>
    public string? TriggerKey { get; }

    /// <inheritdoc/>
    public IReadOnlyList<LoopContextEntry>? LoopContext { get; }

    /// <inheritdoc/>
    public IEventEmitter EventEmitter { get; }

    private readonly IReadOnlyDictionary<Type, object> _capabilities;

    /// <summary>Creates a node context.</summary>
    /// <param name="nodeId">Id of the node being executed.</param>
    /// <param name="runId">Id of the run the node executes in.</param>
    /// <param name="streamId">The ID of the stream the node is running in</param>
    /// <param name="inputs">Inputs keyed by port name.</param>
    /// <param name="valueFields">Value fields keyed by field name.</param>
    /// <param name="triggerPayload">Payload that triggered the node, or null.</param>
    /// <param name="triggerKey">Semantic key of the trigger activation, or null.</param>
    /// <param name="loopContext">Loop context the node executes in, or null outside every loop.</param>
    /// <param name="eventEmitter">Emitter for the run's stream.</param>
    /// <param name="capabilities">Granted capabilities, keyed by interface.</param>
    public NodeContext(
        string nodeId,
        Guid runId,
        string streamId,
        IReadOnlyDictionary<string, IReadOnlyList<object?>> inputs,
        IReadOnlyDictionary<string, object> valueFields,
        object? triggerPayload,
        string? triggerKey,
        IReadOnlyList<LoopContextEntry>? loopContext,
        IEventEmitter eventEmitter,
        IReadOnlyDictionary<Type, object> capabilities)
    {
        NodeId = nodeId;
        RunId = runId;
        StreamId = streamId;
        Inputs = inputs;
        ValueFields = valueFields;
        TriggerPayload = triggerPayload;
        TriggerKey = triggerKey;
        LoopContext = loopContext;
        EventEmitter = eventEmitter;
        _capabilities = capabilities;
    }

    /// <inheritdoc/>
    public T? GetCapability<T>() where T : class =>
        _capabilities.TryGetValue(typeof(T), out object? capability) ? (T)capability : null;
}
