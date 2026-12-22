using Spondere.Abstractions.Infrastructure;

namespace Spondere.Abstractions.Types.Resources;

/// <summary>An endpoint reference: which adapter serializes the dispatch.</summary>
/// <remarks>
/// A profile carries intent only: the qualified entry id. Pool validation fills the adapter key and scope from
/// the matched entry, so the value a node receives is the complete protocol binding.
/// The connection target — the base URL and the credential — lives on the provider the model names; this
/// reference carries neither.
/// </remarks>
public sealed record EndpointRef : IGraphType, IPoolReference
{
    /// <summary>The qualified id of the endpoint pool entry this reference names.</summary>
    /// <value><c>client/&lt;entry-id&gt;</c> or <c>server/&lt;entry-id&gt;</c>. Empty when the value is not a reference.</value>
    public required string PoolEntryId { get; init; }

    /// <summary>The key of the adapter that serializes the request.</summary>
    /// <value>Filled by pool validation. Empty in a profile.</value>
    public string AdapterKey { get; init; } = "";

    /// <summary>The pool scope the entry lives in.</summary>
    /// <value>Filled by pool validation. Meaningful only once resolved.</value>
    public ComponentScope Scope { get; init; }

    /// <summary>The type metadata for the reference.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(EndpointRef),
            DisplayName = "Endpoints",
            SupportsPool = true,
            SupportsEmbedded = false
        };

    /// <summary>Formats the reference as its qualified entry id.</summary>
    /// <returns>The qualified entry id. Never null.</returns>
    public override string ToString() => PoolEntryId;
}
