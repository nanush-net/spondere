namespace Spondere.Core.Config;

/// <summary>The values for a graph's config-surfaced inputs.</summary>
/// <remarks>
/// Keyed by the node id and the input name joined by a dot. A free-form value is a direct CLR object; a
/// pool value is a reference that carries intent and is not resolved here.
/// A profile is nested in an instance and never stands alone.
/// </remarks>
public sealed record Profile
{
    /// <summary>The values, keyed by config key.</summary>
    /// <value>Empty when the profile holds no value.</value>
    public IReadOnlyDictionary<string, ConfigEntry> Values { get; }

    /// <summary>Creates a profile.</summary>
    /// <param name="values">Values keyed by config key.</param>
    public Profile(IReadOnlyDictionary<string, ConfigEntry> values)
    {
        Values = values;
    }
}
