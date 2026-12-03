namespace Spondere.Abstractions.Content;

/// <summary>The payload of a compound trigger firing: a message and its attachments.</summary>
/// <remarks>
/// Built at the intake boundary and handed to the run whole. The payload carries resolved content,
/// never file paths, so nothing past the boundary can read a file on the caller's behalf.
/// </remarks>
public sealed record CompoundTriggerPayload
{
    /// <summary>The message text, or null when the firing carries attachments only.</summary>
    public string? MessageText { get; init; }

    /// <summary>The attachments, already decoded to bytes.</summary>
    /// <value>Empty when the firing carries no attachments.</value>
    public required IReadOnlyList<ContentPayload> Attachments { get; init; }
}
