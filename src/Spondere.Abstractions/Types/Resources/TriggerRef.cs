namespace Spondere.Abstractions.Types.Resources;

/// <summary>A reference to a trigger definition in the trigger catalog.</summary>
/// <remarks>
/// A pool type: the reference carries the definition's id, and the pool holds the definitions themselves.
/// The pool's definition checks the id against the catalog's entries, so a reference names a definition that
/// exists on this machine.
/// </remarks>
public sealed record TriggerRef : IGraphType, IPoolReference
{
    /// <summary>The id of the trigger definition pool entry this reference names.</summary>
    public required string PoolEntryId { get; init; }

    /// <summary>The type metadata for the reference.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(TriggerRef),
            SupportsPool = true,
            SupportsEmbedded = false
        };
}
