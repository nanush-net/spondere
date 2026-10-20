using System.Text.Json;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

/// <summary>Reads the Event Stream and produces the Llm Context window.</summary>
/// <remarks>
/// The base extractor holds the shared mechanism: capability lookup, the read, content resolution, run
/// grouping, sequence ordering, and loop flattening. It reads the run's Event Stream through the
/// stream-access capability and resolves each content-bearing event's payload.
/// A subclass supplies two policies: which events to read, and how one resolved event becomes one context
/// item. The base stays neutral about item types; it never interprets a "thinking" or "tool_call" item.
/// </remarks>
public abstract class ExtractorBaseNode : INode
{
    /// <summary>The output port carrying the produced context window.</summary>
    public static readonly OutputPort<LlmContext> Context = new("context");

    /// <summary>The node's descriptor.</summary>
    /// <value>Supplied by the subclass. Never null.</value>
    public abstract NodeDescriptor Descriptor { get; }

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Null unless the subclass declares defaults.</value>
    public virtual NodeDefaults? Defaults => null;

    /// <summary>Reads the stream and produces the context window.</summary>
    /// <remarks>
    /// Emits no events of its own; the extractor reads the stream and writes only its output port.
    /// </remarks>
    /// <returns>A completed result carrying the context window on <see cref="Context"/>, or a failed result when the stream-access capability is not granted, the subclass cannot read its inputs, or the stream references content that does not resolve.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled during the read. The node is recorded as aborted.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        IEventStreamAccess? access = context.GetCapability<IEventStreamAccess>();
        if (access is null)
            return NodeResult.Fail("Stream-access capability not available.");

        if (TryBuildContextFilter(context, out EventFilter filter) is { } fail)
            return fail;

        IReadOnlyList<EventEnvelope> events = await access.ReadEventsAsync(
            access.StreamId, filter, 0, cancellationToken);

        return await BuildLlmContextAsync(events, access, cancellationToken);
    }

    /// <summary>Supplies the policy for which events the extractor reads.</summary>
    /// <remarks>The subclass reads its own config from the context. The base stays neutral about item types.</remarks>
    /// <param name="filter">The event filter to read with. Set on success; null when the subclass cannot read its inputs.</param>
    /// <returns>Null when the filter is populated, or a failed result when the subclass cannot read its inputs.</returns>
    protected abstract NodeResult? TryBuildContextFilter(INodeContext context, out EventFilter filter);

    /// <summary>Supplies the policy for turning one resolved event into one context item.</summary>
    /// <remarks>
    /// The subclass owns the item type and the text or binary interpretation of the payload. The base holds
    /// no item-type knowledge.
    /// </remarks>
    /// <param name="envelope">The event to map.</param>
    /// <param name="contentRef">The content reference the event's payload was resolved from.</param>
    /// <param name="content">The resolved content bytes.</param>
    /// <returns>The context item, or null when the event carries no relevant content.</returns>
    protected abstract LlmContextItem? MapItem(EventEnvelope envelope, string contentRef, ReadOnlyMemory<byte> content);

    /// <summary>Resolves each content-bearing event's payload and groups the events into runs.</summary>
    /// <remarks>
    /// One run per run id, with items ordered by sequence. Runs keep first-appearance order, and a run with
    /// no mapped item is dropped.
    /// A content reference that does not resolve is a defect: content is content-addressed and append-only,
    /// so a dangling reference means the store lost content. The node fails rather than skipping it.
    /// </remarks>
    /// <returns>A completed result carrying the context window, or a failed result naming the content reference that did not resolve.</returns>
    private async Task<NodeResult> BuildLlmContextAsync(
        IReadOnlyList<EventEnvelope> events,
        IEventStreamAccess access,
        CancellationToken cancellationToken)
    {
        List<LlmContextRun> runs = [];

        foreach (IGrouping<Guid?, EventEnvelope> group in events.GroupBy(e => e.RunId))
        {
            List<LlmContextItem> items = [];

            foreach (EventEnvelope envelope in group.OrderBy(e => e.Seq ?? 0))
            {
                if (!TryGetContentRef(envelope, out string contentRef))
                    continue;

                ReadOnlyMemory<byte>? content = await access.GetContentAsync(contentRef, cancellationToken);
                if (content is null)
                    return NodeResult.Fail(
                        $"Content '{contentRef}' not found; the Event Stream references a dangling content_ref.");

                LlmContextItem? item = MapItem(envelope, contentRef, content.Value);
                if (item is not null)
                    items.Add(item);
            }

            if (items.Count == 0)
                continue;

            runs.Add(new LlmContextRun
            {
                RunId = group.Key?.ToString() ?? string.Empty,
                StartSeq = items[0].Seq,
                Items = items
            });
        }

        return NodeResult.SetOutputPort(Context, new LlmContext { Runs = runs }).Complete();
    }

    /// <summary>Reads the content reference off an event's payload.</summary>
    /// <remarks>The extractor builds items only for content-bearing events.</remarks>
    /// <param name="envelope">The event to read.</param>
    /// <param name="contentRef">The event's content reference. Empty when the event carries no content.</param>
    /// <returns>True when the event carries a content reference; false otherwise.</returns>
    protected static bool TryGetContentRef(EventEnvelope envelope, out string contentRef)
    {
        contentRef = string.Empty;

        if (envelope.Data is not JsonElement data || data.ValueKind != JsonValueKind.Object)
            return false;

        if (!data.TryGetProperty(EventDataFields.ContentRef, out JsonElement element)
            || element.ValueKind != JsonValueKind.String)
            return false;

        contentRef = element.GetString() ?? string.Empty;
        return contentRef.Length > 0;
    }

    /// <summary>Reads the trigger key off an event's payload.</summary>
    /// <remarks>A non-trigger event, or a trigger fired without a control, carries no key.</remarks>
    /// <param name="envelope">The event to read.</param>
    /// <returns>The trigger key, or null when the event carries none.</returns>
    protected static string? ReadTriggerKey(EventEnvelope envelope) =>
        envelope.Data is JsonElement { ValueKind: JsonValueKind.Object } data
            && data.TryGetProperty(EventDataFields.TriggerKey, out JsonElement key)
            && key.ValueKind == JsonValueKind.String
                ? key.GetString()
                : null;

    /// <summary>Reads the innermost iteration from an event's nested loop context.</summary>
    /// <remarks>An item flattens to a single iteration, the last one entered. Inert for alpha - loops do not exist.</remarks>
    /// <param name="loopContext">The event's nested loop context, or null.</param>
    /// <returns>The innermost iteration number, or null outside a loop.</returns>
    protected static int? InnermostIteration(IReadOnlyList<LoopContextEntry>? loopContext)
    {
        if (loopContext is null || loopContext.Count == 0)
            return null;

        return loopContext[^1].Iteration;
    }
}
