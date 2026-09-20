namespace Spondere.Abstractions.Ports;

public sealed record PortDescriptor(
    string Name,
    string TypeName,
    PortDirection Direction,
    ConvergenceSemantics Convergence = ConvergenceSemantics.And,
    bool PersistContent = false,
    bool Required = true);