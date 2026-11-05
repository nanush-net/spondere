using System.Text;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.VariableNodes;

/// <summary>Reads a named boolean variable.</summary>
public sealed class ReadBoolVariable : ReadVariableBase
{
    /// <summary>The output port carrying the read value.</summary>
    public static readonly OutputPort<BoolFlag> Value = new("value",
        tooltip: "The flag from the named boolean variable's latest write");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, one value field, the stream-access capability, and the variable-read event on its surface. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Variables",
        Description: "Reads a named boolean variable.",
        InputPorts: [Activation.ToDescriptor()],
        OutputPorts: [Value.ToDescriptor()],
        Capabilities: Capability.Use<IEventStreamAccess>(),
        ValueFields: [Name.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.VariableRead)]);

    /// <summary>Decodes the content as the text true or false.</summary>
    /// <param name="variableName">The variable the content was read from.</param>
    /// <param name="content">The resolved content bytes.</param>
    /// <returns>A completed result carrying the flag on <see cref="Value"/>, or a failed result when the content is not a flag.</returns>
    protected override NodeResult BuildCompleted(string variableName, ReadOnlyMemory<byte> content)
    {
        string text = Encoding.UTF8.GetString(content.Span);

        return bool.TryParse(text, out bool value)
            ? NodeResult.SetOutputPort(Value, new BoolFlag { Value = value }).Complete()
            : NodeResult.Fail($"Variable '{variableName}' holds '{text}', which is not a boolean.");
    }
}
