namespace Spondere.Abstractions.Types;

/// <summary>One entry in a pool.</summary>
public sealed record PoolEntry
{
    /// <summary>The entry's identity.</summary>
    /// <value>The match key validation uses.</value>
    public required string Id { get; init; }

    /// <summary>The entry's functional properties.</summary>
    /// <value>Null when the entry carries none. The properties feed cache hashing.</value>
    public IReadOnlyDictionary<string, string>? Properties { get; init; }
}
