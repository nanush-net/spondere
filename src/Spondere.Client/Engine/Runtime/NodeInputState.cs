namespace Spondere.Client.Engine.Runtime;

/// <summary>Tracks when one node has received every input it needs to start.</summary>
/// <remarks>
/// A node starts once every one of its input ports is satisfied, or immediately when it has no input port. A
/// node is satisfied once per start: after it fires, the state waits for the next round.
/// A port fed by a self-satisfied source is sticky: it counts as satisfied every round, so only the node's
/// dynamic inputs gate its firing.
/// </remarks>
internal sealed class NodeInputState
{
    private readonly string _nodeId;
    private readonly IReadOnlyList<string> _inputPorts;
    private readonly HashSet<string> _satisfiedPorts = [];
    private readonly HashSet<string> _stickyPorts = [];
    private bool _satisfied;

    /// <summary>Invoked with the node id when the node is ready to start.</summary>
    internal Action<string>? Satisfied;

    internal NodeInputState(string nodeId, IReadOnlyList<string> inputPorts)
    {
        _nodeId = nodeId;
        _inputPorts = inputPorts;
    }

    /// <summary>Records that one input port is satisfied.</summary>
    /// <remarks>The node fires when every input port is satisfied. A node already satisfied in this round does not fire again. A sticky port is recorded separately, so it stays satisfied across rounds.</remarks>
    /// <param name="portName">Name of the satisfied port.</param>
    /// <param name="sticky">Whether the port's buffer is sticky, so the port counts as satisfied every round.</param>
    internal void OnBufferSatisfied(string portName, bool sticky)
    {
        if (sticky)
            _stickyPorts.Add(portName);
        else
            _satisfiedPorts.Add(portName);

        bool allPortsSatisfied = _satisfiedPorts.Count + _stickyPorts.Count >= _inputPorts.Count;
        TryBecomeSatisfied(allPortsSatisfied);
    }

    /// <summary>Starts the node from a trigger and begins a new round.</summary>
    internal void FireTrigger() => StartNow();

    /// <summary>Starts the node from a seed and begins a new round.</summary>
    internal void Seed() => StartNow();

    /// <summary>Clears the state for a new round.</summary>
    /// <remarks>Sticky ports stay satisfied across rounds, so they are kept until the run ends.</remarks>
    internal void Reset()
    {
        _satisfiedPorts.Clear();
        _satisfied = false;
    }

    /// <summary>Clears the sticky ports at the end of a run.</summary>
    internal void ClearStickyPorts() => _stickyPorts.Clear();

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
