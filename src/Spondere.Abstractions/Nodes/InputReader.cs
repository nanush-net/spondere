using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;

namespace Spondere.Abstractions.Nodes;

// Fluent input reader. Chain Get() calls for each input port, then check Fail.
// Accumulates all failures (does not short-circuit) so the node author sees
// every missing input in one pass. For an absent port the node's declared
// default fills in when one exists; otherwise a required port adds a failure
// and a non-required port sets out to null! silently.
public sealed class InputReader
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<object?>> _inputs;
    private readonly NodeDefaults? _defaults;
    private readonly List<string> _failures = [];

    public InputReader(IReadOnlyDictionary<string, IReadOnlyList<object?>> inputs, NodeDefaults? defaults = null)
    {
        _inputs = inputs;
        _defaults = defaults;
    }

    // Reads a required or optional input. The port's value when present; else
    // the node default declared for the port when one exists; else, for a
    // required port, a failure, and for a non-required port, out set to null!
    // silently. The failMessage overrides the auto-derived message when provided.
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

        if (_defaults is not null
            && _defaults.Values.TryGetValue(port.Name, out object? fallback)
            && fallback is T defaulted)
        {
            value = defaulted;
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
