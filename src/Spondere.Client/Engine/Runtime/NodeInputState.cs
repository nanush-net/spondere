namespace Spondere.Client.Engine.Runtime;

/// <summary>Tracks when one node has received every connected input it needs to start.</summary>
/// <remarks>
/// The state is built from the graph's edges, so only connected input ports are tracked. The node starts once
/// every connected input port is satisfied. A node with no connected input ports never becomes satisfied on
/// its own; only a trigger starts it. A satisfied node is satisfied once per start; after it fires, the state
/// waits for the next round.
/// </remarks>
internal sealed class NodeInputState
{
    private readonly string _nodeId;
    private readonly IReadOnlyList<string> _inputPorts;
    private readonly HashSet<string> _satisfiedPorts = [];
    private bool _satisfied;

    /// <summary>Invoked with the node id when the node is ready to start.</summary>
    internal Action<string>? Satisfied;

    internal NodeInputState(string nodeId, IReadOnlyList<string> inputPorts)
    {
        _nodeId = nodeId;
        _inputPorts = inputPorts;
    }

    /// <summary>Records that one input port is satisfied.</summary>
    /// <remarks>The node fires when every connected input port is satisfied. A node already satisfied in this round does not fire again.</remarks>
    /// <param name="portName">Name of the satisfied port.</param>
    internal void OnBufferSatisfied(string portName)
    {
        _satisfiedPorts.Add(portName);

        TryBecomeSatisfied(_satisfiedPorts.Count >= _inputPorts.Count);
    }

    /// <summary>Starts the node from a trigger and begins a new round.</summary>
    internal void FireTrigger() => StartNow();

    /// <summary>Clears the state for a new round.</summary>
    internal void Reset()
    {
        _satisfiedPorts.Clear();
        _satisfied = false;
    }

    private void StartNow()
    {
        Satisfied?.Invoke(_nodeId);
        _satisfiedPorts.Clear();
    }

    private void TryBecomeSatisfied(bool allPortsSatisfied)
    {
        if (_satisfied || !allPortsSatisfied)
            return;

        _satisfied = true;
        Satisfied?.Invoke(_nodeId);
    }
}
