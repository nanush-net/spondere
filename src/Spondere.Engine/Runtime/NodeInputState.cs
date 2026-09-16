namespace Spondere.Engine.Runtime;

internal sealed class NodeInputState
{
    private readonly string _nodeId;
    private readonly IReadOnlyList<string> _inputPorts;
    private readonly HashSet<string> _satisfiedPorts = [];
    private bool _satisfied;

    internal Action<string>? Satisfied;

    internal NodeInputState(string nodeId, IReadOnlyList<string> inputPorts)
    {
        _nodeId = nodeId;
        _inputPorts = inputPorts;
    }

    internal void OnBufferSatisfied(string portName)
    {
        _satisfiedPorts.Add(portName);

        bool allPortsSatisfied = _satisfiedPorts.Count >= _inputPorts.Count;
        TryBecomeSatisfied(allPortsSatisfied);
    }

    internal void FireTrigger()
    {
        Satisfied?.Invoke(_nodeId);
        _satisfiedPorts.Clear();
    }

    internal void Reset()
    {
        _satisfiedPorts.Clear();
        _satisfied = false;
    }

    private void TryBecomeSatisfied(bool allPortsSatisfied)
    {
        if (_satisfied || !allPortsSatisfied)
            return;

        _satisfied = true;
        Satisfied?.Invoke(_nodeId);
    }
}
