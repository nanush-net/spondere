namespace Spondere.Abstractions.Inference;

// Tool call in the canonical result. Null for the vertical slice;
// populated when tools land. Arguments is a JSON string.
public sealed record ToolCall
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string? Arguments { get; init; }
}