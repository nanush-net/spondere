namespace Spondere.Abstractions.Inference;

/// <summary>A tool call in the canonical result.</summary>
/// <remarks>Dormant for alpha: no tool nodes exist yet, so a result carries no tool call.</remarks>
public sealed record ToolCall
{
    /// <summary>The provider's id for the call.</summary>
    public required string Id { get; init; }

    /// <summary>The name of the tool to call.</summary>
    public required string Name { get; init; }

    /// <summary>The call's arguments.</summary>
    /// <value>A JSON string, or null when the call carries no argument.</value>
    public string? Arguments { get; init; }
}
