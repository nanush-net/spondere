namespace Spondere.Abstractions.Inference;

/// <summary>A tool the model may call, in the canonical request.</summary>
/// <remarks>Dormant for alpha: no tool nodes exist yet, so a request offers no tool.</remarks>
public sealed record ToolDefinition
{
    /// <summary>The tool's name.</summary>
    public required string Name { get; init; }

    /// <summary>The tool's description.</summary>
    /// <value>Null when the definition carries no description.</value>
    public string? Description { get; init; }

    /// <summary>The schema for the tool's parameters.</summary>
    /// <value>A JSON schema string, or null when the definition carries no schema.</value>
    public string? ParametersSchema { get; init; }
}
