using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;
using Spondere.Nodes.ContextWindow.Helpers;

namespace Spondere.Nodes.ContextWindow;

/// <summary>Drops the oldest items to fit a token target and records the drop in a directive.</summary>
/// <remarks>
/// Fires on the context every pass, or on a wired activation. Enforces the target continuously while enabled.
/// A disabled node passes the window through unchanged with an empty directive. A window within target passes
/// through unchanged with an empty directive. A window over target loses its oldest
/// items under the trim rules. The trimmed window serves the current pass. The directive makes the drop durable.
/// The directive input converges under And semantics. Every wired source must deliver before the node fires.
/// The output directive is the merge of the incoming directives and this node's own. A source that sends on
/// every pass can share one supersede node. A source that sends only on some passes needs its own.
/// Every fire delivers all outputs. The diagnostic event is emitted only when the node drops at least one item.
/// </remarks>
public sealed class RemoveTokensNode : INode
{
    /// <summary>The input port carrying the activation that gates firing, when wired.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        required: false,
        tooltip: "Optional gate. When wired, the node fires only when an activation arrives and its other inputs are satisfied. When unwired, it fires on the context alone");

    /// <summary>The input port carrying the current context window.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        tooltip: "The current context window. Holds only live items");

    /// <summary>The input port carrying directives to merge into this node's own.</summary>
    public static readonly InputPort<SupersedeTargetingDirective> Directive = new("directive",
        required: false,
        convergence: ConvergenceSemantics.And,
        tooltip: "Optional directives to merge into this node's own. Every wired source must deliver before the node fires. Sources that send only on some passes need their own supersede node downstream");

    /// <summary>The input port carrying whether the trim is enabled.</summary>
    public static readonly InputPort<BoolFlag> Enabled = new("enabled",
        required: false,
        tooltip: "Whether the trim may run. Defaults to true. When false, the window passes through unchanged and nothing is removed; directives still merge");

    /// <summary>The input port carrying the token size to reduce to.</summary>
    public static readonly InputPort<IntValue> TokenTarget = new("token_target",
        tooltip: "The context size in tokens to reduce to. The node drops the oldest items until the window is at or below this size");

    /// <summary>The output port carrying the activation delivered when the node dropped at least one item.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationOut = new("activation",
        tooltip: "Delivered only when the node dropped at least one item");

    /// <summary>The output port carrying the trimmed or unchanged context window.</summary>
    public static readonly OutputPort<LlmContext> ContextOut = new("context",
        tooltip: "The context window after the trim, or the input unchanged when the window is within target");

    /// <summary>The output port carrying the merged directive recording the drop.</summary>
    public static readonly OutputPort<SupersedeTargetingDirective> DirectiveOut = new("directive",
        tooltip: "The merge of the incoming directives and this node's own. Empty when nothing was dropped and nothing was merged in. Wire it to a supersede node");

    /// <summary>The output port carrying whether at least one item was dropped.</summary>
    public static readonly OutputPort<BoolFlag> TokensRemoved = new("tokens_removed",
        tooltip: "True when at least one item was dropped on this pass, false otherwise. Delivered on every fire");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>The enabled flag defaults to true. The target arrives on a port.</value>
    public NodeDefaults? Defaults { get; } = NodeDefaults.Create()
        .SetDefault(Enabled, new BoolFlag { Value = true })
        .Build();

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares five input ports, four output ports, and the diagnostic event on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Window",
        Description: "Drops the oldest items to fit a token target. Delivers the window for the current pass and a directive recording the drop for the tape. A window within target passes through with an empty directive.",
        InputPorts: [Activation.ToDescriptor(), Context.ToDescriptor(), Directive.ToDescriptor(), Enabled.ToDescriptor(), TokenTarget.ToDescriptor()],
        OutputPorts: [ActivationOut.ToDescriptor(), ContextOut.ToDescriptor(), DirectiveOut.ToDescriptor(), TokensRemoved.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ContextReduced)]);

    /// <summary>Trims the window to the token target and merges the directives.</summary>
    /// <param name="context">The node's execution context. Carries the window, the target, and any incoming directives.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the window, the merged directive, the removal flag, and, when the node acted, an activation. Or a failed result when an input cannot be read.</returns>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window)
            .GetFirst(Enabled, out BoolFlag enabled)
            .GetFirst(TokenTarget, out IntValue tokenTarget)
            .GetAll(Directive, out IReadOnlyList<SupersedeTargetingDirective> incoming);

        if (inputReader.Fail is { } fail)
            return fail;

        RemovalPass.Outcome pass = RemovalPass.RunTokenTrim(window, tokenTarget.Value, enabled.Value);

        SupersedeTargetingDirective own = RemovalPass.BuildRemovalsDirective(pass);
        SupersedeTargetingDirective merged = DirectiveMerge.Merge([.. incoming, own]);

        if (pass.Changed)
            await ReductionDiagnostics.EmitAsync(
                context,
                ReductionDiagnostics.MethodRemoveTokens,
                tokenTarget.Value,
                pass.MeasuredTokens,
                pass.EstimatedShare,
                pass.ItemsDropped,
                pass.ImagesRemoved,
                pass.FloorVetoed,
                pass.DroppedSeqs,
                cancellationToken);

        OutputBuilder outputs = NodeResult.SetOutputPort(ContextOut, pass.Window)
            .Set(DirectiveOut, merged)
            .Set(TokensRemoved, new BoolFlag { Value = pass.Changed });

        if (pass.Changed)
            outputs.Set(ActivationOut, new ActivationSignal());

        return outputs.Complete();
    }
}
