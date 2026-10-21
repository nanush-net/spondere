using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Inference;

/// <summary>Defines the endpoint pool: its entry fields and how an endpoint reference resolves.</summary>
/// <remarks>
/// An endpoint entry carries where requests go and which adapter serializes them. A profile stores only the
/// entry id, so resolution reads the entry's base URL and adapter key and attaches them to the reference,
/// together with the scope the entry was found in.
/// The credential is deliberately not an entry field: it is stored outside the pool, keyed by the entry id,
/// so a pool file is never a secret.
/// </remarks>
public sealed class EndpointPoolTypeDefinition : PoolTypeDefinition<EndpointRef>
{
    /// <summary>The entry property holding the base URL.</summary>
    public const string BaseUrlKey = "base_url";

    /// <summary>The entry property holding the adapter key.</summary>
    public const string AdapterKeyKey = "adapter_key";

    private static readonly PoolEntryField BaseUrlField = new()
    {
        Key = BaseUrlKey,
        Label = "Base URL",
        Tooltip = "The address requests are sent to. The adapter appends its own API path.",
        Placeholder = "http://localhost:11434",
        Required = true
    };

    private static readonly PoolEntryField AdapterKeyField = new()
    {
        Key = AdapterKeyKey,
        Label = "Adapter",
        Tooltip = "Which wire format this endpoint speaks. Only adapters registered with the running host are offered.",
        Required = true,
        Widget = Widget.AdapterKey
    };

    /// <summary>The entry properties an endpoint entry declares.</summary>
    /// <remarks>Declared in display order: the friendly label, the address, then the adapter.</remarks>
    public override IReadOnlyList<PoolEntryField> PoolEntryFields =>
        [PoolEntryField.DisplayName, BaseUrlField, AdapterKeyField];

    /// <summary>The example id the entry editor shows.</summary>
    /// <remarks>
    /// A short handle, not an address. The address is the next field down, and an id that looked like a URL
    /// invited users to type one here - which then could not be used as a file name.
    /// </remarks>
    public override string EntryIdPlaceholder => "provider-placeholder";

    /// <summary>Attaches the entry's base URL and adapter key to a matched reference.</summary>
    /// <remarks>
    /// The scope comes from the resolution context rather than from the entry, because the entry is found
    /// inside the scope being resolved. A missing base URL or adapter key leaves the member empty; validation
    /// refuses such a reference before resolution runs.
    /// </remarks>
    /// <param name="reference">The reference being resolved, carrying only the qualified pool entry id.</param>
    /// <param name="entry">The pool entry whose id matched the reference.</param>
    /// <param name="context">The resolution context, which carries the scope.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>A valid result carrying the reference with its base URL, adapter key, and scope set. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    protected override Task<PoolValidationResult> ResolveAsync(
        EndpointRef reference,
        PoolEntry entry,
        PoolResolutionContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string? baseUrl = entry.Properties?.GetValueOrDefault(BaseUrlKey);
        string? adapterKey = entry.Properties?.GetValueOrDefault(AdapterKeyKey);

        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return Task.FromResult(PoolValidationResult.Invalid(
                $"Endpoint entry '{entry.Id}' has no base URL. Add one in the endpoint's settings."));
        }

        if (string.IsNullOrWhiteSpace(adapterKey))
        {
            return Task.FromResult(PoolValidationResult.Invalid(
                $"Endpoint entry '{entry.Id}' names no adapter. Choose one in the endpoint's settings."));
        }

        EndpointRef resolved = reference with
        {
            BaseUrl = baseUrl,
            AdapterKey = adapterKey,
            Scope = context.Scope
        };

        return Task.FromResult(PoolValidationResult.Valid(resolved));
    }
}
