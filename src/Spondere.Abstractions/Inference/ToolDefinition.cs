namespace Spondere.Abstractions.Inference;

// Tool definition in the canonical request. Null for the vertical slice;
// populated when tools land. ParametersSchema is a JSON schema string.
public sealed record ToolDefinition
{
    public required string Name { get; init; }

    public string? Description { get; init; }

    public string? ParametersSchema { get; init; }
}