using System.Globalization;
using System.Text;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.VariableNodes;

/// <summary>Reads a named integer variable.</summary>
public sealed class ReadIntVariable : ReadVariableBase
{
    /// <summary>The output port carrying the read value.</summary>
    public static readonly OutputPort<IntValue> Value = new("value",
        tooltip: "The number from the named integer variable's latest write");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, one value field, the stream-access capability, and the variable-read event on its surface. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Variables",
        Description: "Reads a named integer variable.",
        InputPorts: [Activation.ToDescriptor()],
        OutputPorts: [Value.ToDescriptor()],
        Capabilities: Capability.Use<IEventStreamAccess>(),
        ValueFields: [Name.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.VariableRead)]);

    /// <summary>Decodes the content as an invariant integer.</summary>
    /// <param name="variableName">The variable the content was read from.</param>
    /// <param name="content">The resolved content bytes.</param>
    /// <returns>A completed result carrying the number on <see cref="Value"/>, or a failed result when the content is not an integer.</returns>
    protected override NodeResult BuildCompleted(string variableName, ReadOnlyMemory<byte> content)
    {
        string text = Encoding.UTF8.GetString(content.Span);

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? NodeResult.SetOutputPort(Value, new IntValue { Value = value }).Complete()
            : NodeResult.Fail($"Variable '{variableName}' holds '{text}', which is not an integer.");
    }
}
