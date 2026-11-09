using System.Text.Json;
using Spondere.Abstractions.Types;

namespace Spondere.Client.Config;

/// <summary>One config-surfaced input read from a graph.</summary>
/// <remarks>
/// The config surface extractor produces these. An input carries both its graph default and its node
/// default, so the surface describes itself and a field can show its default beside it.
/// An input carries its config key, so a reader that has a node id and an input name can address it without
/// rebuilding the key.
/// </remarks>
public sealed record ConfigInput
{
    /// <summary>The input's config key.</summary>
    /// <value>The node id and the input name, joined by a dot.</value>
    public string Key { get; }

    /// <summary>The id of the node the input belongs to.</summary>
    public string NodeId { get; }

    /// <summary>The display name of the node the input belongs to.</summary>
    /// <value>The node's display name, falling back to the node type. Used for attribution in the UI.</value>
    public string NodeDisplayName { get; }

    /// <summary>The input port's name.</summary>
    public string InputName { get; }

    /// <summary>The port's type name.</summary>
    public string TypeName { get; }

    /// <summary>The port type's metadata.</summary>
    public GraphTypeDefinition GraphTypeDefinition { get; }

    /// <summary>Whether the node requires a value on the input.</summary>
    /// <value>Read from the port descriptor.</value>
    public bool Required { get; }

    /// <summary>The node's declared default for the input.</summary>
    /// <value>Null when the node declares no default.</value>
    public JsonElement? NodeDefaultValue { get; }

    /// <summary>The graph author's default for the input.</summary>
    /// <value>Null when the graph author set no default.</value>
    public JsonElement? GraphDefaultValue { get; }

    /// <summary>Whether the graph author pinned the input's value.</summary>
    /// <value>
    /// True when the author set a value on an input the author did not surface. A fixed input resolves from
    /// its graph value only, so a profile entry can never override it.
    /// </value>
    public bool FixedValue { get; }

    /// <summary>The projection input control that claims the node, or null when nothing claims it.</summary>
    /// <value>
    /// Set on a trigger node's trigger definition binding when an archetype control trigger binding names the
    /// node. A trigger node has one binding, so a node a control fires carries no trigger definition: the
    /// input needs no profile value, and its pool is never consulted.
    /// </value>
    public ControlTriggerBindingClaim? ControlBinding { get; }

    /// <summary>Creates a config input.</summary>
    /// <param name="key">Config key: node id and input name joined by a dot.</param>
    /// <param name="nodeId">Id of the node the input belongs to.</param>
    /// <param name="nodeDisplayName">Display name of the node, falling back to the node type.</param>
    /// <param name="inputName">Input port name.</param>
    /// <param name="typeName">Port type name.</param>
    /// <param name="graphTypeDefinition">Port type metadata.</param>
    /// <param name="required">Whether the node requires a value on the input.</param>
    /// <param name="nodeDefaultValue">Node's declared default, or null.</param>
    /// <param name="graphDefaultValue">Graph author's default, or null.</param>
    /// <param name="fixedValue">Whether the graph author pinned the input's value.</param>
    /// <param name="controlBinding">The control that claims the node, or null when nothing claims it.</param>
    public ConfigInput(
        string key,
        string nodeId,
        string nodeDisplayName,
        string inputName,
        string typeName,
        GraphTypeDefinition graphTypeDefinition,
        bool required,
        JsonElement? nodeDefaultValue,
        JsonElement? graphDefaultValue,
        bool fixedValue,
        ControlTriggerBindingClaim? controlBinding = null)
    {
        Key = key;
        NodeId = nodeId;
        NodeDisplayName = nodeDisplayName;
        InputName = inputName;
        TypeName = typeName;
        GraphTypeDefinition = graphTypeDefinition;
        Required = required;
        NodeDefaultValue = nodeDefaultValue;
        GraphDefaultValue = graphDefaultValue;
        FixedValue = fixedValue;
        ControlBinding = controlBinding;
    }
}

/// <summary>The projection input control that fires a trigger node.</summary>
/// <remarks>
/// Carries the projection id beside the control id, because a control id is unique only among the controls an
/// archetype's declared projections carry, and a reader that names the claim to the user needs both.
/// </remarks>
public sealed record ControlTriggerBindingClaim
{
    /// <summary>The id of the projection whose control fires the node.</summary>
    public string ProjectionId { get; }

    /// <summary>The id of the control that fires the node.</summary>
    public string ControlId { get; }

    /// <summary>Creates a claim.</summary>
    /// <param name="projectionId">Id of the projection whose control fires the node.</param>
    /// <param name="controlId">Id of the control that fires the node.</param>
    public ControlTriggerBindingClaim(string projectionId, string controlId)
    {
        ProjectionId = projectionId;
        ControlId = controlId;
    }
}
