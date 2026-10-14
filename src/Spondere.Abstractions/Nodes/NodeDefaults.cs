namespace Spondere.Abstractions.Nodes;

// Node author's default values for free-form inputs. Visible data, not hidden
// in ExecuteAsync. Parallel to NodeDescriptor. Values are CLR objects - the
// JSON conversion happens at the config pipeline boundary, not here.
// Not in graph hash (node data, not graph data).
public sealed record NodeDefaults
{
    public required IReadOnlyDictionary<string, object?> Values { get; init; }

    public static DefaultsBuilder Create() => new();
}