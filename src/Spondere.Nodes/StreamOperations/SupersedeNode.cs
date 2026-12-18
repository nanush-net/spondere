using System.Globalization;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Validates the merged supersede directive, self-cleans the run's events, and writes the supersede event.</summary>
/// <remarks>
/// The walk stays dumb; validation happens here, once. Invalid entries move to the event's errors list; nothing is rejected.
/// Self-cleaning. The directive's clean references are matched against the events the current run wrote; the matches ride in the event's cleanups. Events of other runs never match.
/// Every wired directive source must deliver before the node fires. Sources that send on some passes only need their own instance.
/// An empty merged directive (no operations and no errors) writes no event and is not gated; <c>superseded</c> is false.
/// A wired <see cref="InferenceResult"/> gates a non-empty directive: a result with no content applies nothing and the refusal is recorded on the tape.
/// </remarks>
public sealed class SupersedeNode : EventStreamReaderNode
{
    /// <summary>The input port carrying the directives to merge and apply.</summary>
    /// <remarks>Converges under And semantics: every wired source must deliver before the node fires. For a source that sends only on some passes, give it its own instance of this node.</remarks>
    public static readonly InputPort<SupersedeTargetingDirective> Directive = new("directive",
        required: false,
        convergence: ConvergenceSemantics.And,
        tooltip: "The supersede directives to merge and apply, one per wired source. Every wired source must deliver before the node fires. Wire only sources that deliver on every pass, or give conditional sources their own supersede node");

    /// <summary>The input port carrying the inference result of the pass, when this supersede rides one.</summary>
    /// <remarks>Wired, the node waits for the result and refuses to write when it carries no content. Unwired, the node writes whenever its directives arrive.</remarks>
    public static readonly InputPort<InferenceResult> InferenceResult = new("inference_result",
        required: false,
        tooltip: "(optional) The inference result of for a compaction pass. When wired - nothing is written unless the result carries content.");

