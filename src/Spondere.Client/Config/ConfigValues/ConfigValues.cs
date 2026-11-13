namespace Spondere.Client.Config;

/// <summary>The resolved values for a graph's config-surfaced inputs.</summary>
/// <remarks>
/// Keyed by the node id and input name joined by a dot. A value is a deserialized CLR object for an embedded
/// input, or a validated reference for a pool input.
/// The runtime injects these values into a node's context for the inputs the node did not receive on a port.
/// </remarks>
public sealed record ConfigValues
{
    /// <summary>The resolved values, keyed by config key.</summary>
    /// <value>Empty when no input resolved. Never null.</value>
    public IReadOnlyDictionary<string, object> Values { get; }

    /// <summary>Creates the resolved config values.</summary>
    /// <param name="values">Resolved values keyed by config key.</param>
    public ConfigValues(IReadOnlyDictionary<string, object> values)
    {
        Values = values;
    }
}
