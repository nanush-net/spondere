using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Inference;

/// <summary>Defines the endpoint pool: its entry fields and how an endpoint reference resolves.</summary>
/// <remarks>
/// An endpoint entry carries which adapter serializes the dispatch. A profile stores only the entry id, so
/// resolution reads the entry's adapter key and attaches it to the reference, together with the scope the entry
/// was found in. The connection target — the base URL and the credential — lives on the provider the model
/// names; this type carries neither.
/// </remarks>
public sealed class EndpointPoolTypeDefinition : PoolTypeDefinition<EndpointRef>
{
    /// <summary>The entry property holding the adapter key.</summary>
    private const string AdapterKeyKey = "adapter_key";

    private static readonly PoolEntryField AdapterKeyField = new()
    {
        Key = AdapterKeyKey,
        Label = "Adapter",
        Tooltip = "Which wire format this endpoint speaks. Only adapters registered with the running host are offered.",
        Required = true,
        Widget = Widget.AdapterKey
    };

    /// <summary>The entry properties an endpoint entry declares.</summary>
    /// <remarks>Declared in display order: the friendly label, then the adapter.</remarks>
    public override IReadOnlyList<PoolEntryField> PoolEntryFields =>
        [PoolEntryField.DisplayName, AdapterKeyField];

    /// <summary>The example id the entry editor shows.</summary>
    /// <remarks>
    /// A short handle, not an address. An id that looked like a URL invited users to type one here - which then
    /// could not be used as a file name.
    /// </remarks>
    public override string EntryIdPlaceholder => "endpoint-placeholder";

    /// <summary>Attaches the entry's adapter key to a matched reference.</summary>
    /// <remarks>
    /// The scope comes from the resolution context rather than from the entry, because the entry is found
    /// inside the scope being resolved. An entry with no adapter key is refused here rather than resolved into a
    /// dispatch the host cannot serialize.
    /// </remarks>
    /// <param name="reference">The reference being resolved, carrying only the qualified pool entry id.</param>
    /// <param name="entry">The pool entry whose id matched the reference.</param>
    /// <param name="context">The resolution context, which carries the scope.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>A valid result carrying the reference with its adapter key and scope set. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    protected override Task<PoolValidationResult> ResolveAsync(
        EndpointRef reference,
        PoolEntry entry,
        PoolResolutionContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string? adapterKey = entry.Properties?.GetValueOrDefault(AdapterKeyKey);

        if (string.IsNullOrWhiteSpace(adapterKey))
        {
            return Task.FromResult(PoolValidationResult.Invalid(
                $"Endpoint entry '{entry.Id}' names no adapter. Choose one in the endpoint's settings."));
        }

        EndpointRef resolved = reference with
        {
            AdapterKey = adapterKey,
            Scope = context.Scope
        };

        return Task.FromResult(PoolValidationResult.Valid(resolved));
    }
}
