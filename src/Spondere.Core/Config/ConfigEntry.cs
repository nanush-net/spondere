namespace Spondere.Core.Config;

/// <summary>A profile value together with the source it resolves through.</summary>
/// <remarks>
/// A profile maps a config key to one of these entries. The entry's source decides which resolution path
/// the resolver walks.
/// </remarks>
public sealed record ConfigEntry
{
    /// <summary>The source the value resolves through.</summary>
    public ConfigSource Source { get; }

    /// <summary>The authored value.</summary>
    public object Value { get; }

    /// <summary>Creates a config entry.</summary>
    /// <param name="source">Source the value resolves through.</param>
    /// <param name="value">Authored value.</param>
    public ConfigEntry(ConfigSource source, object value)
    {
        Source = source;
        Value = value;
    }
}
