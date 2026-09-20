namespace Spondere.Config;

// Resolved config values for a graph's config-surfaced inputs.
// Keyed by <node-id>.<input-name>. Values are deserialized CLR objects
// (free-form) or validated references (pool). Consumed by GraphRuntime
// to inject into NodeContext for unconnected inputs (D-GE-010).
public sealed record ResolvedConfig
{
    public IReadOnlyDictionary<string, object> Values { get; }

    public ResolvedConfig(IReadOnlyDictionary<string, object> values)
    {
        Values = values;
    }
}