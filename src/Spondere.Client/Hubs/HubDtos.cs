using Spondere.Core.Config;
using Spondere.Core.Events;

namespace Spondere.Client.Hubs;

/// <summary>One roster fetch: the promoted entries and the streams.</summary>
/// <remarks>A single round trip fills one cache entry.</remarks>
public sealed record RosterDto(
    IReadOnlyList<Promoted> Promoted,
    IReadOnlyList<EventStream> Streams);

/// <summary>A port on the wire, for the canvas palette and connection validation.</summary>
/// <remarks>Whether the port's value survives a completed run is deliberately absent: it is a runtime concern, not needed for canvas rendering or drag-time connection validation.</remarks>
public sealed record PortDescriptorDto(
    string Name,
    string TypeName,
    string Direction,
    string Convergence,
    bool Required,
    TypeDefinitionDto? TypeDefinition);

/// <summary>A node type's descriptor on the wire.</summary>
public sealed record NodeDescriptorDto(
    string NodeType,
    string Category,
    string Description,
    IReadOnlyList<PortDescriptorDto> InputPorts,
    IReadOnlyList<PortDescriptorDto> OutputPorts);

/// <summary>Every node type's descriptor on the wire.</summary>
public sealed record NodeDescriptorListDto(
    IReadOnlyList<NodeDescriptorDto> Descriptors);
