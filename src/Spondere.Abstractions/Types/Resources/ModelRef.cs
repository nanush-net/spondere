namespace Spondere.Abstractions.Types.Resources;

/// <summary>A model reference: which model to invoke and where it is served.</summary>
/// <remarks>
/// A profile carries intent only: the qualified entry id. Pool validation fills the provider binding and the
/// endpoint from the matched entry, so the resolved value is the complete dispatch target - the provider model
/// id, the base URL, the adapter key, and the scope. The dispatcher reads nothing else.
/// </remarks>
public sealed record ModelRef : IGraphType, IPoolReference
{
    /// <summary>The qualified id of the model pool entry this reference names.</summary>
    /// <value><c>local/&lt;entry-id&gt;</c> or <c>server/&lt;entry-id&gt;</c>. Empty when the value is not a reference.</value>
    public required string PoolEntryId { get; init; }

    /// <summary>The provider's binding for the model.</summary>
    /// <value>Filled by pool validation. Empty in a profile.</value>
    public string ProviderModelId { get; init; } = "";

    /// <summary>The endpoint that serves this model.</summary>
    /// <value>Filled by pool validation: the endpoint entry the model entry names, itself resolved. Null in a profile.</value>
    public EndpointRef? Endpoint { get; init; }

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
