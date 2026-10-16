namespace Spondere.Abstractions.Types.Resources;

/// <summary>A system prompt as a system resource type.</summary>
/// <remarks>
/// A single text field. A compound shape whose sections a node composes is a future direction, not built
/// here.
/// </remarks>
public sealed record SystemPrompt : IGraphType
{
    /// <summary>The prompt's text.</summary>
    public required string Text { get; init; }

    /// <summary>The type metadata for the prompt.</summary>
    public static TypeDefinition TypeDefinition =>
        new()
        {
            ClrType = typeof(SystemPrompt),
            Surfacing = Surfacing.Auto,
            SupportsPool = true,
            SupportsFreeForm = true,
            PoolName = "spondere.prompts",
            Widget = Widget.MdBox
        };
}
