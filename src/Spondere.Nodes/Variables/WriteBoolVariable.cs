using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Variables;

/// <summary>Writes a named boolean variable.</summary>
public sealed class WriteBoolVariable : WriteVariableBase
{
    /// <summary>The input port carrying the value to write.</summary>
    public static readonly InputPort<BoolFlag> Value = new("value",
        tooltip: "The flag to write to the named boolean variable; with no activation wired, its arrival fires the node",
        required: false);

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares two input ports, one output port, one value field, and the variable-written event on its surface. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Variables",
        Description: "Writes a named boolean variable.",
        InputPorts: [Activation.ToDescriptor(), Value.ToDescriptor()],
        OutputPorts: [ActivationOut.ToDescriptor()],
        ValueFields: [Name.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.VariableWritten)]);

    /// <summary>The node author's default for the value port.</summary>
    /// <value>False. Applies only when nothing is wired, pinned, or resolved from the profile; a delivered or pinned value wins over it. Never null.</value>
    public override NodeDefaults? Defaults { get; } = NodeDefaults.Create()
        .SetDefault(Value, new BoolFlag { Value = false })
        .Build();

    /// <summary>Serializes the flag as the text true or false.</summary>
    /// <param name="context">The node's execution context. Carries the flag on <see cref="Value"/>.</param>
    /// <param name="text">The serialized value. Empty when the value cannot be read.</param>
    /// <returns>Null when the flag is serialized. A missing input resolves to the declared default, so this never fails for a missing value.</returns>
    protected override NodeResult? TryEncodeValue(INodeContext context, out string text)
    {
        InputReader inputReader = this.ReadInputs(context).GetFirst(Value, out BoolFlag value);
        if (inputReader.Fail is { } fail)
        {
            text = string.Empty;
            return fail;
        }

        text = value.Value ? "true" : "false";
        return null;
    }
}
