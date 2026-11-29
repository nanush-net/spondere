using Spondere.Abstractions.Ports;

namespace Spondere.Client.Engine.Runtime;

/// <summary>Collects the values one input port receives until the port is satisfied.</summary>
/// <remarks>
/// Values arrive from the node's connected sources. The port is satisfied once every connected source has
/// delivered under And semantics, or on the first delivery under Or semantics. A persistent port survives a
/// completed run; a stopped run resets it with every other buffer.
/// </remarks>
internal sealed class InputBuffer
{
    private readonly string _nodeId;
    private readonly string _portName;
    private readonly ConvergenceSemantics _convergence;
    private readonly int _connectedSourceCount;
    private readonly bool _persistAcrossRuns;
    private readonly List<(object?, int?)> _payloads = [];
    private readonly HashSet<string> _doneSourceIds = [];
    private bool _satisfied;

    internal string NodeId => _nodeId;

    internal string PortName => _portName;

    /// <summary>Invoked with the node id and port name when the port is satisfied.</summary>
    internal Action<string, string>? Satisfied;

    internal InputBuffer(string nodeId, string portName, ConvergenceSemantics convergence, int connectedSourceCount, bool persistAcrossRuns)
    {
        _persistAcrossRuns = persistAcrossRuns;
        _nodeId = nodeId;
        _portName = portName;
        _convergence = convergence;
        _connectedSourceCount = connectedSourceCount;
    }

    /// <summary>Appends a value delivered by one connected source.</summary>
    /// <remarks>A port already satisfied in this round accepts further values without firing again.</remarks>
    /// <param name="sourceNodeId">Id of the node that delivered the value.</param>
    /// <param name="payload">The delivered value.</param>
    /// <exception cref="InvalidOperationException">The convergence semantics are not recognized.</exception>
    internal void Append(string sourceNodeId, (object?, int?) payload)
    {
        _payloads.Add(payload);
        _doneSourceIds.Add(sourceNodeId);

        if (_satisfied)
            return;

        bool satisfied = _convergence switch
        {
            ConvergenceSemantics.And => _doneSourceIds.Count >= _connectedSourceCount,
            ConvergenceSemantics.Or => _payloads.Count > 0,
            _ => throw new InvalidOperationException($"Unknown convergence semantics: {_convergence}")
        };

        if (satisfied)
        {
            _satisfied = true;
            Satisfied?.Invoke(_nodeId, _portName);
        }
    }

    /// <summary>Takes the values collected on the port and clears the round.</summary>
    /// <returns>The values collected, ordered by edge order with unordered edges first in delivery order. Empty when none arrived.</returns>
    internal IReadOnlyList<object?> Consume()
    {
        List<(object?, int?)> payloads = _payloads.ToList();

        _payloads.Clear();
        _doneSourceIds.Clear();
        _satisfied = false;

        return payloads
            .OrderBy(payload => payload.Item2 ?? int.MaxValue)
            .Select(payload => payload.Item1)
            .ToList();
    }

    /// <summary>Clears the buffer at the end of a run.</summary>
    /// <param name="includePersistent">False keeps a persistent buffer's values across a completed run; true resets every buffer.</param>
    internal void Reset(bool includePersistent)
    {
        if (!includePersistent && _persistAcrossRuns)
            return;

        _payloads.Clear();
        _doneSourceIds.Clear();
        _satisfied = false;
    }
}
