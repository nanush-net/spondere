namespace Spondere.Abstractions.Ports;

public enum PortDirection
{
    Input,

    Output
}

public enum ConvergenceSemantics
{
    And,

    Or
}

public enum NodeStatus
{
    Completed,

    Failed
}