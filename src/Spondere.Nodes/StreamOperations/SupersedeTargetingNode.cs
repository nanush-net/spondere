using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Triggers;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Determines which live seqs to supersede to reach a target context size.</summary>
/// <remarks>
/// Runs before the extractor in the compaction flow, so it cannot reuse the extractor's output;
/// it does a lightweight forward walk of its own over the tape - seq only, no content resolution, no working
/// items. The walk tracks which seqs are live given the content-bearing events and the ContentSuperseded events
/// already on the tape.
/// Reads the most recent <see cref="SemanticEventTypes.InferenceCompleted"/> for the window's <c>input_tokens</c>
/// and the <see cref="TargetTokens"/> port for the desired size after compaction. The fraction of the window to
/// replace is <c>(input_tokens - target_tokens) / input_tokens</c>, clamped to [0, 1]; the oldest live seqs covering
/// that fraction of the live set are targeted. The approximation treats seq count as a proxy for token
/// distribution; compaction is self-correcting across runs when the window is still over budget.
/// The directive it outputs carries a null content reference on its replacement entry; the directive assembler
/// fills it from the summary inference result.
/// The activation port carries activation only; the node ignores its content, matching the extractor.
/// </remarks>
public sealed class SupersedeTargetingNode : EventStreamReaderNode
{
    /// <summary>The input port that activates the node.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        tooltip: "The activation that starts the read of the Event Stream");

    /// <summary>The input port carrying the desired context size after compaction, in tokens.</summary>
    public static readonly InputPort<IntValue> TargetTokens = new("target_tokens",
        tooltip: "The desired context size in tokens after compaction");

