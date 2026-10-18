namespace Spondere.Core.Persistence;

/// <summary>The filter criteria for a store list operation.</summary>
/// <remarks>Key and value pairs are matched as equality. A richer query model with visibility and access predicates is not built yet.</remarks>
public sealed record EntityStoreFilter
{
    /// <summary>The predicates to match, keyed by property name.</summary>
    public IReadOnlyDictionary<string, string> Predicates { get; }

    /// <summary>Creates a store filter.</summary>
    /// <param name="predicates">Predicates to match, keyed by property name.</param>
    public EntityStoreFilter(IReadOnlyDictionary<string, string> predicates)
    {
        Predicates = predicates;
    }
}
