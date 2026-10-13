namespace Spondere.Abstractions.Types.Resources;

// System prompt as a system resource type (D-GE-015). Single text field for
// now; a compound, graph-composed shape (sections built by a node) is a future
// direction, not built here.
public sealed record SystemPrompt : IGraphType
{
    public required string Text { get; init; }

    public static TypeDefinition TypeDefinition =>
        new()
        {
            TypeName = "Spondere.SystemPrompt",
            ClrType = typeof(SystemPrompt),
            Surfacing = Surfacing.Auto,
            SupportsPool = true,
            SupportsFreeForm = true,
            PoolName = "spondere.prompts",
            Widget = Widget.MdBox
        };
}
