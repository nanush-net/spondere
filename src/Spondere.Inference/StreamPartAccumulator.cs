using System.Text;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Inference;

/// <summary>Accumulates streamed parts in arrival order, merging consecutive text runs of one kind.</summary>
/// <remarks>
/// Text tokens extend the trailing run when the kind matches, so a run of tokens of one kind settles into one
/// part. A non-text part flushes the pending run and lands as its own part, preserving arrival order across
/// text and non-text parts.
/// </remarks>
internal sealed class StreamPartAccumulator
{
    private readonly List<IInferencePart> _parts = [];
    private InferencePartKind? _pendingKind;
    private StringBuilder? _pendingText;

    /// <summary>Appends a streamed token to the pending text run, starting a run when the kind changes.</summary>
    /// <remarks>An empty token carries nothing and returns before it can start a run, so providers that send empty content fields on reasoning chunks do not split a run.</remarks>
    /// <param name="kind">The kind of part the token belongs to.</param>
    /// <param name="token">The token to append.</param>
    public void AppendText(InferencePartKind kind, string token)
    {
        if (token.Length == 0)
            return;

        if (_pendingKind == kind)
        {
            _pendingText!.Append(token);
            return;
        }

        FlushText();
        _pendingKind = kind;
        _pendingText = new StringBuilder(token);
    }

    /// <summary>Appends a completed non-text part, flushing any pending text run first.</summary>
    /// <param name="part">The part to append.</param>
    public void AppendPart(IInferencePart part)
    {
        FlushText();
        _parts.Add(part);
    }

    /// <summary>Completes the accumulated parts, followed by any trailing parts passed in.</summary>
    /// <remarks>Tool calls are the one part that cannot settle as it arrives on some wire formats, so the caller passes them here.</remarks>
    /// <param name="trailing">Parts to append after the streamed parts, or null for none.</param>
    /// <returns>The result's parts in arrival order. Never null; empty when nothing streamed.</returns>
    public IReadOnlyList<IInferencePart> Complete(IReadOnlyList<IInferencePart>? trailing = null)
    {
        FlushText();

        if (trailing is not null)
            _parts.AddRange(trailing);

        return _parts;
    }

    /// <summary>Flushes the pending text run into the part list, if any.</summary>
    private void FlushText()
    {
        if (_pendingText is null)
            return;

        _parts.Add(new InferenceContentPart
        {
            Kind = _pendingKind!.Value,
            Entry = Spondere.Abstractions.Content.ContentEntry.FromText(_pendingText.ToString())
        });

        _pendingText = null;
        _pendingKind = null;
    }
}
