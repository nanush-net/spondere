namespace Spondere.Abstractions.Ports;

/// <summary>The direction of a port.</summary>
public enum PortDirection
{
    /// <summary>The port receives values.</summary>
    Input,

    /// <summary>The port produces values.</summary>
    Output
}

/// <summary>How an input port converges values from multiple connected sources.</summary>
public enum ConvergenceSemantics
{
    /// <summary>The node starts once every connected source has delivered a value.</summary>
    And,

    /// <summary>The node starts on the first delivered value.</summary>
    Or
}

/// <summary>The outcome of a node execution.</summary>
public enum NodeStatus
{
    /// <summary>The node produced its outputs.</summary>
    Completed,

    /// <summary>The node did not produce outputs and carries a reason.</summary>
    Failed
}
