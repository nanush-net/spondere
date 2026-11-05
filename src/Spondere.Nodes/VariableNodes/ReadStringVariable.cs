using System.Text;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.VariableNodes;

/// <summary>Reads a named string variable.</summary>
public sealed class ReadStringVariable : ReadVariableBase
{
    /// <summary>The output port carrying the read value.</summary>
    public static readonly OutputPort<StringValue> Value = new("value",
        tooltip: "The text of the named string variable's latest write");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, one value field, the stream-access capability, and the variable-read event on its surface. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Variables",
        Description: "Reads a named string variable.",
        InputPorts: [Activation.ToDescriptor()],
        OutputPorts: [Value.ToDescriptor()],
        Capabilities: Capability.Use<IEventStreamAccess>(),
        ValueFields: [Name.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.VariableRead)]);

    /// <summary>Decodes the content as UTF-8 text.</summary>
    /// <param name="variableName">The variable the content was read from.</param>
    /// <param name="content">The resolved content bytes.</param>
    /// <returns>A completed result carrying the string on <see cref="Value"/>. Never fails.</returns>
    protected override NodeResult BuildCompleted(string variableName, ReadOnlyMemory<byte> content) =>
        NodeResult.SetOutputPort(Value, new StringValue { Text = Encoding.UTF8.GetString(content.Span) }).Complete();
}
