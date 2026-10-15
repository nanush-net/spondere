using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

// Base extractor. Reads the run's Event Stream through the
// stream-access capability, resolves each content-bearing event's
// payload, and produces an LlmContext. Holds the generic mechanism - capability
// lookup, the read, content resolution, run grouping, seq ordering, loop
// flattening. A subclass supplies two policies: which events to read, and how
// one resolved event becomes one context item. The base stays neutral about item
// types - it never knows what a "thinking" or "tool_call" item is.
public abstract class ExtractorBaseNode : INode
{
    public static readonly OutputPort<LlmContext> Context = new("context");

    public abstract NodeDescriptor Descriptor { get; }

    public virtual NodeDefaults? Defaults => null;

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

    // Policy: which events to read from the Event Stream. The subclass reads its
    // own config here (inclusion flags); the base stays neutral about item types.
    // Null on success (filter populated); a NodeResult.Fail when the subclass
    // cannot read its inputs.
    protected abstract NodeResult? TryBuildContextFilter(INodeContext context, out EventFilter filter);

    // Policy: one resolved event -> one context item, or null when the event
    // carries no relevant content. The subclass owns the item type and the
    // text/binary interpretation of the payload. No item-type knowledge in the base.
    protected abstract LlmContextItem? MapItem(EventEnvelope envelope, string contentRef, ReadOnlyMemory<byte> content);

    // Resolves each content-bearing event's payload and groups the events into
    // runs: one run per RunId, items ordered by seq. Runs keep first-appearance
    // order; a run with no mapped items is dropped. A content_ref that does not
    // resolve is a defect - content is content-addressed and append-only, so a
    // dangling ref means the store lost content (guidelines section 3: fail loud).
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

    // Reads the content_ref off an event's data. False when the event carries no
    // content - the extractor builds items only for content-bearing events.
    protected static bool TryGetContentRef(EventEnvelope envelope, out string contentRef)
    {
        contentRef = string.Empty;

        if (envelope.Data is not System.Text.Json.JsonElement data || data.ValueKind != System.Text.Json.JsonValueKind.Object)
            return false;

        if (!data.TryGetProperty("content_ref", out System.Text.Json.JsonElement element)
            || element.ValueKind != System.Text.Json.JsonValueKind.String)
            return false;

        contentRef = element.GetString() ?? string.Empty;
        return contentRef.Length > 0;
    }

    // The innermost iteration of the envelope's nested loop context, or null. The
    // envelope nests loops; an item flattens to a single iteration (the last
    // entered). Inert for alpha - loops do not exist.
    protected static int? InnermostIteration(IReadOnlyList<LoopContextEntry>? loopContext)
    {
        if (loopContext is null || loopContext.Count == 0)
            return null;

        return loopContext[^1].Iteration;
    }
}
