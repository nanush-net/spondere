using System.Globalization;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Validates a complete supersede directive, self-cleans the run's own events, and writes the supersede event.</summary>
/// <remarks>
/// The extractor walk stays dumb; validation happens here, once. Every problem found moves to the event's
/// errors list; nothing is rejected.
/// Self-cleaning. The directive's clean references are matched against the events the current run wrote; the
/// matching seqs ride in the event's cleanups. Events of other runs are never matched.
/// </remarks>
public sealed class SupersedeEmitNode : EventStreamReaderNode
{
    /// <summary>The input port carrying the complete directive to validate and emit.</summary>
    /// <remarks>Converges under first-wins semantics: when both a truncation directive and a compaction directive are wired to the same instance, the first to arrive is emitted. Each emit node instance has one source in practice.</remarks>
    public static readonly InputPort<SupersedeTargetingDirective> Directive = new("directive",
        convergence: ConvergenceSemantics.Or,
        tooltip: "The supersede directive that needs to be validated and written as one ContentSuperseded event");

    /// <summary>The output port carrying the activation that fires after the supersede event is written.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationOut = new("activation",
        tooltip: "The activation emitted after the supersede event is written");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public override NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one activation output port, the stream-access capability, and the supersede event on its surface. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Stream Operations",
        Description: "Validates a complete supersede directive and writes the supersede event.",
        InputPorts: [Directive.ToDescriptor()],
        OutputPorts: [ActivationOut.ToDescriptor()],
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

    /// <summary>Validates the directive, self-cleans, writes the ContentSuperseded event, and emits the activation.</summary>
    /// <param name="context">The node's execution context. Carries the directive and the run's identity.</param>
    /// <param name="events">The events on the tape, in append order.</param>
    /// <param name="access">The stream access the node read with. Unused: the self-clean reads only what the events carry.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the activation, or a failed result when the directive input is missing.</returns>
    protected override async Task<NodeResult> BuildResultAsync(
        INodeContext context,
        IReadOnlyList<EventEnvelope> events,
        IEventStreamAccess access,
        CancellationToken cancellationToken)
    {
        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Directive, out SupersedeTargetingDirective directive);

        if (inputReader.Fail is { } fail)
            return fail;

        SupersedeTargetingDirective validated = ValidateDirective(directive);
        IReadOnlyList<int> cleanupSeqs = FindCleanupSeqs(events, context.RunId, validated.CleanRefs);
        ContentSupersededData data = BuildEventData(validated, cleanupSeqs);

        await context.EventEmitter.EmitAsync(SemanticEventTypes.ContentSuperseded, data, null, cancellationToken);

        return NodeResult.SetOutputPort(ActivationOut, new ActivationSignal()).Complete();
    }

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
    /// <remarks>Removals are compact range strings already; cleanups are one range string, omitted when empty. Part-removals pass through untouched — the emit node has no walk state and validates them nowhere; the walk reports unresolvable ones at application time.</remarks>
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
