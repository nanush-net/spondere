using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Client;

/// <summary>Defines the model pool: its entry fields and how a model reference resolves.</summary>
/// <remarks>
/// A model entry carries the provider's binding. A profile stores only the entry id, so resolution reads the
/// entry's <c>provider_model_id</c> and attaches it to the reference, which is what the inference adapters
/// put on the wire.
/// </remarks>
public sealed class ModelPoolTypeDefinition : PoolTypeDefinition<ModelRef>
{
    private static readonly PoolEntryField ProviderModelIdField = new()
    {
        Key = "provider_model_id",
        Label = "Provider model id",
        Tooltip = "The exact model name the inference provider endpoint expects. This is what gets sent to the inference engine/server.",
        Placeholder = "llama3:latest"
    };

    /// <summary>The entry properties a model entry declares.</summary>
    /// <remarks>Declared in display order: the friendly label first, then the provider binding.</remarks>
    public override IReadOnlyList<PoolEntryField> PoolEntryFields =>
        [PoolEntryField.DisplayName, ProviderModelIdField];

    /// <summary>Attaches the provider's model name to a matched reference.</summary>
    /// <remarks>
    /// The provider's model name comes from the matched entry's properties and falls back to the entry's id
    /// when absent.
    /// </remarks>
    /// <param name="reference">The reference being resolved, carrying only the pool entry id.</param>
    /// <param name="entry">The pool entry whose id matched the reference.</param>
    /// <returns>The reference with its provider model name set. Never null.</returns>
    protected override ModelRef ResolveFromPoolEntry(ModelRef reference, PoolEntry entry)
    {
        return reference with
        {
            ProviderModelId = entry.Properties?.GetValueOrDefault(ProviderModelIdField.Key) ?? entry.Id
        };
    }
}
