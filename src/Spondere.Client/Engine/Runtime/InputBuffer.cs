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
    private bool _sticky;

    internal string NodeId => _nodeId;

    internal string PortName => _portName;

    /// <summary>Invoked with the node id, port name, and whether the buffer is sticky when the port is satisfied.</summary>
    internal Action<string, string, bool>? Satisfied;

    internal InputBuffer(string nodeId, string portName, ConvergenceSemantics convergence, int connectedSourceCount, bool persistAcrossRuns)
    {
        _persistAcrossRuns = persistAcrossRuns;
        _nodeId = nodeId;
        _portName = portName;
        _convergence = convergence;
        _connectedSourceCount = connectedSourceCount;
    }

    /// <summary>Appends a value delivered by one connected source.</summary>
    /// <remarks>A port already satisfied in this round accepts further values without firing again. A sticky delivery marks the buffer sticky, so the buffer survives consume for re-reads.</remarks>
    /// <param name="sourceNodeId">Id of the node that delivered the value.</param>
    /// <param name="payload">The delivered value.</param>
    /// <param name="sticky">Whether the delivering source is self-satisfied, marking the buffer sticky. Default false.</param>
    /// <exception cref="InvalidOperationException">The convergence semantics are not recognized.</exception>
    internal void Append(string sourceNodeId, (object?, int?) payload, bool sticky = false)
    {
        _payloads.Add(payload);
        _doneSourceIds.Add(sourceNodeId);

        if (sticky)
            _sticky = true;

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
            Satisfied?.Invoke(_nodeId, _portName, _sticky);
        }
    }

    /// <summary>Takes the values collected on the port and clears the round.</summary>
    /// <remarks>A sticky buffer copies instead of clearing: its payloads, source ids, and satisfied state survive the consume, so a downstream node re-reads the value on its next round.</remarks>
    /// <returns>The values collected, ordered by edge order with unordered edges first in delivery order. Empty when none arrived.</returns>
    internal IReadOnlyList<object?> Consume()
    {
        List<(object?, int?)> payloads = _payloads.ToList();

        if (_sticky)
            return SortPayloads(payloads);

        _payloads.Clear();
        _doneSourceIds.Clear();
        _satisfied = false;
        return SortPayloads(payloads);
    }

    private IReadOnlyList<object?> SortPayloads(List<(object?, int?)> payloads)
    {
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
        _sticky = false;
    }
}
