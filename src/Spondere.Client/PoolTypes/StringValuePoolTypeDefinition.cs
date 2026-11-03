using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Client.PoolTypes;

/// <summary>Defines the string pool: its entry fields and how a string reference resolves.</summary>
/// <remarks>
/// A string entry carries the string itself. A profile stores only the entry id, so resolution reads the
/// entry's <c>value</c> and attaches it to the reference. The type is also embeddable, and an embedded value
/// fills the same member without a pool, so this definition runs only on the pool path.
/// </remarks>
public sealed class StringValuePoolTypeDefinition : PoolTypeDefinition<StringValue>
{
    private static readonly PoolEntryField ValueField = new()
    {
        Key = "text",
        Label = "Text",
        Tooltip = "The text (string) a pool reference resolves to.",
        Widget = Widget.TextBox
    };

    /// <summary>The entry properties a string entry declares.</summary>
    /// <remarks>Declared in display order: the friendly label first, then the value.</remarks>
    public override IReadOnlyList<PoolEntryField> PoolEntryFields =>
        [PoolEntryField.DisplayName, ValueField];

    /// <summary>The example id the entry editor shows.</summary>
    public override string EntryIdPlaceholder => "generic-text";

    /// <summary>Attaches the pool entry's value to a matched reference.</summary>
    /// <remarks>
    /// The value comes from the matched entry's properties and falls back to the entry's id when absent, so
    /// a pool whose entries carry no value property still resolves to something readable.
    /// </remarks>
    /// <param name="reference">The reference being resolved, carrying only the pool entry id.</param>
    /// <param name="entry">The pool entry whose id matched the reference.</param>
    /// <param name="context">The resolution context. A string entry resolves from its own pool, so the context is unused.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>A valid result carrying the reference with its value set. Never null.</returns>
    protected override Task<PoolValidationResult> ResolveAsync(
        StringValue reference,
        PoolEntry entry,
        PoolResolutionContext context,
        CancellationToken cancellationToken)
    {
        StringValue resolved = reference with
        {
            Text = entry.Properties?.GetValueOrDefault(ValueField.Key) ?? entry.Id
        };

        return Task.FromResult(PoolValidationResult.Valid(resolved));
    }
}
