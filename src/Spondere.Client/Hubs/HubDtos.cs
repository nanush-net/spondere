using System.Text.Json;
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

/// <summary>A value field on the wire.</summary>
/// <remarks>A value field is not a port: it carries no direction and no edge, so it travels beside the ports rather than among them.</remarks>
public sealed record ValueFieldDto(
    string Name,
    string TypeName,
    TypeDefinitionDto? TypeDefinition,
    JsonElement? DefaultValue);

/// <summary>A node type's descriptor on the wire.</summary>
/// <remarks>The declared defaults ride along so the inspector can show the value a node inherits before the graph author sets one.</remarks>
public sealed record NodeDescriptorDto(
    string NodeType,
    string Category,
    string Description,
    IReadOnlyList<PortDescriptorDto> InputPorts,
    IReadOnlyList<PortDescriptorDto> OutputPorts,
    IReadOnlyList<ValueFieldDto> ValueFields,
    IReadOnlyDictionary<string, JsonElement> Defaults);

/// <summary>Every node type's descriptor on the wire.</summary>
public sealed record NodeDescriptorListDto(
    IReadOnlyList<NodeDescriptorDto> Descriptors);
