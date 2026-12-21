using System.Globalization;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;
using Spondere.Nodes.ContextWindow.Helpers;
using Spondere.Nodes.StreamOperations;

namespace Spondere.Nodes.ContextWindow;

/// <summary>Checks the merged supersede directive, removes the current run's events marked for cleanup, and writes one supersede event.</summary>
/// <remarks>
/// The walk applies what it is given without judging it. This node is the one place that judges. An entry it
/// cannot validate is moved to the event's errors list; the rest are applied.
/// The directive's clean references are matched against the events the current run wrote; the matches ride in the
/// event's cleanups. Events from other runs never match.
/// Every wired directive source must deliver before the node fires. A source that delivers on only some passes
/// needs its own instance of this node.
/// An empty merged directive (no operations and no errors) is thrown away without a trace; <c>superseded</c> is
/// false and the condition is not consulted.
/// If the wired <see cref="Condition"/> delivers false, the directive is thrown away: nothing is applied and the
/// window stays as it is. <see cref="WriteRefusal"/> (default true) decides whether the tape records the refusal
/// as an errors-only event. <c>superseded</c> is false either way and no activation is delivered.
/// An unwired condition behaves as if it delivered true.
/// </remarks>
public sealed class SupersedeNode : EventStreamReaderNode
{
    /// <summary>The input port carrying the directives to merge and apply.</summary>
    /// <remarks>Converges under And semantics: every wired source must deliver before the node fires. For a source that sends only on some passes, give it its own instance of this node.</remarks>
    public static readonly InputPort<SupersedeTargetingDirective> Directive = new("directive",
        required: false,
        convergence: ConvergenceSemantics.And,
        tooltip: "The supersede directives to merge and apply, one per wired source. If the delivered or merged directive is empty, nothing is written and the `superseded` port delivers false. Every wired source must deliver before the node fires. Wire only sources that deliver on every pass, or give conditional sources their own supersede node");

    /// <summary>The input port carrying the condition that decides whether the directive is applied.</summary>
    /// <remarks>
    /// Defaults to true. Leave it unwired and the node applies the directive whenever it fires. Wire any bool
    /// here — for example the pass LlmNode's has_content, or a condition composed from several bools upstream.
    /// When the wired value is false, the directive is thrown away: the window keeps the targeted items, and the
    /// only possible trace is the refusal event controlled by <see cref="WriteRefusal"/>.
    /// </remarks>
    public static readonly InputPort<BoolFlag> Condition = new("condition",
        required: false,
        tooltip: "Decides whether the directive is applied. Defaults to true. When wired and false, the directive is thrown away. wire the pass LlmNode's has_content, or a condition from upstream");

    /// <summary>The input port carrying whether a refused directive is recorded on the tape.</summary>
    /// <remarks>
    /// Defaults to true. When the condition is false and this is true, the node writes an errors-only
    /// ContentSuperseded event that carries the refusal and no operations, so the refusal stays visible on
    /// the tape. When this is false, the refusal writes nothing. Either way <c>superseded</c> is delivered as
    /// false and no activation is delivered.
    /// </remarks>
    public static readonly InputPort<BoolFlag> WriteRefusal = new("write_refusal",
        required: false,
        tooltip: "When the condition is false, write an errors-only refusal event to the tape (default). When false, a refusal writes nothing. superseded is delivered false either way");

    /// <summary>The output port carrying the activation that fires after the supersede event is written.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationOut = new("activation",
        tooltip: "The activation emitted after the supersede event is written. Not delivered when nothing was written");

    /// <summary>The output port carrying whether the supersede event was written.</summary>
    public static readonly OutputPort<BoolFlag> Superseded = new("superseded",
        tooltip: "True when the supersede event was written, false when the node fired without writing. Delivered on every fire");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>The condition defaults to true and the refusal write defaults to true.</value>
    public override NodeDefaults? Defaults { get; } = NodeDefaults.Create()
        .SetDefault(Condition, new BoolFlag { Value = true })
        .SetDefault(WriteRefusal, new BoolFlag { Value = true })
        .Build();

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares three input ports, two output ports, the stream-access capability, and the supersede event on its surface. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Window",
        Description: "Applies the merged supersede directive and writes one supersede event. When the condition is false, the directive is dropped; the refusal is recorded unless write_refusal is false.",
        InputPorts: [Condition.ToDescriptor(), WriteRefusal.ToDescriptor(), Directive.ToDescriptor()],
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

    /// <summary>Merges the directives, gates on the condition, and writes the ContentSuperseded event.</summary>
    /// <remarks>
    /// Steps:
    /// <list type="number">
    /// <item>Read the wired directives and the condition (default true).</item>
    /// <item>Merge the directives (<see cref="DirectiveMerge.Merge"/>, in wiring order).</item>
    /// <item>Empty fold: no replacements, removals, part removals, cleanup references, or errors. No event is written; <c>superseded</c> is false. The gate is not consulted.</item>
    /// <item>Gate: a <see cref="Condition"/> that is false applies nothing and delivers <c>superseded</c> false with no activation. When <see cref="WriteRefusal"/> is true (default), an errors-only event is recorded; otherwise nothing is written.</item>
    /// <item>Otherwise: validate (never rejects; failures ride errors), resolve the cleanup references against the current run, write one <see cref="SemanticEventTypes.ContentSuperseded"/> event, deliver the activation and <c>superseded</c> true.</item>
    /// </list>
    /// A fold with errors but no operations still writes the errors-only event.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the directives, the flags, and the run's identity.</param>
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
            .GetFirst(Condition, out BoolFlag condition)
            .GetFirst(WriteRefusal, out BoolFlag writeRefusal);

        if (inputReader.Fail is { } fail)
            return fail;

        SupersedeTargetingDirective merged = DirectiveMerge.Merge(directives);

        if (IsEmpty(merged))
            return NodeResult.SetOutputPort(Superseded, new BoolFlag { Value = false }).Complete();

        if (!condition.Value)
        {
            if (writeRefusal.Value)
                await EmitAsync(context, RefusalData, cancellationToken);
            return NodeResult.SetOutputPort(Superseded, new BoolFlag { Value = false }).Complete();
        }

        SupersedeTargetingDirective validated = ValidateDirective(merged);
        IReadOnlyList<int> cleanupSeqs = FindCleanupSeqs(events, context.RunId, validated.CleanRefs);
        await EmitAsync(context, BuildEventData(validated, cleanupSeqs), cancellationToken);

        return NodeResult.SetOutputPort(ActivationOut, new ActivationSignal())
            .Set(Superseded, new BoolFlag { Value = true })
            .Complete();
    }

    /// <summary>The errors-only payload written when the condition is false and <see cref="WriteRefusal"/> is true.</summary>
    private static readonly ContentSupersededData RefusalData = new()
    {
        Replacements = [],
        Removals = [],
        PartRemovals = [],
        Cleanups = [],
        Errors = [new SupersedeError("(condition)", "the condition evaluated to false; nothing was superseded")]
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
