namespace Spondere.Abstractions.Types.Resources;

// User message payload carried on a port. Port-only: a runtime payload, not
// config - neither pool nor free-form, so it is never config-surfaced
// (D-GE-057). Registered so the extractor does not misreport it as missing
// (D-CS-043).
public sealed record UserMessage : IGraphType
{
    public required string Text { get; init; }

    public static TypeDefinition TypeDefinition =>
        new()
        {
            TypeName = "Spondere.UserMessage",
            ClrType = typeof(UserMessage),
            Surfacing = Surfacing.Authored,
            SupportsPool = false,
            SupportsFreeForm = false
        };
}
