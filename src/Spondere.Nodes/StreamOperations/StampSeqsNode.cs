using Spondere.Abstractions.Content;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Stamps each item in the context window with its seq.</summary>
/// <remarks>
/// Prepends a <c>[seq: N]</c> marker to the first text-bearing part of every item that carries a seq, so the
/// model can target items by seq. The marker is the outermost prefix, ahead of any file marker. An item with
/// no text part gets the marker inserted as a text part at the front. Items without a seq pass through
/// unchanged. Runs created by replacement carry seqs and are stamped like any other run. The walk settles
/// item costs before stamping, so stamping does not change any token counts or estimates.
/// </remarks>
public sealed class StampSeqsNode : INode
{
    /// <summary>The input port carrying the context window.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        tooltip: "The context window to stamp, each item carrying a seq gets a [seq: N] marker");

    /// <summary>The output port carrying the stamped context window.</summary>
    public static readonly OutputPort<LlmContext> ContextOut = new("context",
        tooltip: "The stamped context window");

    /// <summary>The node's default values for free-form inputs.</summary>
    /// <value>Always null. The window arrives on the input port.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>The descriptor declares one input port and one output port. It is never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Stamps each item in the context window with its seq, so the model can target items by seq.",
        InputPorts: [Context.ToDescriptor()],
        OutputPorts: [ContextOut.ToDescriptor()]);

    /// <summary>Stamps the window's items and emits the stamped window.</summary>
    /// <param name="context">The node's execution context. Carries the window.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the stamped window. The node fails when the input cannot be read.</returns>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window);

        if (inputReader.Fail is { } fail)
            return Task.FromResult(fail);

        return Task.FromResult(
            NodeResult.SetOutputPort(ContextOut, window with { Runs = StampAll(window.Runs) }).Complete());
    }

    /// <summary>Prepends the seq marker to every item's content text across all runs.</summary>
    /// <param name="runs">The runs to stamp.</param>
    /// <returns>The runs with stamped items.</returns>
    private static IReadOnlyList<LlmContextRun> StampAll(IReadOnlyList<LlmContextRun> runs)
        => [.. runs.Select(run => run with
        {
            Items = run.Items.Select(item => item.Seq is null ? item : StampSeq(item)).ToList()
        })];

    /// <summary>Prepends the seq marker to the item's content text.</summary>
    /// <remarks>
    /// The marker is the outermost prefix, ahead of any file marker, so the model sees the item's identity first.
    /// The first text-bearing part is stamped; an item with no text part gets a marker text part inserted at the
    /// front. Stamping builds a fresh entry for the stamped part, so the entry's reference matches its bytes.
    /// </remarks>
    /// <param name="item">The item to stamp. The item carries its own seq.</param>
    /// <returns>The stamped item.</returns>
    private static LlmContextItem StampSeq(LlmContextItem item)
    {
        string marker = $"[seq: {item.Seq}]";
        List<InferenceContentPart> parts = new(item.Content.Count + 1);
        bool stamped = false;

        foreach (InferenceContentPart part in item.Content)
        {
            if (!stamped && part.Entry.Text is { } text)
            {
                string stampedText = $"{marker} {text}";
                parts.Add(part with
                {
                    Entry = ContentEntry.FromText(stampedText, part.Entry.ContentInfo.FileName)
                });
                stamped = true;
                continue;
            }

            parts.Add(part);
        }

        if (!stamped)
            parts.Insert(0, new InferenceContentPart
            {
                Kind = InferencePartKind.Content,
                Entry = ContentEntry.FromText(marker)
            });

        return item with { Content = parts };
    }
}
