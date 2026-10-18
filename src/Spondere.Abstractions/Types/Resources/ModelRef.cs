namespace Spondere.Abstractions.Types.Resources;

/// <summary>A model reference.</summary>
/// <remarks>
/// A profile carries intent only: the entry id. Pool validation fills the provider binding from the matched
/// entry.
/// </remarks>
public sealed record ModelRef : IGraphType, IPoolReference
{
    /// <summary>The id of the model pool entry this reference names.</summary>
    public required string PoolEntryId { get; init; }

    /// <summary>The provider's binding for the model.</summary>
    /// <value>Filled by pool validation. Empty in a profile.</value>
    public string ProviderModelId { get; init; } = "";

    /// <summary>The type metadata for the reference.</summary>
    public static TypeDefinition TypeDefinition =>
        new()
        {
            ClrType = typeof(ModelRef),
            SupportsPool = true,
            SupportsEmbedded = false
        };

    /// <summary>Formats the reference as its entry id.</summary>
    /// <returns>The entry id. Never null.</returns>
    public override string ToString() => PoolEntryId;
}
