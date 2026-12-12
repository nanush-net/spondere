namespace Spondere.Abstractions.Types.Resources;

/// <summary>How the model may respond to the tools offered to it.</summary>
/// <remarks>
/// Stored as the wire value the provider expects. <c>auto</c> lets the model decide whether to call a tool;
/// <c>none</c> forbids tool calls while still presenting the tools. The value is passed to the provider
/// unchanged; the selector offers the values the built-in adapters use today, and other provider-specific
/// values (for example a directive to call a specific tool) are accepted and forwarded as-is.
/// </remarks>
public sealed record ToolChoice : IGraphType
{
    /// <summary>The tool choice.</summary>
    /// <value>One of "auto" or "none". Defaults to "auto".</value>
    public string Value { get; init; } = "auto";

    /// <summary>The type metadata for the tool choice.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(ToolChoice),
            SupportsPool = false,
            SupportsEmbedded = true,
            Fields =
            [
                new() { Name = nameof(Value), Widget = Widget.Select, SelectOptions = ["auto", "none"] }
            ]
        };
}
