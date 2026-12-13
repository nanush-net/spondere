using System.Text.Json.Serialization;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Tools;

namespace Spondere.Abstractions.Nodes;

/// <summary>A node's declaration of its ports, category, description, capabilities, and emitted events.</summary>
/// <remarks>
/// The engine, the graph validator, the config resolution pass, and the client all read this record. It is
/// declaration data: it describes the node, and the node's behavior lives in its execution method.
/// </remarks>
/// <param name="NodeVersion">The node type's version.</param>
/// <param name="Category">The palette category the node is grouped under.</param>
/// <param name="Description">The node's display description.</param>
/// <param name="InputPorts">The node's input ports.</param>
/// <param name="OutputPorts">The node's output ports.</param>
/// <param name="Capabilities">The capabilities the node requires, or null when it requires none. Not serialized: runtime metadata only.</param>
/// <param name="IsTrigger">Whether the node is a trigger. Default false.</param>
/// <param name="ValueFields">The node's value fields, or null when it declares none.</param>
/// <param name="EmittedEvents">The events the node declares on its event surface, or null when it declares none.</param>
/// <param name="ProvidedTools">The tools the node provides by its presence in the graph, or null when it provides none.</param>
public sealed record NodeDescriptor(
    int NodeVersion,
    string Category,
    string Description,
    IReadOnlyList<PortDescriptor> InputPorts,
    IReadOnlyList<PortDescriptor> OutputPorts,
    [property: JsonIgnore] IReadOnlyList<Type>? Capabilities = null,
    bool IsTrigger = false,
    IReadOnlyList<ValueFieldDescriptor>? ValueFields = null,
    IReadOnlyList<NodeEventDescriptor>? EmittedEvents = null,
    IReadOnlyList<NodeProvidedToolDeclaration>? ProvidedTools = null);