    /// <summary>The output port carrying the activation that fires after the supersede event is written.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationOut = new("activation",
        tooltip: "The activation emitted after the supersede event is written. Not delivered when nothing was written");

    /// <summary>The output port carrying whether the supersede event was written.</summary>
    public static readonly OutputPort<BoolFlag> Superseded = new("superseded",
        tooltip: "True when the supersede event was written, false when the node fired without writing. Delivered on every fire");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public override NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares two input ports, two output ports, the stream-access capability, and the supersede event on its surface. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Merges the wired directives, validates them, self-cleans the run's events, and writes one supersede event. When an inference result is wired, nothing is written unless the result carries content.",
        InputPorts: [InferenceResult.ToDescriptor(), Directive.ToDescriptor()],
        OutputPorts: [ActivationOut.ToDescriptor(), Superseded.ToDescriptor()],
        Capabilities: Capability.Use<IEventStreamAccess>(),
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ContentSuperseded)]);

    /// <summary>Selects every event.</summary>
    /// <remarks>The self-clean scans content references, which ride events of any type.</remarks>
    /// <param name="context">The node's execution context.</param>
    /// <param name="filter">The populated filter.</param>
    /// <returns>Null; the filter matches every event.</returns>
    protected override NodeResult? TryBuildReadFilter(INodeContext context, out EventFilter filter)
    {
        filter = new EventFilter();
        return null;
    }

    /// <summary>Merges the directives, gates on the pass result when wired, and writes the ContentSuperseded event.</summary>
    /// <remarks>
    /// Steps:
    /// <list type="number">
    /// <item>Read the wired directives and the optional inference result.</item>
    /// <item>Merge the directives (<see cref="DirectiveMerge.Merge"/>, in wiring order).</item>
    /// <item>Empty fold: no replacements, removals, part removals, cleanup references, or errors. No event is written; <c>superseded</c> is false. The gate is not consulted.</item>
    /// <item>Gate: a wired result with no content part of kind Content writes an errors-only event and nothing else. <c>superseded</c> is false; no activation is delivered.</item>
    /// <item>Otherwise: validate (never rejects; failures ride errors), resolve the cleanup references against the current run, write one <see cref="SemanticEventTypes.ContentSuperseded"/> event, deliver the activation and <c>superseded</c> true.</item>
    /// </list>
    /// A fold with errors but no operations still writes the errors-only event.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the directives, the optional pass result, and the run's identity.</param>
    /// <param name="events">The events on the tape, in append order.</param>
    /// <param name="access">The stream access the node read with. Unused: the self-clean reads only what the events carry.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the activation (only when the event was written) and the superseded flag, or a failed result when an input cannot be read.</returns>
    protected override async Task<NodeResult> BuildResultAsync(
        INodeContext context,
        IReadOnlyList<EventEnvelope> events,
        IEventStreamAccess access,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetAll(Directive, out IReadOnlyList<SupersedeTargetingDirective> directives)
            .GetFirst(InferenceResult, out InferenceResult? inferenceResult);

        if (inputReader.Fail is { } fail)
            return fail;

        SupersedeTargetingDirective merged = DirectiveMerge.Merge(directives);

        if (IsEmpty(merged))
            return NodeResult.SetOutputPort(Superseded, new BoolFlag { Value = false }).Complete();

        if (inferenceResult is not null && !HasContent(inferenceResult))
        {
            await EmitAsync(context, GateFailureData, cancellationToken);
            return NodeResult.SetOutputPort(Superseded, new BoolFlag { Value = false }).Complete();
        }

        SupersedeTargetingDirective validated = ValidateDirective(merged);
        IReadOnlyList<int> cleanupSeqs = FindCleanupSeqs(events, context.RunId, validated.CleanRefs);
        await EmitAsync(context, BuildEventData(validated, cleanupSeqs), cancellationToken);

        return NodeResult.SetOutputPort(ActivationOut, new ActivationSignal())
            .Set(Superseded, new BoolFlag { Value = true })
            .Complete();
    }

    /// <summary>The errors-only payload written when a wired pass result carries no content.</summary>
    private static readonly ContentSupersededData GateFailureData = new()
    {
        Replacements = [],
        Removals = [],
        PartRemovals = [],
        Cleanups = [],
        Errors = [new SupersedeError("(pass)", "the inference result carried no content; nothing was superseded")]
    };

    /// <summary>Whether the directive carries nothing to write: no operations and no errors.</summary>
    /// <param name="directive">The merged directive to inspect.</param>
    /// <returns>True when there is nothing to write.</returns>
    private static bool IsEmpty(SupersedeTargetingDirective directive)
        => directive.Replacements.Count == 0
            && directive.Removals.Count == 0
            && directive.PartRemovals.Count == 0
            && directive.CleanRefs.Count == 0
            && directive.Errors.Count == 0;

    /// <summary>Writes the ContentSuperseded event.</summary>
    /// <param name="context">The node's execution context. The source of the emitter.</param>
    /// <param name="data">The payload to write.</param>
    /// <param name="cancellationToken">Cancels the emission.</param>
    /// <returns>A task that completes when the event is appended.</returns>
    private static ValueTask EmitAsync(INodeContext context, ContentSupersededData data, CancellationToken cancellationToken)
        => context.EventEmitter.EmitAsync(SemanticEventTypes.ContentSuperseded, data, null, cancellationToken);

    /// <summary>Whether the result carries at least one content part.</summary>
    /// <remarks>Content means a part of kind <see cref="InferencePartKind.Content"/>. Thinking parts and tool calls do not count as content for the gate.</remarks>
    /// <param name="result">The inference result to inspect.</param>
    /// <returns>True when the result carries at least one content part.</returns>
    private static bool HasContent(InferenceResult result)
        => result.Parts.OfType<InferenceContentPart>().Any(part => part.Kind == InferencePartKind.Content);

    /// <summary>Validates the directive and moves the failures to its errors list.</summary>
    /// <remarks>
    /// The directive arrives complete: replacements carry their content references, removals and clean references
    /// are already formed. Validation never rejects the directive.
    /// <list type="bullet">
    /// <item>A replacement whose targets do not parse moves to errors.</item>
    /// <item>A replacement without a content reference moves to errors.</item>
    /// <item>A removal that does not parse moves to errors.</item>
    /// <item>A removal seq inside a replacement's target range moves to errors with the reason "seq overlaps with replacement range, replacement takes priority".</item>
    /// </list>
    /// The remaining removals are repacked; clean references pass through untouched.
    /// </remarks>
    /// <param name="directive">The directive to validate.</param>
    /// <returns>The validated directive. Never null.</returns>
    private static SupersedeTargetingDirective ValidateDirective(SupersedeTargetingDirective directive)
    {
        List<SupersedeError> errors = [.. directive.Errors];
        List<SupersedeReplacement> replacements = [];
        HashSet<int> replacementSeqs = [];

        foreach (SupersedeReplacement replacement in directive.Replacements)
        {
            if (!TryParseSeqs(replacement.Targets, out List<int> range))
            {
                errors.Add(new SupersedeError(replacement.Targets, "replacement targets do not parse as a seq range"));
                continue;
            }

            if (replacement.ContentRef is null)
            {
                errors.Add(new SupersedeError(replacement.Targets, "replacement carries no content reference"));
                continue;
            }

            replacements.Add(replacement);
            replacementSeqs.UnionWith(range);
        }

        List<string> removals = [];
        foreach (string removal in directive.Removals)
        {
            if (!TryParseSeqs(removal, out List<int> range))
            {
                errors.Add(new SupersedeError(removal, "removal does not parse as a seq range"));
                continue;
            }

            List<int> kept = [];
            foreach (int seq in range)
            {
                if (replacementSeqs.Contains(seq))
                    errors.Add(new SupersedeError(seq.ToString(CultureInfo.InvariantCulture), "seq overlaps with replacement range, replacement takes priority"));
                else
                    kept.Add(seq);
            }

            if (kept.Count > 0)
                removals.Add(SeqRange.Format(kept));
        }

        return directive with { Replacements = replacements, Removals = removals, Errors = errors };
    }

    /// <summary>Finds the seqs of the current run's events whose content references appear in <paramref name="cleanRefs"/>.</summary>
    /// <remarks>An event matches when any of its content entries carries a reference in <paramref name="cleanRefs"/>. The returned seqs are distinct and ascending.</remarks>
    /// <param name="events">The events on the tape, in append order.</param>
    /// <param name="runId">The id of the run whose events self-clean.</param>
    /// <param name="cleanRefs">The content references whose events are to be superseded.</param>
    /// <returns>The matching seqs, distinct and ascending.</returns>
    private static IReadOnlyList<int> FindCleanupSeqs(IReadOnlyList<EventEnvelope> events, Guid runId, IReadOnlyList<string> cleanRefs)
    {
        if (cleanRefs.Count == 0)
            return [];

        HashSet<string> wanted = new(cleanRefs, StringComparer.Ordinal);
        SortedSet<int> seqs = [];

        foreach (EventEnvelope envelope in events)
        {
            if (envelope.RunId != runId)
                continue;

            if (envelope.Seq is not long seq || envelope.ContentInfos is null)
                continue;

            foreach (ContentInfo info in envelope.ContentInfos)
            {
                if (wanted.Contains(info.ContentRef))
                {
                    seqs.Add((int)seq);
                    break;
                }
            }
        }

        return [.. seqs];
    }

    /// <summary>Builds the event payload from the validated directive and the resolved cleanup seqs.</summary>
    /// <remarks>Removals are compact range strings already; cleanups are one range string, omitted when empty. Part-removals pass through untouched — the supersede node has no walk state and validates them nowhere; the walk reports unresolvable ones at application time.</remarks>
    /// <param name="validated">The validated directive.</param>
    /// <param name="cleanupSeqs">The self-clean seqs, distinct and ascending.</param>
    /// <returns>The payload for the ContentSuperseded event.</returns>
    private static ContentSupersededData BuildEventData(SupersedeTargetingDirective validated, IReadOnlyList<int> cleanupSeqs)
        => new()
        {
            Replacements = validated.Replacements,
            Removals = validated.Removals,
            PartRemovals = validated.PartRemovals,
            Cleanups = cleanupSeqs.Count > 0 ? [SeqRange.Format(cleanupSeqs)] : [],
            Errors = validated.Errors
        };

    /// <summary>Parses a compact range string.</summary>
    /// <param name="compact">The compact range string, for example "1-20,35".</param>
    /// <param name="seqs">The parsed seqs, or an empty list when the string does not parse.</param>
    /// <returns>True when the string parses.</returns>
    private static bool TryParseSeqs(string compact, out List<int> seqs)
    {
        try
        {
            seqs = SeqRange.Parse(compact).ToList();
            return true;
        }
        catch (FormatException)
        {
            seqs = [];
            return false;
        }
    }
}
