using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Picks the removal range for a compaction pass, appends the summary instruction to the window, and emits the directive that makes the pass durable.</summary>
/// <remarks>
/// One context in, one context out. Over the target, the node selects the oldest live items covering the
/// over-target portion of the window and appends the summary instruction as the last user turn.
/// The selection uses the locked trim rules: pair snap, anchor, floor of four, oldest-first.
/// The prompt turn is a view-time extension: a fresh run, one <c>user_input</c> item, null seq.
/// The prompt's estimated cost is added to the window's token count and estimated share.
/// The emitted window keeps every live item. The removals land on the tape when the pass's supersede event is applied.
/// The emitted directive is the fold of the incoming directives plus the removal range and a cleanup of the
/// prompt event's content reference. It carries no replacement.
/// The <see cref="Enabled"/> input (default true) is ANDed with the over-target condition; a disabled node
/// passes the window through unchanged and merges the incoming directives.
/// When the node compacts, the tags it stamped on the prompt event are also delivered on the <see cref="TagsOut"/> output.
/// Within the target, or when the floor vetoes every cut: the window passes through unchanged, the directive is
/// the fold of the incoming directives, <c>compacting</c> is false, and no event is written.
/// <c>compacting</c> is delivered on every fire; the activation is delivered only when compacting.
/// The prompt event carries the tags from the <see cref="Tags"/> port.
/// The directive-in port converges under And semantics: every wired source must deliver before the node fires.
/// </remarks>
public sealed class CompactionNode : INode
{
    /// <summary>The input port carrying the activation that gates firing, when wired.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        required: false,
        tooltip: "When wired, the node fires only when an activation arrives and its other inputs are satisfied. When unwired, it fires on the context and the other connected inputs");

    /// <summary>The input port carrying the current context window.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        tooltip: "The current context window. Holds only live items");

    /// <summary>The input port carrying whether the compaction is enabled.</summary>
    public static readonly InputPort<BoolFlag> Enabled = new("enabled",
        required: false,
        tooltip: "Whether the compaction may run. Defaults to true. When false, the window passes through unchanged and nothing is appended; directives still merge");

    /// <summary>The input port carrying directives to merge into this node's own.</summary>
    public static readonly InputPort<SupersedeTargetingDirective> Directive = new("directive",
        required: false,
        convergence: ConvergenceSemantics.And,
        tooltip: "Optional directives to merge into this node's own directive. Can accept multiple directives. Every wired source must deliver before the node fires. Conditional directive sources that don't send on every pass need their own supersede node downstream");

    /// <summary>The input port carrying the token size to reduce to.</summary>
    public static readonly InputPort<IntValue> TokenTarget = new("token_target",
        tooltip: "The context size in tokens to reduce to. When the window is over the target, the node selects the removal range, appends the summary instruction, and emits the compaction directive");

    /// <summary>The input port carrying the summary instruction.</summary>
    public static readonly InputPort<StringValue> SummaryPrompt = new("summary_prompt",
        tooltip: "The summary instruction, appended to the window as a new user turn when compacting");

    /// <summary>The input port carrying the comma-separated tags stamped on the pass's prompt event.</summary>
    /// <remarks>Wire the same source as the pass LlmNode's tags port. When unwired, the prompt event carries no tags.</remarks>
    public static readonly InputPort<StringValue> Tags = new("tags",
        required: false,
        tooltip: "Comma-separated tags stamped on the SummaryPromptInserted event. Values are trimmed and empty entries are dropped");

    /// <summary>The output port carrying the activation delivered when the node compacts.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationOut = new("activation",
        tooltip: "Delivered only when the node compacts on this pass");

    /// <summary>The output port carrying the context window.</summary>
    public static readonly OutputPort<LlmContext> ContextOut = new("context",
        tooltip: "The context window. When compacting, the summary instruction is appended as the last user turn and the window's sizes account for it, otherwise the window is unchanged");

    /// <summary>The output port carrying the merged directive recording the compaction.</summary>
    public static readonly OutputPort<SupersedeTargetingDirective> DirectiveOut = new("directive",
        tooltip: "The merge of the incoming directives and this node's own directive: the removal range and the cleanup of the prompt event. Empty when the node's condition was not met and nothing merged in. Wire it to the supersede node that gates on the pass's inference result");

    /// <summary>The output port carrying whether the node is compacting on this fire.</summary>
    public static readonly OutputPort<BoolFlag> Compacting = new("compacting",
        tooltip: "True when the node inserted the summary prompt and wrote a compaction directive, false otherwise. Delivered on every fire.");

    /// <summary>The output port carrying the tags stamped on the pass's prompt event.</summary>
    /// <remarks>Delivered only when the node compacts on this fire, and only when tags were supplied. Carries the tags as they were stamped: comma-separated, trimmed, empties dropped.</remarks>
    public static readonly OutputPort<StringValue> TagsOut = new("tags",
        tooltip: "The tags stamped on the SummaryPromptInserted event, comma-separated. Delivered only when the node compacts and tags were supplied");

    /// <summary>Prefix that marks the appended turn as a system instruction rather than a user message.</summary>
    private const string PromptStamp = "[System: Compaction instruction]\n\n";

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>The enabled flag defaults to true. The target arrives on a port.</value>
    public NodeDefaults? Defaults { get; } = NodeDefaults.Create()
        .SetDefault(Enabled, new BoolFlag { Value = true })
        .Build();

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares seven input ports, five output ports, and the two events on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Picks the removal range when the node is enabled and the context window is over the token target, appends the summary instruction to the context, and emits the directive that removes the old content and makes the compaction summary durable. The summary itself is produced by the downstream inference pass.",
        InputPorts: [Activation.ToDescriptor(), Context.ToDescriptor(), Directive.ToDescriptor(), Enabled.ToDescriptor(), TokenTarget.ToDescriptor(), SummaryPrompt.ToDescriptor(), Tags.ToDescriptor()],
        OutputPorts: [ActivationOut.ToDescriptor(), ContextOut.ToDescriptor(), DirectiveOut.ToDescriptor(), Compacting.ToDescriptor(), TagsOut.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.SummaryPromptInserted), SemanticEventTypes.Describe(SemanticEventTypes.ContextReduced)]);

    /// <summary>Compacts the window when it is over the target, or passes it through unchanged.</summary>
    /// <remarks>
    /// Steps:
    /// <list type="number">
    /// <item>The activation, when wired, gates the whole node.</item>
    /// <item>Within target, or disabled: the window passes through, the fold of the incoming directives is emitted, <c>compacting</c> is false, no activation, no event.</item>
    /// <item>Over target: the removal range is selected under the locked trim rules. An empty selection (the floor vetoed every cut) is a no-op like the previous step.</item>
    /// <item>The prompt entry is emitted as <see cref="SemanticEventTypes.SummaryPromptInserted"/> and appended as a fresh run with a null seq. The prompt's estimated cost is added to <see cref="LlmContext.TokenCount"/> and <see cref="LlmContext.EstimatedTokenCount"/>.</item>
    /// <item>The emitted directive is the fold of the incoming directives and this node's own: the removal range and a cleanup of the prompt event's content reference. <see cref="SemanticEventTypes.ContextReduced"/> is emitted; the activation and <c>compacting</c> true are delivered. When tags were supplied, they are delivered on <see cref="TagsOut"/> exactly as stamped on the prompt event.</item>
    /// </list>
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the window, the target, the prompt, and any incoming directives.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the window, the folded directive, the compacting flag, and, when compacting, the activation and, when tags were supplied, the tags. Or a failed result when an input cannot be read.</returns>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window)
            .GetFirst(TokenTarget, out IntValue tokenTarget)
            .GetFirst(SummaryPrompt, out StringValue prompt)
            .GetFirst(Enabled, out BoolFlag enabled)
            .GetFirst(Tags, out StringValue? tagsValue)
            .GetAll(Directive, out IReadOnlyList<SupersedeTargetingDirective> incoming);

        if (inputReader.Fail is { } fail)
            return fail;

        RemovalSelection? selection = enabled.Value && window.TokenCount > tokenTarget.Value
            ? SelectRemovalRange(window, tokenTarget.Value)
            : null;

        if (selection is null)
        {
            return NodeResult.SetOutputPort(ContextOut, window)
                .Set(DirectiveOut, DirectiveMerge.Merge(incoming))
                .Set(Compacting, new BoolFlag { Value = false })
                .Complete();
        }

        IReadOnlyList<string> tags = EventTags.Parse(tagsValue?.Text);
        ContentEntry promptEntry = ContentEntry.FromText(PromptStamp + prompt.Text);
        Dictionary<string, object?>? data = null;
        if (tags.Count > 0)
        {
            data = [];
            EventTags.Apply(data, tags);
        }

        await context.EventEmitter.EmitAsync(SemanticEventTypes.SummaryPromptInserted, data, [promptEntry], cancellationToken);

        LlmContext extended = AppendPromptTurn(window, promptEntry);
        SupersedeTargetingDirective own = BuildOwnDirective(selection.Seqs, promptEntry.ContentInfo.ContentRef);
        SupersedeTargetingDirective merged = DirectiveMerge.Merge([.. incoming, own]);

        await ReductionDiagnostics.EmitAsync(
            context,
            ReductionDiagnostics.MethodCompact,
            tokenTarget.Value,
            window.TokenCount,
            ContextEstimates.EstimatedShare(window),
            selection.Seqs.Count,
            selection.ImagesRemoved,
            selection.FloorVetoed,
            selection.Seqs,
            cancellationToken);

        OutputBuilder outputs = NodeResult.SetOutputPort(ContextOut, extended)
            .Set(DirectiveOut, merged)
            .Set(Compacting, new BoolFlag { Value = true });
        outputs.Set(ActivationOut, new ActivationSignal());
        if (tags.Count > 0)
            outputs.Set(TagsOut, new StringValue { Text = string.Join(", ", tags) });
        return outputs.Complete();
    }

    /// <summary>Selects the oldest items to remove to bring the window to the target.</summary>
    /// <remarks>
    /// Applies the shared trim rules: oldest first, tool-call/result pairs stay together, the anchor survives,
    /// the floor of four surviving items vetoes the rest. The stop accounts for the request overhead carried by
    /// the measured size, so a selection is made whenever the window is over the target and droppable mass remains.
    /// Items without a seq are not targetable and are not selected.
    /// Returns null when no item can be selected.
    /// </remarks>
    /// <param name="window">The window to select from.</param>
    /// <param name="tokenTarget">The token size to reduce to.</param>
    /// <returns>The selection, or null when there is nothing to select.</returns>
    private static RemovalSelection? SelectRemovalRange(LlmContext window, int tokenTarget)
    {
        List<WindowTrim.FlatItem> flat = WindowTrim.FlattenWindow(window);
        if (flat.Count == 0)
            return null;

        long[] costs = [.. flat.Select(entry => WindowTrim.ReadItemTokenCost(entry.Item))];
        int? anchor = WindowTrim.FindAnchorIndex(flat);
        WindowTrim.ItemIndexes indexes = WindowTrim.ItemIndexes.Build(flat);
        WindowTrim.FloorTracker floor = new();

        WindowTrim.TokenTrimResult trim = WindowTrim.DropItemsToTokenTarget(flat, costs, window.TokenCount, tokenTarget, anchor, indexes, floor);

        List<int> seqs = [];
        int imagesRemoved = 0;
        foreach (int index in trim.Dropped)
        {
            LlmContextItem item = flat[index].Item;
            if (item.Seq is not int seq)
                continue;

            seqs.Add(seq);
            imagesRemoved += ContextEstimates.CountImages(item);
        }

        if (seqs.Count == 0)
            return null;

        seqs.Sort();
        return new RemovalSelection(seqs, imagesRemoved, floor.Vetoed);
    }

    /// <summary>Appends the prompt turn to the window as a fresh run holding one user_input item.</summary>
    /// <remarks>
    /// The run carries an empty run id and no tape seq. The item's text is the prompt stamped with <see cref="PromptStamp"/>.
    /// The prompt's estimated cost is added to the window's token count and estimated share. The image count is unchanged.
    /// </remarks>
    /// <param name="window">The window the prompt is appended to.</param>
    /// <param name="promptEntry">The content entry the prompt event carries.</param>
    /// <returns>The window with the prompt turn appended and the sizes updated.</returns>
    private static LlmContext AppendPromptTurn(LlmContext window, ContentEntry promptEntry)
    {
        InferenceContentPart part = new()
        {
            Kind = InferencePartKind.Content,
            Entry = promptEntry
        };

        long promptCost = ContextEstimates.EstimatePartCost(part);
        int tokenCost = (int)Math.Min(Math.Max(promptCost, 0), int.MaxValue);

        LlmContextItem item = new()
        {
            Type = LlmContextItemTypes.UserInput,
            Seq = null,
            Content = [part],
            TokenCost = tokenCost
        };

        LlmContextRun turn = new()
        {
            RunId = string.Empty,
            StartSeq = null,
            Items = [item]
        };

        return window with
        {
            Runs = [.. window.Runs, turn],
            TokenCount = (int)Math.Min((long)window.TokenCount + tokenCost, int.MaxValue),
            EstimatedTokenCount = window.EstimatedTokenCount is int estimated ? estimated + tokenCost : null
        };
    }

    /// <summary>Builds this node's own directive for a compaction.</summary>
    /// <remarks>
    /// The directive carries the removal range and one cleanup reference: the prompt event's content reference. No replacement.
    /// </remarks>
    /// <param name="removalSeqs">The seqs to remove, ascending.</param>
    /// <param name="promptContentRef">The content reference of the emitted prompt event.</param>
    /// <returns>The directive to fold with the incoming directives.</returns>
    private static SupersedeTargetingDirective BuildOwnDirective(IReadOnlyList<int> removalSeqs, string promptContentRef)
        => new()
        {
            Replacements = [],
            Removals = removalSeqs.Count > 0 ? [SeqRange.Format(removalSeqs)] : [],
            PartRemovals = [],
            CleanRefs = [promptContentRef],
            Errors = []
        };

    /// <summary>The outcome of selecting the removal range.</summary>
    /// <param name="Seqs">The seqs selected for removal, ascending.</param>
    /// <param name="ImagesRemoved">The image parts the selected items carry.</param>
    /// <param name="FloorVetoed">Whether the item floor vetoed at least one cut.</param>
    private sealed record RemovalSelection(IReadOnlyList<int> Seqs, int ImagesRemoved, bool FloorVetoed);
}
