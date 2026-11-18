namespace Spondere.Abstractions.Types.Resources;

/// <summary>An inference response carried on a port.</summary>
/// <remarks>
/// A runtime payload rather than config: the type is neither pooled nor embedded, so it never surfaces in
/// the configuration surface. The type is registered so config resolution does not report it as missing.
/// </remarks>
public sealed record LlmInferenceResponse : IGraphType
{
    /// <summary>The response's text.</summary>
    public required string Text { get; init; }
    public string? Reasoning { get; init; }

    /// <summary>The type metadata for the response.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(LlmInferenceResponse),
            SupportsPool = false,
            SupportsEmbedded = false
        };
}
