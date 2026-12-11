namespace Spondere.Abstractions.Inference;

/// <summary>A tool call in the canonical result.</summary>
public sealed record ToolCall : IInferencePart
{
    /// <inheritdoc/>
    public InferencePartKind Kind { get; init; }

    /// <summary>The provider's id for the call.</summary>
    public required string Id { get; init; }

    /// <summary>The name of the tool to call.</summary>
    public required string Name { get; init; }

    /// <summary>The call's arguments.</summary>
    /// <value>A JSON string, or null when the call carries no argument.</value>
    public string? Arguments { get; init; }

    /// <summary>The content reference of the serialized call, matching the reference on the emitted event's content entry.</summary>
    /// <value>The reference, or null when the call has not been stamped by the emitting node.</value>
    public string? ContentRef { get; init; }
}
