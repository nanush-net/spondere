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
        Tooltip = "The address requests are sent to. The adapter appends its own API path. Absolute path - requires http:// or https://",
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

    /// <summary>Rewrites an endpoint entry's base URL into the form requests are sent with.</summary>
    /// <remarks>
    /// Applied when an entry is written, so the pool file holds the address that is actually used rather than the
    /// one that was typed. An entry of another type is returned untouched.
    /// </remarks>
    /// <param name="entry">The entry being written.</param>
    /// <returns>The entry carrying the normalized base URL, or the entry unchanged. Never null.</returns>
    /// <exception cref="InvalidOperationException">The base URL is not an address, or it is plaintext and not loopback.</exception>
    public static PoolEntry NormalizeEntry(PoolEntry entry)
    {
        if (entry.Properties is null
            || !entry.Properties.TryGetValue(BaseUrlKey, out string? baseUrl)
            || string.IsNullOrWhiteSpace(baseUrl))
        {
            return entry;
        }

        Dictionary<string, string> properties = new(entry.Properties)
        {
            [BaseUrlKey] = NormalizeBaseUrl(entry.Id, baseUrl)
        };

        return entry with { Properties = properties };
    }

    /// <summary>Rewrites a base URL into an absolute address, refusing one that would travel in the clear.</summary>
    /// <remarks>
    /// A user types an address, not a URI - <c>api.provider.com</c> is what a browser bar accepts and what this
    /// field accepts too. A missing scheme is completed from the host: an address on this machine names a local
    /// server, which serves no certificate, so it gets http; anything else gets https, the safe reading of an
    /// address that named no protocol.
    /// <para>
    /// A URL that carries no TLS is refused unless it stays on this machine. The endpoint's credential travels in
    /// a request header and the prompt travels in the body, so a plaintext request to a routable host puts both on
    /// the wire for anyone on the path. A local inference server has no certificate and never crosses a network,
    /// which is why loopback is the one case where http is allowed.
    /// </para>
    /// </remarks>
    /// <param name="entryId">The entry whose base URL this is, named in a rejection.</param>
    /// <param name="baseUrl">The address as entered.</param>
    /// <returns>The absolute address. Never null.</returns>
    /// <exception cref="InvalidOperationException">The address is not a URL, or it is plaintext and not loopback.</exception>
    internal static string NormalizeBaseUrl(string entryId, string baseUrl)
    {
        string address = baseUrl.Trim();

        // "localhost:11434" parses as an absolute URI whose scheme is "localhost", so the scheme is completed
        // before parsing rather than repaired afterwards. The scheme itself is chosen from the host, so a bare
        // local address becomes a plaintext loopback URL rather than one no local server answers.
        if (!address.Contains("://", StringComparison.Ordinal))
            address = $"{(IsLoopbackAddress(address) ? "http" : "https")}://{address}";

        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? parsed))
            throw new InvalidOperationException(
                $"Endpoint '{entryId}' has a base URL that is not an address: '{baseUrl}'. "
                + "Expected something like 'https://api.provider.com'.");

        if (parsed.Scheme is not ("http" or "https"))
            throw new InvalidOperationException(
                $"Endpoint '{entryId}' has a base URL with the scheme '{parsed.Scheme}', which is neither http nor "
                + $"https: '{baseUrl}'.");

        if (parsed.Scheme == "http" && !parsed.IsLoopback)
            throw new InvalidOperationException(
                $"Endpoint '{entryId}' has a plaintext base URL '{baseUrl}', which is not on this machine. Requests "
                + "to it would carry the endpoint's credential and its prompt content over the network in the clear. "
                + "Use https, or point the entry at a local server.");

        return address;
    }

    /// <summary>Reports whether an address without a scheme names this machine.</summary>
    /// <remarks>
    /// The host is read before any scheme is attached, so the answer decides which scheme is attached. Anything
    /// that cannot be read as a loopback host is treated as remote, which is the choice that adds TLS rather than
    /// the one that removes it.
    /// </remarks>
    /// <param name="address">The address as entered, without a scheme.</param>
    /// <returns>True when the address names this machine.</returns>
    private static bool IsLoopbackAddress(string address)
    {
        return Uri.TryCreate($"http://{address}", UriKind.Absolute, out Uri? parsed) && parsed.IsLoopback;
    }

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
