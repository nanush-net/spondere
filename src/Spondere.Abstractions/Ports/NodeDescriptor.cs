using Spondere.Abstractions.Nodes;

namespace Spondere.Abstractions.Ports;

public sealed record NodeDescriptor(
    string NodeType,
    IReadOnlyList<PortDescriptor> InputPorts,
    IReadOnlyList<PortDescriptor> OutputPorts,
    IReadOnlyList<string>? Capabilities = null);