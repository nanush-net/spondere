namespace Spondere.Abstractions.Types.Resources;

/// <summary>A user message carried on a port.</summary>
/// <remarks>
/// A runtime payload rather than config: the type is neither pooled nor free-form, so it never surfaces in
/// the configuration surface. The type is registered so config resolution does not report it as missing.
/// </remarks>
public sealed record UserMessage : IGraphType
{
    /// <summary>The message's text.</summary>
    public required string Text { get; init; }

    /// <summary>The type metadata for the message.</summary>
    public static TypeDefinition TypeDefinition =>
        new()
        {
            ClrType = typeof(UserMessage),
            Surfacing = Surfacing.Authored,
            SupportsPool = false,
            SupportsFreeForm = false
        };
}
