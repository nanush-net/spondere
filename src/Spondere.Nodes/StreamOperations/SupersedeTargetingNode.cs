using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Determines which live seqs to supersede to reach a target context size.</summary>
/// <remarks>
/// Reads the live item seqs from the context window the compaction extractor produced — items already removed
/// by prior supersede events are absent, so no seq needs re-deriving from the tape. The fraction of the window
/// to replace is <c>(input_tokens - target_tokens) / input_tokens</c>, clamped to [0, 1]; the oldest live seqs
/// covering that fraction of the live set are targeted. The approximation treats seq count as a proxy for token
/// distribution; compaction is self-correcting across runs when the window is still over budget. When
/// <see cref="InputTokens"/> is absent, the window size is estimated from the context items directly.
/// When the window is at or below the target, or holds no live seqs, no directive is emitted and the node
/// completes with no outputs — downstream consumers waiting on the directive stay dormant.
/// The directive it outputs carries a null content reference on its replacement entry; the directive assembler
/// fills it from the summary inference result.
/// The optional <see cref="Activation"/> input gates firing when wired: the node runs only when an activation
/// arrives and its other inputs are satisfied. When unwired, the node fires on its other inputs alone.
/// When it targets at least one seq, it emits <see cref="SemanticEventTypes.ContextSupersedeTargeted"/> with the
/// window size used, the target, and the targeted seqs; a pass that targets nothing emits no event.
/// </remarks>
public sealed class SupersedeTargetingNode : INode
{
    /// <summary>The input port carrying the activation that gates firing, when wired.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        required: false,
        tooltip: "Optional gate. When wired, the node fires only when an activation arrives and its other inputs are satisfied; when unwired, it fires on its other inputs alone");

    /// <summary>The input port carrying the current context window.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        tooltip: "The current context window");

    /// <summary>The input port carrying the provider-reported context size from the previous iteration.</summary>
    public static readonly InputPort<IntValue> InputTokens = new("context_tokens",
        required: false,
        tooltip: "The current context window size, estimated when port is not connected");

    /// <summary>The input port carrying the desired context size after compaction, in tokens.</summary>
    public static readonly InputPort<IntValue> TargetTokens = new("target_tokens",
        tooltip: "The desired context size in tokens after compaction");

    /// <summary>The output port carrying the targeting directive.</summary>
    public static readonly OutputPort<SupersedeTargetingDirective> Directive = new("directive",
        tooltip: "The targeting directive: which seqs to replace with the summary. Emitted only when the window is over the target; omitted when there is nothing to supersede. Wire it on to the directive assembler");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares four input ports, one output port, and the compaction-evaluated event on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Decides which parts of the conversation to replace with a summary. Reads the incoming context window and determines the replacement range based on the Context Tokens input and the Target Tokens input. Outputs a directive that the assembler fills with the summary content.",
        InputPorts: [Activation.ToDescriptor(), Context.ToDescriptor(), InputTokens.ToDescriptor(), TargetTokens.ToDescriptor()],
        OutputPorts: [Directive.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ContextSupersedeTargeted)]);

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no value fields.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>Reads the live seqs from the context, computes the cutoff, and builds the directive.</summary>
    /// <remarks>
    /// Steps: take <see cref="InputTokens"/> when wired, otherwise estimate the window from the items; take the
    /// live seqs from the context items; when the current size is at or below the target, or no live seqs exist,
    /// the node completes with no outputs and no directive is emitted; otherwise target the oldest live seqs
    /// covering the removal fraction and emit a directive with one replacement entry whose targets are those seqs
    /// in compact range format and whose content reference is null. Fewer live seqs than the cutoff targets them all.
    /// When at least one seq is targeted, the node emits <see cref="SemanticEventTypes.ContextSupersedeTargeted"/>
    /// with the window size, the target, and the targeted seqs before completing; a pass that targets nothing emits no event.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the context window, the optional provider-reported size, and the target.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the directive, or no outputs when the window is at or below the target, or a failed result when an input cannot be read.</returns>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window)
            .GetFirst(InputTokens, out IntValue? inputTokens)
            .GetFirst(TargetTokens, out IntValue targetTokens);

        if (inputReader.Fail is { } fail)
            return fail;

        long currentTokens = inputTokens?.Value ?? ContextEstimates.EstimateContextCost(window);

        List<int> liveSeqs = [];
        foreach (LlmContextRun run in window.Runs)
            foreach (LlmContextItem item in run.Items)
                if (item.Seq is int seq)
                    liveSeqs.Add(seq);

        liveSeqs.Sort();

        List<int> targets = liveSeqs.Count > 0 && currentTokens > targetTokens.Value
            ? TargetSeqs(liveSeqs, currentTokens, targetTokens.Value)
            : [];

        if (targets.Count == 0)
            return NodeResult.Complete();

        await EmitContextSupersedeTargetedAsync(context, currentTokens, targetTokens.Value, targets, cancellationToken);

        return NodeResult.SetOutputPort(Directive, BuildDirective(targets)).Complete();
    }

    /// <summary>Picks the seqs to replace: the oldest live seqs covering the removal fraction, oldest first.</summary>
    /// <remarks>Fewer live seqs than the cutoff targets them all. The caller guarantees the window is over target and the live set is non-empty.</remarks>
    /// <param name="liveSeqs">The live seqs, ascending.</param>
    /// <param name="currentTokens">The current size of the window, provider-reported or estimated. Greater than <paramref name="targetTokens"/>.</param>
    /// <param name="targetTokens">The desired context size after compaction.</param>
    /// <returns>The targeted seqs, ascending.</returns>
    private static List<int> TargetSeqs(IReadOnlyList<int> liveSeqs, long currentTokens, int targetTokens)
    {
        double fraction = (currentTokens - targetTokens) / (double)currentTokens;
        int targetCount = (int)Math.Ceiling(liveSeqs.Count * fraction);
        targetCount = Math.Clamp(targetCount, 1, liveSeqs.Count);
        return [.. liveSeqs.Take(targetCount)];
    }

    /// <summary>Builds the directive targeting the given seqs as one replacement with a null content reference.</summary>
    /// <param name="targets">The seqs to replace, ascending.</param>
    /// <returns>The directive to emit.</returns>
    private static SupersedeTargetingDirective BuildDirective(IReadOnlyList<int> targets)
        => new()
        {
            Replacements = [new SupersedeReplacement(SeqRange.Format(targets), null)],
            Removals = [],
            PartRemovals = [],
            CleanRefs = [],
            Errors = []
        };

    /// <summary>Emits the <see cref="SemanticEventTypes.ContextSupersedeTargeted"/> event for the targeting decision.</summary>
    /// <remarks>Emitted only when at least one seq is targeted, mirroring the truncation targeting node; a no-op pass emits nothing.</remarks>
    /// <param name="context">The node's execution context, the source of the emitter.</param>
    /// <param name="currentTokens">The window size the targeting used.</param>
    /// <param name="targetTokens">The configured target.</param>
    /// <param name="targets">The targeted seqs, ascending, non-empty.</param>
    /// <param name="cancellationToken">Cancels the emission.</param>
    private static async Task EmitContextSupersedeTargetedAsync(
        INodeContext context,
        long currentTokens,
        int targetTokens,
        IReadOnlyList<int> targets,
        CancellationToken cancellationToken)
    {
        Dictionary<string, object?> data = new()
        {
            [EventDataFields.TokensBefore] = currentTokens,
            [EventDataFields.TargetTokens] = targetTokens,
            [EventDataFields.ItemsTargeted] = targets.Count,
            [EventDataFields.Range] = SeqRange.Format(targets),
        };

        await context.EventEmitter.EmitAsync(SemanticEventTypes.ContextSupersedeTargeted, data, null, cancellationToken);
    }
}
