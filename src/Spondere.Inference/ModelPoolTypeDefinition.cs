using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Inference;

/// <summary>Defines the model pool: its entry fields and how a model reference resolves.</summary>
/// <remarks>
/// A model entry carries the provider's binding and names the provider that serves it. A profile stores only
/// the entry id, so resolution reads the entry's provider model id, resolves the provider entry the model
/// entry names, and attaches both to the reference. The result is the model half of the dispatch target; the
/// endpoint the request travels through is bound by the graph, not by the model.
/// A provider model id is provider-specific, so a model names exactly one provider rather than being paired
/// with one per graph.
/// </remarks>
public sealed class ModelPoolTypeDefinition : PoolTypeDefinition<ModelRef>
{
    /// <summary>The entry property holding the provider's model name.</summary>
    private const string ProviderModelIdKey = "provider_model_id";

    /// <summary>The entry property naming the provider entry.</summary>
    private const string ProviderRefKey = "provider_ref";

    private static readonly PoolEntryField ProviderModelIdField = new()
    {
        Key = ProviderModelIdKey,
        Label = "Provider model id",
        Tooltip = "The exact model name the inference provider endpoint expects. This is what is sent to the inference engine/server. Use the fetch button to list the provider's models.",
        Placeholder = "llama3:latest",
        Widget = Widget.ModelList
    };

    private static readonly PoolEntryField ProviderRefField = new()
    {
        Key = ProviderRefKey,
        Label = "Provider",
        Tooltip = "Where this model is served. Only providers in the same pool scope are offered.",
        Required = true,
        Widget = Widget.PoolEntry,
        TargetTypeName = nameof(ProviderRef)
    };

    /// <summary>The entry properties a model entry declares.</summary>
    /// <remarks>Declared in display order: the friendly label, the provider binding, then the provider.</remarks>
    public override IReadOnlyList<PoolEntryField> PoolEntryFields =>
        [PoolEntryField.DisplayName, ProviderModelIdField, ProviderRefField];

    /// <summary>The example id the entry editor shows.</summary>
    /// <remarks>A model entry's id identifies the binding, so the placeholder is a model handle rather than a provider model name.</remarks>
    public override string EntryIdPlaceholder => "llm-model";

    /// <summary>Attaches the provider binding and the resolved provider to a matched reference.</summary>
    /// <remarks>
    /// The provider reference the entry names is resolved by the same definition the config layer uses, through
    /// the context's cross-type lookup, so both sides of the pairing get the same qualification, scope, and
    /// membership checks. A provider the context cannot resolve makes the model reference invalid rather than
    /// leaving a half-filled dispatch target.
    /// </remarks>
    /// <param name="reference">The reference being resolved, carrying only the qualified pool entry id.</param>
    /// <param name="entry">The pool entry whose id matched the reference.</param>
    /// <param name="context">The resolution context, for the provider lookup.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>A valid result carrying the reference with its provider binding and provider set, or an invalid result naming the unresolved provider. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    protected override async Task<PoolValidationResult> ResolveAsync(
        ModelRef reference,
        PoolEntry entry,
        PoolResolutionContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string? providerReferenceId = entry.Properties?.GetValueOrDefault(ProviderRefKey);

        if (string.IsNullOrWhiteSpace(providerReferenceId))
        {
            return PoolValidationResult.Invalid(
                $"Model entry '{entry.Id}' names no provider. Choose one in the model's settings.");
        }

        IReadOnlyList<PoolEntry> providerEntries = await context.GetEntriesAsync(
            nameof(ProviderRef), context.Scope, cancellationToken);

        PoolResolutionContext providerContext = new(
            nameof(ProviderRef), context.Scope, providerEntries, context.GetEntriesAsync);

        ProviderPoolTypeDefinition providerDefinition = new();
        ProviderRef providerReference = new() { PoolEntryId = providerReferenceId };

        PoolValidationResult providerResult = await providerDefinition.ValidateAsync(
            providerReference, providerContext, cancellationToken);

        if (!providerResult.IsValid)
        {
            return PoolValidationResult.Invalid(
                $"Model entry '{entry.Id}' names provider '{providerReferenceId}', which does not resolve: {providerResult.Error}");
        }

        ModelRef resolved = reference with
        {
            ProviderModelId = entry.Properties?.GetValueOrDefault(ProviderModelIdKey) ?? entry.Id,
            Provider = (ProviderRef)providerResult.ResolvedValue!
        };

        return PoolValidationResult.Valid(resolved);
    }
}
