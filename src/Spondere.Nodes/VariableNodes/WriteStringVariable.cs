using System.Text;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.VariableNodes;

/// <summary>Writes a named string variable.</summary>
public sealed class WriteStringVariable : WriteVariableBase
{
    /// <summary>The input port carrying the value to write. The port gates the node.</summary>
    public static readonly InputPort<StringValue> Value = new("value",
        tooltip: "The text to write to the named string variable; its arrival fires the node");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, one value field, and the variable-written event on its surface. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Variables",
        Description: "Writes a named string variable.",
        InputPorts: [Value.ToDescriptor()],
        OutputPorts: [Activation.ToDescriptor()],
        ValueFields: [Name.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.VariableWritten)]);

    /// <summary>Encodes the string as UTF-8 text.</summary>
    /// <param name="context">The node's execution context. Carries the string on <see cref="Value"/>.</param>
    /// <param name="content">The encoded content bytes. Empty when the value cannot be read.</param>
    /// <returns>Null when the string is encoded, or a failed result when the value port carries no value.</returns>
    protected override NodeResult? TryEncodeValue(INodeContext context, out byte[] content)
    {
        InputReader inputReader = this.ReadInputs(context).GetFirst(Value, out StringValue value);
        if (inputReader.Fail is { } fail)
        {
            content = [];
            return fail;
        }

        content = Encoding.UTF8.GetBytes(value.Text);
        return null;
    }
}
