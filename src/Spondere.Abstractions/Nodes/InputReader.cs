using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;

namespace Spondere.Abstractions.Nodes;

// Fluent input reader. Created via INodeContext.ReadInputs(). Chain Get() calls
// for each input port, then check Fail. Accumulates all failures (does not
// short-circuit) so the node author sees every missing input in one pass.
// Non-required ports that are absent set out to null! without adding a failure.
public sealed class InputReader
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<object?>> _inputs;
    private readonly List<string> _failures = [];

    public InputReader(IReadOnlyDictionary<string, IReadOnlyList<object?>> inputs)
    {
        _inputs = inputs;
    }

    // Reads a required or optional input. For required ports (port.Required = true),
    // absence adds a failure. For optional ports, absence sets out to null! silently.
    // The failMessage overrides the auto-derived message when provided.
    public InputReader Get<T>(InputPort<T> port, out T value, string? failMessage = null)
        where T : class, IGraphType
    {
        if (_inputs.TryGetValue(port.Name, out IReadOnlyList<object?>? values)
            && values.Count > 0
            && values[0] is T typed)
        {
            value = typed;
            return this;
        }

        value = null!;

        if (port.Required)
        {
            string message = failMessage ?? $"Missing required input '{port.Name}'.";
            _failures.Add(message);
        }

        return this;
    }

    // Null when no failures. When failures exist, returns a NodeResult.Fail with
    // all messages joined by "; ".
    public NodeResult? Fail =>
        _failures.Count == 0 ? null : NodeResult.Fail(string.Join("; ", _failures));
}