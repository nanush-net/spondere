namespace Spondere.Core.Config;

// Wraps a profile value with its source. The profile is a map of
// <node-id>.<input-name> -> ConfigEntry (D-CS-017, D-GE-028).
// Source decides which resolution path the resolver walks (D-GE-057).
public sealed record ConfigEntry
{
    public ConfigSource Source { get; }

    public object Value { get; }

    public ConfigEntry(ConfigSource source, object value)
    {
        Source = source;
        Value = value;
    }
}