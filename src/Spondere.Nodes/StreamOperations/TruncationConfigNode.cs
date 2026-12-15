using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Holds the truncation settings in one place and emits them as ports.</summary>
/// <remarks>
/// A configuration node the graph author fills in once. The thresholds flow to the threshold detection node and
/// the targets flow to the truncation targeting node; nothing truncates until the corresponding toggle on the
/// threshold detection node is enabled. The node fires on activation and emits all four configured values.
/// </remarks>
public sealed class TruncationConfigNode : INode
{
    /// <summary>The input port that activates the node.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        tooltip: "The activation that makes the node emit its configured values");

    /// <summary>The value field carrying the context size, in tokens, at which token truncation triggers.</summary>
    public static readonly ValueField<IntValue> TokenThreshold = new("token_threshold",
        new IntValue { Value = 150000 });

    /// <summary>The value field carrying the context size, in tokens, to reduce to when token truncation fires.</summary>
    public static readonly ValueField<IntValue> TokenTarget = new("token_target",
        new IntValue { Value = 40000 });

    /// <summary>The value field carrying the image count at which image truncation triggers.</summary>
    public static readonly ValueField<IntValue> ImageCountThreshold = new("image_count_threshold",
        new IntValue { Value = 25 });

    /// <summary>The value field carrying the image count to reduce to when image truncation fires.</summary>
    public static readonly ValueField<IntValue> ImageCountTarget = new("image_count_target",
        new IntValue { Value = 5 });

    /// <summary>The output port carrying the token-size threshold that triggers token truncation.</summary>
    public static readonly OutputPort<IntValue> TokenThresholdOut = new("token_threshold",
        tooltip: "The context size, in tokens, at which token truncation triggers");

    /// <summary>The output port carrying the image-count threshold that triggers image truncation.</summary>
    public static readonly OutputPort<IntValue> ImageCountThresholdOut = new("image_count_threshold",
        tooltip: "The image count at which image truncation triggers");

    /// <summary>The output port carrying the token size to reduce to when token truncation fires.</summary>
    public static readonly OutputPort<IntValue> TokenTargetOut = new("token_target",
        tooltip: "The context size, in tokens, to reduce to when token truncation fires");

    /// <summary>The output port carrying the image count to reduce to when image truncation fires.</summary>
    public static readonly OutputPort<IntValue> ImageCountTargetOut = new("image_count_target",
        tooltip: "The image count to reduce to when image truncation fires");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one activation input port, four output ports, and four value fields. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Holds all truncation settings in one place. Fires on activation and emits the configured values. Wire its threshold outputs to the threshold detection node and its target outputs to the truncation targeting node. Truncation is off by default - enable it by turning on the token_truncate and/or image_truncate toggles on the threshold detection node.",
        InputPorts: [Activation.ToDescriptor()],
        OutputPorts: [TokenThresholdOut.ToDescriptor(), ImageCountThresholdOut.ToDescriptor(), TokenTargetOut.ToDescriptor(), ImageCountTargetOut.ToDescriptor()],
        ValueFields: [TokenThreshold.ToDescriptor(), TokenTarget.ToDescriptor(), ImageCountThreshold.ToDescriptor(), ImageCountTarget.ToDescriptor()]);

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node's settings are its value fields.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>Emits the four configured values on the output ports.</summary>
    /// <param name="context">The node's execution context. Carries the activation and the value fields.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the four configured values.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled.</exception>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(NodeResult
            .SetOutputPort(TokenThresholdOut, (IntValue)context.ValueFields[TokenThreshold.Name])
            .Set(ImageCountThresholdOut, (IntValue)context.ValueFields[ImageCountThreshold.Name])
            .Set(TokenTargetOut, (IntValue)context.ValueFields[TokenTarget.Name])
            .Set(ImageCountTargetOut, (IntValue)context.ValueFields[ImageCountTarget.Name])
            .Complete());
    }
}
