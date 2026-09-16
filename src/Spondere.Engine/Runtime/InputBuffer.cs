using Spondere.Abstractions.Ports;

namespace Spondere.Engine.Runtime;

internal sealed class InputBuffer
{
    private readonly string _nodeId;
    private readonly string _portName;
    private readonly ConvergenceSemantics _convergence;
    private readonly int _connectedSourceCount;
    private readonly bool _persistContent;
    private readonly List<object?> _payloads = [];
    private readonly HashSet<string> _doneSourceIds = []; // a source node that delivered its payload to this target
    private bool _satisfied;

    internal string NodeId => _nodeId;

    internal string PortName => _portName;

    internal Action<string, string>? Satisfied;

    internal InputBuffer(string nodeId, string portName, ConvergenceSemantics convergence, int connectedSourceCount, bool persistContent)
    {
        _persistContent = persistContent;
        _nodeId = nodeId;
        _portName = portName;
        _convergence = convergence;
        _connectedSourceCount = connectedSourceCount;
    }

    internal void Append(string sourceNodeId, object? payload)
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

    internal IReadOnlyList<object?> Consume()
    {
        List<object?> payloads = _payloads.ToList();
        _payloads.Clear();
        _doneSourceIds.Clear();
        _satisfied = false;
        return payloads;
    }

    // Run-end reset: persistent buffers survive a completed run (queue-node
    // content); an abort resets everything, persistence included.
    internal void Reset(bool includePersistent)
    {
        if (!includePersistent && _persistContent)
            return;

        _payloads.Clear();
        _doneSourceIds.Clear();
        _satisfied = false;
    }
}