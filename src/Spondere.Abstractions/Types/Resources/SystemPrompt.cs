namespace Spondere.Abstractions.Types.Resources;

/// <summary>A system prompt as a system resource type.</summary>
/// <remarks>
/// A single text field. A compound shape whose sections a node composes is a future direction, not built
/// here.
/// Both a pool type and an embedded type: a prompt can be picked from a pool of prompts or written directly
/// in a profile, and the profile entry's config source selects which.
/// <see cref="PoolEntryId"/> identifies the pool entry and <see cref="Text"/> is the prompt itself, so the two
/// are independent.
/// </remarks>
public sealed record SystemPrompt : IGraphType, IPoolReference
{
    /// <summary>The prompt's text.</summary>
    /// <value>Empty on a pool reference, which carries no text until the pool resolves it.</value>
    public string Text { get; init; } = "";

    /// <summary>The id of the pool entry this prompt references.</summary>
    /// <value>Empty when the prompt is embedded rather than picked from a pool.</value>
    public string PoolEntryId { get; init; } = "";

    /// <summary>The type metadata for the prompt.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(SystemPrompt),
            SupportsPool = true,
            SupportsEmbedded = true,
            Fields =
            [
                new() { Name = nameof(Text), Widget = Widget.MdBox }
            ]
        };
}
