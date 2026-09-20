namespace Spondere.Abstractions.Types;

// One entry in a pool. Id is the match key for validation.
// Properties carry functional data for cache hashing (D-CS-037).
public sealed record PoolEntry
{
    public required string Id { get; init; }

    public IReadOnlyDictionary<string, string>? Properties { get; init; }
}