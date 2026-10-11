using System.Text.Json;
using Spondere.Abstractions.Types;

namespace Spondere.Core.Config;

// One config-surfaced input from the graph. Produced by ConfigSurfaceExtractor.
// Carries both graph default and node default so the config surface is
// self-describing - the UI can show "default: X" next to each field.
public sealed record ConfigInput
{
    public string Key { get; }                    // <node-id>.<input-name> (D-GE-028)

    public string NodeId { get; }

    public string NodeDisplayName { get; }       // the graph node's display name (falls back to node type); UI attribution

    public string InputName { get; }

    public string TypeName { get; }               // port type name

    public TypeDefinition TypeDefinition { get; }

    public bool Required { get; }                 // from PortDescriptor (D-GE-027)

    public JsonElement? NodeDefaultValue { get; }  // from INode.Defaults, null if absent

    public JsonElement? GraphDefaultValue { get; }  // from NodeConfig.Values, null if absent

    public ConfigInput(
        string key,
        string nodeId,
        string nodeDisplayName,
        string inputName,
        string typeName,
        TypeDefinition typeDefinition,
        bool required,
        JsonElement? nodeDefaultValue,
        JsonElement? graphDefaultValue)
    {
        Key = key;
        NodeId = nodeId;
        NodeDisplayName = nodeDisplayName;
        InputName = inputName;
        TypeName = typeName;
        TypeDefinition = typeDefinition;
        Required = required;
        NodeDefaultValue = nodeDefaultValue;
        GraphDefaultValue = graphDefaultValue;
    }
}