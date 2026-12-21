using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;
using Spondere.Nodes.ContextWindow.Helpers;

namespace Spondere.Nodes.ContextWindow;

/// <summary>Merges the directives wired into its input into one folded directive.</summary>
/// <remarks>
/// The fold is the shared <see cref="DirectiveMerge"/>: removals and part-removals union, clean references union
/// in first-appearance order, replacements and errors keep input order. Fires when every wired directive source
/// has delivered. Use it to converge parallel branches' directives onto one consumer, such as a shared supersede node.
/// Sources that send on every pass can share one instance; a source that sends only on some passes needs its own.
/// </remarks>
public sealed class DirectiveMergeNode : INode
{
    /// <summary>The input port carrying the directives to merge.</summary>
    /// <remarks>Converges under And semantics: every wired source must deliver before the node fires.</remarks>
    public static readonly InputPort<SupersedeTargetingDirective> Directive = new("directive",
        convergence: ConvergenceSemantics.And,
        tooltip: "The directives to merge, one per wired source, in wiring order. Every wired source must deliver before the node fires");

    /// <summary>The output port carrying the folded directive.</summary>
    public static readonly OutputPort<SupersedeTargetingDirective> DirectiveOut = new("directive",
        tooltip: "The merged directive");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port and one output port. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Window",
        Description: "Merges the wired directives into one, in wiring order. Fires when every wired directive source has delivered.",
        InputPorts: [Directive.ToDescriptor()],
        OutputPorts: [DirectiveOut.ToDescriptor()]);

    /// <summary>Folds the delivered directives and delivers the merged directive.</summary>
    /// <param name="context">The node's execution context. Carries the delivered directives.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the merged directive, or a failed result when an input cannot be read.</returns>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetAll(Directive, out IReadOnlyList<SupersedeTargetingDirective> directives);

        if (inputReader.Fail is { } fail)
            return Task.FromResult(fail);

        return Task.FromResult(NodeResult.SetOutputPort(DirectiveOut, DirectiveMerge.Merge(directives)).Complete());
    }
}
