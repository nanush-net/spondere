using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;

namespace Spondere.Abstractions.Nodes;

/// <summary>Reads a node's input ports and accumulates what is missing.</summary>
/// <remarks>
/// Chain one <see cref="GetFirst{T}"/> or <see cref="GetAll{T}"/>call per input port, then read <see cref="Fail"/>. The reader accumulates
/// every failure instead of stopping at the first, so one pass reports every missing input.
/// </remarks>
public sealed class InputReader
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<object?>> _inputs;
    private readonly NodeDefaults? _defaults;
    private readonly List<string> _failures = [];

    /// <summary>Creates a reader over a set of inputs.</summary>
    /// <param name="inputs">Inputs keyed by port name.</param>
    /// <param name="defaults">The node's declared defaults, or null when the node declares none. A default fills in for an absent port.</param>
    public InputReader(IReadOnlyDictionary<string, IReadOnlyList<object?>> inputs, NodeDefaults? defaults = null)
    {
        _inputs = inputs;
        _defaults = defaults;
    }

    /// <summary>Reads one input port.</summary>
    /// <remarks>
    /// Resolution order: the port's delivered value, then the node's default for the port. When neither
    /// exists, a required port records a failure and <paramref name="value"/> is set to null, and a
    /// non-required port sets <paramref name="value"/> to null without recording a failure.
    /// </remarks>
    /// <typeparam name="T">The graph type carried on the port.</typeparam>
    /// <param name="port">The port to read.</param>
    /// <param name="value">The port's value, the node's default, or null when neither exists.</param>
    /// <param name="failMessage">Message to record instead of the derived one, or null to record the derived message.</param>
    /// <returns>The reader, for chaining. Never null.</returns>
    public InputReader GetFirst<T>(InputPort<T> port, out T value, string? failMessage = null)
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

    /// <summary>Reads every value delivered to a multi-input port.</summary>
    /// <remarks>
    /// Resolution order: the port's delivered values, then the node's default for the port. When neither
    /// exists, a required port records a failure and <paramref name="values"/> is set to an empty list, and a
    /// non-required port sets <paramref name="values"/> to an empty list without recording a failure.
    /// </remarks>
    /// <typeparam name="T">The graph type carried on the port.</typeparam>
    /// <param name="port">The port to read.</param>
    /// <param name="values">The port's delivered values in delivery order, the node's default as a single-item list, or an empty list when neither exists.</param>
    /// <param name="failMessage">Message to record instead of the derived one, or null to record the derived message.</param>
    /// <returns>The reader, for chaining. Never null.</returns>
    public InputReader GetAll<T>(InputPort<T> port, out IReadOnlyList<T> values, string? failMessage = null)
        where T : class, IGraphType
    {
        if (_inputs.TryGetValue(port.Name, out IReadOnlyList<object?>? delivered)
            && delivered.Count > 0
            && delivered.All(item => item is T))
        {
            values = delivered.Cast<T>().ToList();
            return this;
        }

        if (_defaults is not null
            && _defaults.Values.TryGetValue(port.Name, out object? fallback)
            && fallback is T defaulted)
        {
            values = [defaulted];
            return this;
        }

        values = [];

        if (port.Required)
        {
            string message = failMessage ?? $"Missing required input '{port.Name}'.";
            _failures.Add(message);
        }

        return this;
    }

    /// <summary>The accumulated read failures.</summary>
    /// <value>Null when no failure was recorded. Otherwise a failed result whose reason joins every recorded message.</value>
    public NodeResult? Fail =>
        _failures.Count == 0 ? null : NodeResult.Fail(string.Join("; ", _failures));
}
