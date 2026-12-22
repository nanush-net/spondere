namespace Spondere.Abstractions.Types.Resources;

/// <summary>A model reference: which model to invoke and where it is served.</summary>
/// <remarks>
/// A profile carries intent only: the qualified entry id. Pool validation fills the provider binding and the
/// provider from the matched entry, so the resolved value is the model half of the dispatch target — the
/// provider model id and the provider to reach it through. The endpoint the request travels through is bound by
/// the graph, not by the model.
/// </remarks>
public sealed record ModelRef : IGraphType, IPoolReference
{
    /// <summary>The qualified id of the model pool entry this reference names.</summary>
    /// <value><c>client/&lt;entry-id&gt;</c> or <c>server/&lt;entry-id&gt;</c>. Empty when the value is not a reference.</value>
    public required string PoolEntryId { get; init; }

    /// <summary>The provider's binding for the model.</summary>
    /// <value>Filled by pool validation. Empty in a profile.</value>
    public string ProviderModelId { get; init; } = "";

    /// <summary>The provider that serves this model.</summary>
    /// <value>Filled by pool validation: the provider entry the model entry names, itself resolved. Null in a profile.</value>
    public ProviderRef? Provider { get; init; }

    /// <summary>The type metadata for the reference.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(ModelRef),
            DisplayName = "Models",
            SupportsPool = true,
            SupportsEmbedded = false
        };

    /// <summary>Formats the reference as its qualified entry id.</summary>
    /// <returns>The qualified entry id. Never null.</returns>
    public override string ToString() => PoolEntryId;
}
