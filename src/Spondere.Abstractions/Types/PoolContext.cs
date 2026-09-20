namespace Spondere.Abstractions.Types;

// D-CS-041: carries pool entries to validate against. Assembled by the
// resolver from the appropriate source (local: client app-data,
// server: server Store<T>). Both pool types produce the same shape.
public sealed record PoolContext
{
    public required PoolType PoolType { get; init; }

    public required IReadOnlyList<PoolEntry> Entries { get; init; }
}