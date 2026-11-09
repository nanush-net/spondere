using Spondere.Core.Config;

namespace Spondere.Client.Config;

/// <summary>The config-surfaced inputs of one graph.</summary>
/// <remarks>The collection of every config-surfaced input across every node in the graph.</remarks>
public sealed record ConfigSurface
{
    /// <summary>The graph's config-surfaced inputs.</summary>
    public IReadOnlyList<ConfigInput> Inputs { get; }

    /// <summary>Creates a config surface.</summary>
    /// <param name="inputs">The graph's config-surfaced inputs.</param>
    public ConfigSurface(IReadOnlyList<ConfigInput> inputs)
    {
        Inputs = inputs;
    }
}
