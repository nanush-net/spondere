using Spondere.Core.Config;
using Spondere.Core.Events;

namespace Spondere.Client.Hubs;

// Composite return for GetRoster. One round-trip, one cache entry.
// Browser caches this under the ['roster'] query key.
public sealed record RosterDto(
    IReadOnlyList<Promoted> Promoted,
    IReadOnlyList<EventStream> Streams);

// Node descriptor wire types for the canvas palette and connection validation.
// PersistContent is deliberately excluded - it is a runtime concern, not needed
// for canvas rendering or drag-time connection validation.
public sealed record PortDescriptorDto(
    string Name,
    string TypeName,
    string Direction,   // "Input" | "Output"
    string Convergence, // "And" | "Or"
    bool Required,
    TypeDefinitionDto? TypeDefinition);  // null when type not registered

public sealed record NodeDescriptorDto(
    string NodeType,
    string Category,
    string Description,
    IReadOnlyList<PortDescriptorDto> InputPorts,
    IReadOnlyList<PortDescriptorDto> OutputPorts);

public sealed record NodeDescriptorListDto(
    IReadOnlyList<NodeDescriptorDto> Descriptors);