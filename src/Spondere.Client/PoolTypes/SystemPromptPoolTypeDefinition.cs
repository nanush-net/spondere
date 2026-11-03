using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Client.PoolTypes;

/// <summary>Defines the system prompt pool: its entry fields and how a prompt reference resolves.</summary>
/// <remarks>
/// A prompt entry carries the prompt text. A profile stores only the entry id, so resolution reads the
/// entry's <c>text</c> and attaches it to the reference.
/// </remarks>
public sealed class SystemPromptPoolTypeDefinition : PoolTypeDefinition<SystemPrompt>
{
    private static readonly PoolEntryField TextField = new()
    {
        Key = "text",
        Label = "Prompt text",
        Tooltip = "The prompt text a reference resolves to.",
        Widget = Widget.MdBox
    };

    /// <summary>The entry properties a prompt entry declares.</summary>
    /// <remarks>Declared in display order: the friendly label first, then the prompt text.</remarks>
    public override IReadOnlyList<PoolEntryField> PoolEntryFields =>
        [PoolEntryField.DisplayName, TextField];

    /// <summary>The example id the entry editor shows.</summary>
    public override string EntryIdPlaceholder => "generic-prompt";

    /// <summary>Attaches the pool entry's text to a matched prompt reference.</summary>
    /// <remarks>
    /// The text comes from the matched entry's properties and falls back to the entry's id when absent, so a
    /// pool whose entries carry no text property still resolves to something readable.
    /// </remarks>
    /// <param name="reference">The reference being resolved, carrying only the pool entry id.</param>
    /// <param name="entry">The pool entry whose id matched the reference.</param>
    /// <param name="context">The resolution context. A prompt entry resolves from its own pool, so the context is unused.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>A valid result carrying the reference with its text set. Never null.</returns>
    protected override Task<PoolValidationResult> ResolveAsync(
        SystemPrompt reference,
        PoolEntry entry,
        PoolResolutionContext context,
        CancellationToken cancellationToken)
    {
        SystemPrompt resolved = reference with
        {
            Text = entry.Properties?.GetValueOrDefault(TextField.Key) ?? entry.Id
        };

        return Task.FromResult(PoolValidationResult.Valid(resolved));
    }
}
