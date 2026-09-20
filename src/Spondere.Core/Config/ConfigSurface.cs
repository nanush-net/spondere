namespace Spondere.Core.Config;

// The extracted config surface for a graph (D-GE-009).
// The collection of all config-surfaced inputs across all nodes.
public sealed record ConfigSurface
{
    public IReadOnlyList<ConfigInput> Inputs { get; }

    public ConfigSurface(IReadOnlyList<ConfigInput> inputs)
    {
        Inputs = inputs;
    }
}