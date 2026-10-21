using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Inference;

/// <summary>Defines the model pool: its entry fields and how a model reference resolves.</summary>
/// <remarks>
/// A model entry carries the provider's binding and names the endpoint that serves it. A profile stores only
/// the entry id, so resolution reads the entry's provider model id, resolves the endpoint entry the model
/// entry names, and attaches both to the reference. The result is the complete dispatch target.
/// A provider model id is provider-specific, so a model names exactly one endpoint rather than being paired
/// with one per graph.
/// </remarks>
public sealed class ModelPoolTypeDefinition : PoolTypeDefinition<ModelRef>
{
    /// <summary>The entry property holding the provider's model name.</summary>
    public const string ProviderModelIdKey = "provider_model_id";

    /// <summary>The entry property naming the endpoint entry.</summary>
    public const string EndpointRefKey = "endpoint_ref";

    private static readonly PoolEntryField ProviderModelIdField = new()
    {
        Key = ProviderModelIdKey,
        Label = "Provider model id",
        Tooltip = "The exact model name the inference provider endpoint expects. This is what gets sent to the inference engine/server.",
        Placeholder = "llama3:latest"
    };

    private static readonly PoolEntryField EndpointRefField = new()
    {
        Key = EndpointRefKey,
        Label = "Endpoint",
        Tooltip = "Where this model is served. Only endpoints in the same pool scope are offered.",
        Required = true,
        Widget = Widget.PoolEntry,
        TargetTypeName = nameof(EndpointRef)
    };

    /// <summary>The entry properties a model entry declares.</summary>
    /// <remarks>Declared in display order: the friendly label, the provider binding, then the endpoint.</remarks>
    public override IReadOnlyList<PoolEntryField> PoolEntryFields =>
        [PoolEntryField.DisplayName, ProviderModelIdField, EndpointRefField];

    /// <summary>The example id the entry editor shows.</summary>
    /// <remarks>A model entry's id identifies the binding, so the placeholder is a model handle rather than a provider model name.</remarks>
    public override string EntryIdPlaceholder => "llm-model";

    /// <summary>Attaches the provider binding and the resolved endpoint to a matched reference.</summary>
    /// <remarks>
    /// The endpoint reference the entry names is resolved by the same definition the config layer uses, through
    /// the context's cross-type lookup, so both sides of the pairing get the same qualification, scope, and
    /// membership checks. An endpoint the context cannot resolve makes the model reference invalid rather than
    /// leaving a half-filled dispatch target.
    /// </remarks>
    /// <param name="reference">The reference being resolved, carrying only the qualified pool entry id.</param>
    /// <param name="entry">The pool entry whose id matched the reference.</param>
    /// <param name="context">The resolution context, for the endpoint lookup.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>A valid result carrying the reference with its provider binding and endpoint set, or an invalid result naming the unresolved endpoint. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    protected override async Task<PoolValidationResult> ResolveAsync(
        ModelRef reference,
        PoolEntry entry,
        PoolResolutionContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string? endpointReferenceId = entry.Properties?.GetValueOrDefault(EndpointRefKey);

        if (string.IsNullOrWhiteSpace(endpointReferenceId))
        {
            return PoolValidationResult.Invalid(
                $"Model entry '{entry.Id}' names no endpoint. Choose one in the model's settings.");
        }

        IReadOnlyList<PoolEntry> endpointEntries = await context.GetEntriesAsync(
            nameof(EndpointRef), context.Scope, cancellationToken);

        PoolResolutionContext endpointContext = new(
            nameof(EndpointRef), context.Scope, endpointEntries, context.GetEntriesAsync);

        EndpointPoolTypeDefinition endpointDefinition = new();
        EndpointRef endpointReference = new() { PoolEntryId = endpointReferenceId };

        PoolValidationResult endpointResult = await endpointDefinition.ValidateAsync(
            endpointReference, endpointContext, cancellationToken);

        if (!endpointResult.IsValid)
        {
            return PoolValidationResult.Invalid(
                $"Model entry '{entry.Id}' names endpoint '{endpointReferenceId}', which does not resolve: {endpointResult.Error}");
        }

        ModelRef resolved = reference with
        {
            ProviderModelId = entry.Properties?.GetValueOrDefault(ProviderModelIdKey) ?? entry.Id,
            Endpoint = (EndpointRef)endpointResult.ResolvedValue!
        };

        return PoolValidationResult.Valid(resolved);
    }
}
