namespace Spondere.Abstractions.Nodes;

/// <summary>A node author's default values for free-form inputs.</summary>
/// <remarks>
/// Defaults are visible data on the node, not values hidden inside an execution method. A default applies
/// only to an input that is not connected; a connected input overrides it.
/// The values are CLR objects; conversion to JSON happens at the config pipeline boundary.
/// Defaults are node data, not graph data, so they do not contribute to the graph hash.
/// </remarks>
public sealed record NodeDefaults
{
    /// <summary>The default value per port name.</summary>
    /// <value>One entry per port with a default. Empty when the node declares no default.</value>
    public required IReadOnlyDictionary<string, object?> Values { get; init; }

    /// <summary>Starts a builder for a set of defaults.</summary>
    /// <returns>A builder. Chain <see cref="DefaultsBuilder.SetDefault{T}"/> calls, then call <see cref="DefaultsBuilder.Build"/>. Never null.</returns>
    public static DefaultsBuilder Create() => new();
}
