namespace Spondere.Core.Persistence;

// Filter criteria for Store<T>.ListAsync. v1: simple key-value pairs
// matched as equality. The future extension is a richer query model
// with visibility and access predicates.
public sealed record StoreFilter
{
    public IReadOnlyDictionary<string, string> Predicates { get; }

    public StoreFilter(IReadOnlyDictionary<string, string> predicates)
    {
        Predicates = predicates;
    }
}