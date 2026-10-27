using System.Text.Json;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;

namespace Spondere.Nodes;

/// <summary>Reads the run's Event Stream and hands the matching events to its subclass.</summary>
/// <remarks>
/// Holds the mechanism every tape-reading node shares: capability lookup, the read, content resolution, and the
/// payload field readers. A subclass supplies two policies: which events to read, and what to build from them.
/// The base names no product and no output port, so a subclass that produces something other than a context
/// window inherits the same read.
/// The read is unfiltered in time: the stream is read from its start every call, and the filter narrows it by
/// event type only.
/// </remarks>
public abstract class EventStreamReaderNode : INode
{
    /// <summary>The node's descriptor.</summary>
    /// <value>Supplied by the subclass. Never null.</value>
    public abstract NodeDescriptor Descriptor { get; }

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Null unless the subclass declares defaults.</value>
    public virtual NodeDefaults? Defaults => null;

    /// <summary>Reads the stream and produces the node's result.</summary>
    /// <remarks>
    /// The node reads its own stream through the stream-access capability. A subclass that declares no other
    /// capability still declares this one, because the read is what the base does.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the capabilities granted to the run.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A completed result carrying the subclass's product, or a failed result when the stream-access capability is not granted or the subclass cannot read its inputs.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled during the read.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        IEventStreamAccess? access = context.GetCapability<IEventStreamAccess>();
        if (access is null)
            return NodeResult.Fail("Stream-access capability not available.");

        if (TryBuildReadFilter(context, out EventFilter filter) is { } fail)
            return fail;

        IReadOnlyList<EventEnvelope> events = await access.ReadEventsAsync(
            access.StreamId, filter, 0, cancellationToken);

        return await BuildResultAsync(context, events, access, cancellationToken);
    }

    /// <summary>Supplies the policy for which events the node reads.</summary>
    /// <remarks>The subclass reads its own config from the context. The filter narrows by event type only; any finer discrimination belongs in the scan the subclass builds its result with.</remarks>
    /// <param name="context">The node's execution context.</param>
    /// <param name="filter">The event filter to read with. Set on success; null when the subclass cannot read its inputs.</param>
    /// <returns>Null when the filter is populated, or a failed result when the subclass cannot read its inputs.</returns>
    protected abstract NodeResult? TryBuildReadFilter(INodeContext context, out EventFilter filter);

    /// <summary>Supplies the policy for turning the read events into the node's result.</summary>
    /// <remarks>
    /// The subclass owns its product and its output ports. The events arrive in append order, already narrowed
    /// by the filter, and the subclass resolves any content it needs through the access it was read with.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the config the subclass builds its result from.</param>
    /// <param name="events">The events the filter matched, in append order.</param>
    /// <param name="access">The stream access capability the node read with.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The node's result. Never null.</returns>
    protected abstract Task<NodeResult> BuildResultAsync(
        INodeContext context,
        IReadOnlyList<EventEnvelope> events,
        IEventStreamAccess access,
        CancellationToken cancellationToken);

    /// <summary>Reads one string field off an event's payload.</summary>
    /// <remarks>
    /// Payload fields are opaque to the engine and reach a node as deserialized JSON, so a field is read off the
    /// payload object by name. A field of any other shape, an absent field, and a payload that is not an object
    /// all read as null.
    /// </remarks>
    /// <param name="envelope">The event to read.</param>
    /// <param name="fieldName">The payload field to read, from <see cref="EventDataFields"/>.</param>
    /// <returns>The field's value, or null when the payload carries no string under the field name.</returns>
    protected static string? ReadEnvelopeDataField(EventEnvelope envelope, string fieldName) =>
        envelope.Data is JsonElement { ValueKind: JsonValueKind.Object } data
            && data.TryGetProperty(fieldName, out JsonElement element)
            && element.ValueKind == JsonValueKind.String
                ? element.GetString()
                : null;

    /// <summary>Reads the content reference off an event's payload.</summary>
    /// <param name="envelope">The event to read.</param>
    /// <param name="contentRef">The event's content reference. Empty when the event carries no content.</param>
    /// <returns>True when the event carries a non-empty content reference; false otherwise.</returns>
    protected static bool TryGetContentRef(EventEnvelope envelope, out string contentRef)
    {
        contentRef = ReadEnvelopeDataField(envelope, EventDataFields.ContentRef) ?? string.Empty;
        return contentRef.Length > 0;
    }
}
