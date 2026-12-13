using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Fills a supersede directive's missing content references and builds its clean list.</summary>
/// <remarks>
/// One code path, no mode selector. A null content reference on a replacement entry means fill it from the
/// InferenceResult. A filled reference means leave it unchanged.
/// The directive port converges under Or semantics; the first directive wins. The node merges no directives.
/// The InferenceResult port is optional. When it is not wired, the directive passes through unchanged.
/// </remarks>
public sealed class DirectiveAssembler : INode
{
    /// <summary>The input port carrying the directive to complete.</summary>
    /// <value>Converges under Or semantics: the node assembles whichever directive arrives first.</value>
    public static readonly InputPort<SupersedeTargetingDirective> Directive = new("directive",
        convergence: ConvergenceSemantics.Or,
        tooltip: "The supersede directive to complete, from the targeting node or the supersede tool");

    /// <summary>The input port carrying the inference result the directive's null references are filled from.</summary>
    public static readonly InputPort<InferenceResult> InferenceResult = new("inference_result",
        required: false,
        tooltip: "The inference result of the summary inference request, needed for the summary content and clean the summary request from the context window");

    /// <summary>The output port carrying the completed directive.</summary>
    public static readonly OutputPort<SupersedeTargetingDirective> DirectiveOut = new("directive",
        tooltip: "The complete directive including the summary content ref and the cleanup directive for the summary request");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares two input ports and one output port. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Stream Operations",
        Description: "Fills a supersede directive's summary content references from the summary inference result and builds its cleanup list.",
        InputPorts: [Directive.ToDescriptor(), InferenceResult.ToDescriptor()],
        OutputPorts: [DirectiveOut.ToDescriptor()]);

    /// <summary>Completes the directive and emits it on <see cref="DirectiveOut"/>.</summary>
    /// <param name="context">The node's execution context.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the complete directive, or a failed result when the directive input is missing.</returns>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Directive, out SupersedeTargetingDirective directive)
            .GetFirst(InferenceResult, out InferenceResult? result);

        if (inputReader.Fail is { } fail)
            return Task.FromResult(fail);

        SupersedeTargetingDirective complete = Assemble(directive, result);
        return Task.FromResult(NodeResult.SetOutputPort(DirectiveOut, complete).Complete());
    }

    /// <summary>Completes the directive from the inference result.</summary>
    /// <remarks>
    /// A null <paramref name="result"/> passes the directive through unchanged. Otherwise:
    /// <list type="number">
    /// <item>Collect every content reference on the InferenceResult's parts, in part order: the entry reference of every InferenceContentPart, and the content reference of every ToolCall that carries one.</item>
    /// <item>Fill each replacement entry whose content reference is null from the content-kind references, in part order. A replacement with no reference left to fill from moves to errors with the reason "no content available to fill replacement".</item>
    /// <item>The clean list carries every reference collected in step 1.</item>
    /// <item>The output carries the filled replacements, the removals unchanged, the directive's own clean references followed by the collected ones, and the directive's own errors followed by any new errors.</item>
    /// </list>
    /// </remarks>
    /// <param name="directive">The directive to complete.</param>
    /// <param name="result">The inference result supplying the references, or null to pass the directive through unchanged.</param>
    /// <returns>The complete directive.</returns>
    private static SupersedeTargetingDirective Assemble(SupersedeTargetingDirective directive, InferenceResult? result)
    {
        if (result is null)
            return directive;

        List<string> fillable = [];
        List<string> cleanRefs = [.. directive.CleanRefs];

        foreach (IInferencePart part in result.Parts)
        {
            switch (part)
            {
                case InferenceContentPart contentPart:
                    if (contentPart.Entry.ContentInfo.ContentRef is { } refValue)
                    {
                        cleanRefs.Add(refValue);
                        if (contentPart.Kind == InferencePartKind.Content)
                            fillable.Add(refValue);
                    }
                    break;
                case ToolCall toolCall:
                    if (toolCall.ContentRef is { } toolRef)
                        cleanRefs.Add(toolRef);
                    break;
            }
        }

        List<SupersedeReplacement> replacements = [];
        List<SupersedeError> errors = [.. directive.Errors];
        int fillIndex = 0;

        foreach (SupersedeReplacement replacement in directive.Replacements)
        {
            if (replacement.ContentRef is not null)
            {
                replacements.Add(replacement);
                continue;
            }

            if (fillIndex < fillable.Count)
                replacements.Add(replacement with { ContentRef = fillable[fillIndex++] });
            else
                errors.Add(new SupersedeError(replacement.Targets, "no content available to fill replacement"));
        }

        return directive with
        {
            Replacements = replacements,
            CleanRefs = cleanRefs,
            Errors = errors
        };
    }
}
