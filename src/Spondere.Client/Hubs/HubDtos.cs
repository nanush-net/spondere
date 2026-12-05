using System.Text.Json;
using Spondere.Abstractions.Projections;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Events;

namespace Spondere.Client.Hubs;

/// <summary>One roster fetch: the promoted entries and the streams.</summary>
/// <remarks>A single round trip fills one cache entry.</remarks>
public sealed record RosterDto(
    IReadOnlyList<Promoted> Promoted,
    IReadOnlyList<EventStream> Streams);

/// <summary>The editor layout on the wire.</summary>
public sealed record EditorLayoutDto(string OuterLayout);

/// <summary>A port on the wire, for the canvas palette and connection validation.</summary>
/// <remarks>Whether the port's value survives a completed run is deliberately absent: it is a runtime concern, not needed for canvas rendering or drag-time connection validation.</remarks>
public sealed record PortDescriptorDto(
    string Name,
    string TypeName,
    string Direction,
    string Convergence,
    bool Required,
    TypeDefinitionDto? TypeDefinition,
    string Tooltip);

/// <summary>A value field on the wire.</summary>
/// <remarks>A value field is not a port: it carries no direction and no edge, so it travels beside the ports rather than among them.</remarks>
public sealed record ValueFieldDto(
    string Name,
    string TypeName,
    TypeDefinitionDto? TypeDefinition,
    JsonElement? DefaultValue);

/// <summary>One event on a node's declared event surface, on the wire.</summary>
public sealed record NodeEventDto(
    string Type,
    string Description);

/// <summary>A node type's descriptor on the wire.</summary>
/// <remarks>The declared defaults ride along so the inspector can show the value a node inherits before the graph author sets one. The emitted events ride along so the projection builder can offer every available event without knowing the nodes' code.</remarks>
public sealed record NodeDescriptorDto(
    string NodeType,
    string Category,
    string Description,
    IReadOnlyList<PortDescriptorDto> InputPorts,
    IReadOnlyList<PortDescriptorDto> OutputPorts,
    IReadOnlyList<ValueFieldDto> ValueFields,
    IReadOnlyDictionary<string, JsonElement> Defaults,
    bool IsTrigger,
    IReadOnlyList<NodeEventDto> EmittedEvents);

/// <summary>A projection input control on the wire.</summary>
/// <remarks>The identity a control trigger binding names, with the payload type its bound node must carry.</remarks>
public sealed record ProjectionControlDto(
    string Id,
    string Kind,
    string PayloadTypeName)
{
    /// <summary>Projects a control descriptor onto its wire shape.</summary>
    /// <param name="control">The control descriptor to project.</param>
    /// <returns>The control's id, kind, and payload type name.</returns>
    public static ProjectionControlDto From(ProjectionControlDescriptor control)
        => new(control.Id, control.Kind, control.PayloadTypeName);
}

/// <summary>A registered projection on the wire.</summary>
/// <remarks>Lets the graph author associate a projection and bind its controls; the browser renders controls by kind.</remarks>
public sealed record ProjectionDto(
    string Id,
    string DisplayName,
    IReadOnlyList<ProjectionControlDto> Controls);

/// <summary>Every node type's descriptor on the wire.</summary>
public sealed record NodeDescriptorListDto(
    IReadOnlyList<NodeDescriptorDto> Descriptors);