    /// <summary>The output port carrying the targeting directive.</summary>
    public static readonly OutputPort<SupersedeTargetingDirective> Directive = new("directive",
        tooltip: "The targeting directive containing the instructions of what to remove and what to replace");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares two input ports, one output port, and the stream-access capability. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Stream Operations",
        Description: "Determines which live content to supersede.",
        InputPorts: [Activation.ToDescriptor(), TargetTokens.ToDescriptor()],
        OutputPorts: [Directive.ToDescriptor()],
        Capabilities: Capability.Use<IEventStreamAccess>());

    /// <summary>The content-bearing event types the live set counts, in no particular order.</summary>
    private static readonly HashSet<string> ContentBearingTypes =
    [
        SemanticEventTypes.TriggerInputReceived,
        SemanticEventTypes.InferenceContent,
        SemanticEventTypes.InferencePartial,
        SemanticEventTypes.ThinkingContent,
        SemanticEventTypes.ThinkingPartial,
        SemanticEventTypes.ToolCallRequested,
        SemanticEventTypes.ToolCallCompleted
    ];

    /// <summary>Selects every event the lightweight walk needs.</summary>
    /// <remarks>
    /// All content-bearing event types plus ContentSuperseded and InferenceCompleted. No inclusion flags: the
    /// live set is a property of the tape, not of what a viewer wants to see, so the walk counts seqs the
    /// extractor would be told to skip. InferenceCompleted feeds the input_tokens read; it maps to no live seq.
    /// </remarks>
    /// <param name="context">The node's execution context.</param>
    /// <param name="filter">The populated filter.</param>
    /// <returns>Null when the filter is populated.</returns>
    protected override NodeResult? TryBuildReadFilter(INodeContext context, out EventFilter filter)
    {
        filter = new EventFilter
        {
            EventTypes = [.. ContentBearingTypes, SemanticEventTypes.ContentSuperseded, SemanticEventTypes.InferenceCompleted]
        };
        return null;
    }

    /// <summary>Walks the events, computes the cutoff, and builds the directive.</summary>
    /// <remarks>
    /// Steps: read the target from the <see cref="TargetTokens"/> port; take the most recent InferenceCompleted
    /// by seq order and read its <c>input_tokens</c>; fail when there is none or it carries no <c>input_tokens</c>;
    /// compute the live seqs with <see cref="ComputeLiveSeqs"/>; when <c>input_tokens</c> is at or below the target,
    /// emit an empty directive; otherwise target the oldest live seqs covering the removal fraction and emit a
    /// directive with one replacement entry whose targets are those seqs in compact range format and whose
    /// content reference is null. Fewer live seqs than the cutoff targets them all.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the target token count.</param>
    /// <param name="events">The events the filter matched, in append order.</param>
    /// <param name="access">The stream access the node read with. Unused: the walk resolves no content.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A completed result carrying the directive, or a failed result when the target input cannot be read or no InferenceCompleted with a usable input_tokens is on the tape.</returns>
    protected override Task<NodeResult> BuildResultAsync(
        INodeContext context,
        IReadOnlyList<EventEnvelope> events,
        IEventStreamAccess access,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(TargetTokens, out IntValue target);

        if (inputReader.Fail is { } fail)
            return Task.FromResult(fail);

        EventEnvelope? lastCompleted = null;
        foreach (EventEnvelope envelope in events)
        {
            if (envelope.Type == SemanticEventTypes.InferenceCompleted)
                lastCompleted = envelope;
        }

        if (lastCompleted is null)
            return Task.FromResult(NodeResult.Fail("No InferenceCompleted events on the tape; cannot determine context window size."));

        long? inputTokens = InferenceUsage.ReadInputTokens(lastCompleted);
        if (inputTokens is null)
            return Task.FromResult(NodeResult.Fail("No input_tokens on the most recent InferenceCompleted; cannot compute compaction range."));

        HashSet<int> liveSeqs = ComputeLiveSeqs(events);
        return Task.FromResult(NodeResult.SetOutputPort(Directive, BuildDirective(liveSeqs, inputTokens.Value, target.Value)).Complete());
    }

    /// <summary>Builds the directive for the given live set and budget.</summary>
    /// <remarks>
    /// When the window is at or under the target, or the live set is empty, the directive carries no operations:
    /// compaction has nothing to target. Otherwise the oldest live seqs covering the removal fraction are
    /// targeted, oldest first, as one replacement with a null content reference for the assembler to fill.
    /// </remarks>
    /// <param name="liveSeqs">The live seqs.</param>
    /// <param name="inputTokens">The most recent InferenceCompleted's input_tokens.</param>
    /// <param name="targetTokens">The desired context size after compaction.</param>
    /// <returns>The directive to emit.</returns>
    private static SupersedeTargetingDirective BuildDirective(HashSet<int> liveSeqs, long inputTokens, int targetTokens)
    {
        List<int> ordered = [.. liveSeqs.OrderBy(seq => seq)];
        if (ordered.Count == 0 || inputTokens <= targetTokens)
            return EmptyDirective();

        double fraction = Math.Clamp((inputTokens - targetTokens) / (double)inputTokens, 0.0, 1.0);
        int cutoff = Math.Min((int)Math.Ceiling(fraction * ordered.Count), ordered.Count);

        string targets = SeqRange.Format(ordered.Take(cutoff));
        return new SupersedeTargetingDirective
        {
            Replacements = [new SupersedeReplacement(targets, null)],
            Removals = [],
            CleanRefs = [],
            Errors = []
        };
    }

    /// <summary>The directive for a window that needs no compaction: no operations, no errors.</summary>
    private static SupersedeTargetingDirective EmptyDirective() => new()
    {
        Replacements = [],
        Removals = [],
        CleanRefs = [],
        Errors = []
    };

    /// <summary>Computes the live seq set with a lightweight forward walk.</summary>
    /// <remarks>
    /// No content resolution and no working items. Seq-only: each content-bearing event adds its seq; each
    /// ContentSuperseded event applies removals, cleanups, then replacements against the set as left by the
    /// operations before it — removals and cleanups drop seqs, a replacement drops its target range's seqs and
    /// adds the range's tail seq.
    /// The ranges on a ContentSuperseded event are written by deterministic code after validation at the
    /// SupersedeEmitNode, so a malformed operation cannot reach the walk in practice; if one does, it is
    /// skipped and the walk continues. A running agent must not fail because of a corrupt tape record.
    /// </remarks>
    /// <param name="events">The events the filter matched, in append order.</param>
    /// <returns>The live seqs, unordered.</returns>
    private static HashSet<int> ComputeLiveSeqs(IReadOnlyList<EventEnvelope> events)
    {
        HashSet<int> live = [];
        foreach (EventEnvelope envelope in events)
        {
            if (envelope.Type == SemanticEventTypes.ContentSuperseded)
            {
                ApplySupersede(live, envelope);
                continue;
            }

            if (ContentBearingTypes.Contains(envelope.Type) && envelope.Seq is long seq)
                live.Add((int)seq);
        }

        return live;
    }

    /// <summary>Applies one ContentSuperseded event to the live set: removals, then cleanups, then replacements.</summary>
    /// <remarks>The operations apply against the set as left by the operations before them, mirroring the extractor's walk. A replacement removes its target range and adds the range's tail seq. An operation that cannot be parsed is skipped; the live set stands.</remarks>
    /// <param name="live">The live seq set, mutated in place.</param>
    /// <param name="envelope">The ContentSuperseded event to apply.</param>
    private static void ApplySupersede(HashSet<int> live, EventEnvelope envelope)
    {
        ContentSupersededData? data = SupersedeWalk.ReadContentSuperseded(envelope);
        if (data is null)
            return;

        foreach (string compact in data.Removals.Concat(data.Cleanups))
            foreach (int seq in ParseOrEmpty(compact))
                live.Remove(seq);

        foreach (SupersedeReplacement replacement in data.Replacements)
        {
            List<int> targets = ParseOrEmpty(replacement.Targets);
            if (targets.Count == 0)
                continue;

            foreach (int seq in targets)
                live.Remove(seq);
            live.Add(targets.Max());
        }
    }

    /// <summary>Parses a compact range, returning an empty list when it does not parse.</summary>
    /// <remarks>The targeting walk tolerates a malformed range — the operation it came from is dropped. Ranges on the tape are produced by the emit node after validation, so an unparseable one indicates a corrupt record, not a planning decision.</remarks>
    /// <param name="compact">The compact range string to parse.</param>
    /// <returns>The parsed seqs, or an empty list when the string does not parse.</returns>
    private static List<int> ParseOrEmpty(string compact)
    {
        try
        {
            return SeqRange.Parse(compact).ToList();
        }
        catch (FormatException)
        {
            return [];
        }
    }
}
