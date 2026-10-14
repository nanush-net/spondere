using Spondere.Abstractions.Nodes;

namespace Spondere.Abstractions.Ports;

public sealed record NodeDescriptor(
    int NodeVersion,
    string Category,
    string Description,
    IReadOnlyList<PortDescriptor> InputPorts,
    IReadOnlyList<PortDescriptor> OutputPorts,
    IReadOnlyList<Type>? Capabilities = null);