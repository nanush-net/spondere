namespace Spondere.Core.Config;

// The value map for a graph's config-surfaced inputs (D-CS-017).
// Keyed by <node-id>.<input-name> (D-GE-028). Free-form values are
// direct CLR objects; pool values are references (intent, not resolved).
// Nested in Instance, never standalone (D-CS-017).
public sealed record Profile
{
    public IReadOnlyDictionary<string, ConfigEntry> Values { get; }

    public Profile(IReadOnlyDictionary<string, ConfigEntry> values)
    {
        Values = values;
    }
}